using System.Globalization;
using System.Text.RegularExpressions;
using PulsarHabits.Configuracao;
using PulsarHabits.Dados;

namespace PulsarHabits.Rotinas;

/// <summary>
/// Backup noturno (C1.12) para a pasta sincronizada com a nuvem (BACKUP_DIR):
/// - banco: pg_dump → banco/sistema-yyyyMMdd-HHmm.7z (7-Zip AES-256, senha do Gerenciador de Credenciais);
/// - mídia: midia/midia-yyyyMM.7z por mês, atualizado com o que é novo (mês atual e anterior);
/// - retenção: 7 diários e 4 semanais;
/// - disco da nuvem fora do ar: só o banco, na reserva local.
/// Sem 7-Zip ou sem a senha cadastrada: faz como antes (.dump e cópia da mídia sem criptografia) e avisa toda noite.
/// Restauração: docs/restauracao.md.
/// </summary>
public static class Backup
{
    public const int Diarios = 7;
    public const int Semanais = 4;

    /// <param name="Avisar">Manda <paramref name="Texto"/> no Telegram (reserva ou sem criptografia).</param>
    /// <param name="ArquivoBanco">O backup do banco desta noite (para o teste de restauração).</param>
    public sealed record Resultado(string Texto, bool Avisar, string? ArquivoBanco = null);

    /// <summary>
    /// Pasta do backup. Se o disco da nuvem (ex.: G: do Google Drive) não estiver montado,
    /// usa a reserva local: um dump local é melhor que noite sem backup (06/12 às 2h30 o G: não estava montado).
    /// </summary>
    public static string? PastaReserva(string backupDir, string dataDir, Func<string, bool> existe)
    {
        var raiz = Path.GetPathRoot(backupDir);
        return string.IsNullOrEmpty(raiz) || existe(raiz) ? null : Path.Combine(dataDir, "backup-reserva");
    }

    private static readonly Regex NomeBackup = new(@"^sistema-(\d{8})-\d{4}\.(7z|dump)$", RegexOptions.IgnoreCase);

    /// <summary>
    /// Puro: retenção de 7 diários e 4 semanais. Fica o mais novo de cada um dos 7 dias mais recentes e,
    /// dos dias mais antigos, o mais novo de cada uma das 4 semanas mais recentes. Nome fora do padrão nunca é apagado.
    /// </summary>
    public static List<string> ParaApagar(IEnumerable<string> nomes)
    {
        var comData = nomes
            .Select(n => (Nome: n, M: NomeBackup.Match(n)))
            .Where(x => x.M.Success)
            .Select(x => (x.Nome, Dia: DateOnly.ParseExact(x.M.Groups[1].Value, "yyyyMMdd", CultureInfo.InvariantCulture)))
            .OrderByDescending(x => x.Nome, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var porDia = comData.GroupBy(x => x.Dia).OrderByDescending(g => g.Key).ToList();
        var manter = new HashSet<string>(porDia.Take(Diarios).Select(g => g.First().Nome));
        foreach (var semana in porDia.Skip(Diarios)
                     .GroupBy(g => (ISOWeek.GetYear(g.Key.ToDateTime(TimeOnly.MinValue)), ISOWeek.GetWeekOfYear(g.Key.ToDateTime(TimeOnly.MinValue))))
                     .Take(Semanais))
            manter.Add(semana.First().First().Nome);

        return comData.Select(x => x.Nome).Where(n => !manter.Contains(n)).ToList();
    }

    /// <summary>Puro: por que o backup não está criptografado (null = está).</summary>
    public static string? FaltaParaCriptografar(bool temSevenZip, bool temSenha) => (temSevenZip, temSenha) switch
    {
        (true, true) => null,
        (false, false) => "falta instalar o 7-Zip e cadastrar a senha do backup",
        (false, true) => "falta instalar o 7-Zip",
        _ => "falta cadastrar a senha do backup no Gerenciador de Credenciais",
    };

    public static async Task<Resultado> Executar(AppDbContext db, Opcoes opcoes, ILogger log, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(opcoes.BackupDir))
            return new("Backup desativado (defina PH_BACKUP_DIR).", false);

        var senha = Credenciais.LerSenha(opcoes.CredencialBackup);
        var falta = FaltaParaCriptografar(File.Exists(opcoes.SevenZipExe), !string.IsNullOrEmpty(senha));
        var reserva = PastaReserva(opcoes.BackupDir, opcoes.DataDir, Directory.Exists);
        var raiz = reserva ?? opcoes.BackupDir;
        var pastaBanco = Path.Combine(raiz, "banco");
        Directory.CreateDirectory(pastaBanco);
        var carimbo = DateTime.Now.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture);

        // ---- banco
        string arquivoBanco;
        if (falta is null)
        {
            var tmp = Path.Combine(opcoes.DataDir, "backup-tmp");
            Directory.CreateDirectory(tmp);
            var dump = Path.Combine(tmp, $"sistema-{carimbo}.dump");
            arquivoBanco = Path.Combine(pastaBanco, $"sistema-{carimbo}.7z");
            try
            {
                await PgDump(opcoes, dump, ct);
                var parcial = arquivoBanco + ".parcial";
                File.Delete(parcial);
                await SevenZip.Criar(opcoes.SevenZipExe, senha!, parcial, [Path.GetFileName(dump)], tmp, ct);
                File.Move(parcial, arquivoBanco, overwrite: true); // pela metade nunca fica com o nome final
            }
            finally
            {
                File.Delete(dump);
            }
        }
        else
        {
            arquivoBanco = Path.Combine(pastaBanco, $"sistema-{carimbo}.dump");
            await PgDump(opcoes, arquivoBanco, ct);
        }
        foreach (var antigo in ParaApagar(Directory.EnumerateFiles(pastaBanco).Select(Path.GetFileName)!))
            File.Delete(Path.Combine(pastaBanco, antigo!));

        // ---- mídia (só na nuvem; na reserva ela já está no PC)
        var midia = "";
        if (reserva is null && Directory.Exists(opcoes.PastaMidia))
        {
            var pastaMidia = Path.Combine(raiz, "midia");
            Directory.CreateDirectory(pastaMidia);
            midia = falta is null
                ? await MidiaCriptografada(opcoes, senha!, pastaMidia, ct)
                : $" + {CopiarMidia(opcoes.PastaMidia, pastaMidia)} arquivo(s) de mídia novos";
        }
        log.LogInformation("Backup: {Arquivo}{Midia}", arquivoBanco, midia);

        if (reserva is not null)
            return new($"O disco do backup ({Path.GetPathRoot(opcoes.BackupDir)}) não estava disponível. " +
                       $"O banco foi salvo só no PC, em {arquivoBanco}. Confira se o Google Drive está aberto e conectado.", true, arquivoBanco);
        if (falta is not null)
            return new($"Backup feito, mas sem criptografia: {falta}. Passo a passo em docs/restauracao.md.", true, arquivoBanco);
        return new($"Backup feito: {Path.GetFileName(arquivoBanco)}{midia}.", false, arquivoBanco);
    }

    /// <summary>Mês atual e anterior: midia-yyyyMM.7z recebe só os arquivos novos daquele mês.</summary>
    private static async Task<string> MidiaCriptografada(Opcoes o, string senha, string destino, CancellationToken ct)
    {
        var meses = 0;
        var hoje = DateTime.Now;
        foreach (var mes in new[] { hoje, hoje.AddMonths(-1) })
        {
            var relativo = Path.Combine(mes.ToString("yyyy", CultureInfo.InvariantCulture), mes.ToString("MM", CultureInfo.InvariantCulture));
            if (!Directory.Exists(Path.Combine(o.PastaMidia, relativo))) continue;
            var arquivo = Path.Combine(destino, $"midia-{mes:yyyyMM}.7z");
            await SevenZip.Atualizar(o.SevenZipExe, senha, arquivo, [relativo], o.PastaMidia, ct);
            meses++;
        }
        return meses == 0 ? "" : $" + mídia ({meses} mês(es))";
    }

    private static int CopiarMidia(string origem, string destino)
    {
        var copiados = 0;
        foreach (var arquivo in Directory.EnumerateFiles(origem, "*", SearchOption.AllDirectories))
        {
            var alvo = Path.Combine(destino, Path.GetRelativePath(origem, arquivo));
            if (File.Exists(alvo)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(alvo)!);
            File.Copy(arquivo, alvo);
            copiados++;
        }
        return copiados;
    }

    /// <summary>pg_dump -Fc para um arquivo temporário e só então renomeia: um backup pela metade nunca fica com o nome final.</summary>
    internal static async Task PgDump(Opcoes o, string destino, CancellationToken ct)
    {
        var temporario = destino + ".parcial";
        var psi = new System.Diagnostics.ProcessStartInfo(Path.Combine(o.PostgresBin, "pg_dump.exe"))
        {
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var a in new[] { "-Fc", "-h", o.PostgresHost, "-p", o.PostgresPorta.ToString(CultureInfo.InvariantCulture), "-U", o.PostgresUsuario, "-d", o.PostgresBanco, "-f", temporario })
            psi.ArgumentList.Add(a);
        psi.Environment["PGPASSWORD"] = o.PostgresSenha; // pelo ambiente do processo filho: nunca na linha de comando nem no log

        using var p = System.Diagnostics.Process.Start(psi)!;
        var erro = await p.StandardError.ReadToEndAsync(ct);
        await p.WaitForExitAsync(ct);
        if (p.ExitCode != 0)
        {
            File.Delete(temporario);
            throw new InvalidOperationException($"pg_dump terminou com código {p.ExitCode}: {erro.Trim()}");
        }
        File.Move(temporario, destino, overwrite: true);
    }
}
