using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PulsarHabits.Configuracao;
using PulsarHabits.Dados;

namespace PulsarHabits.Rotinas;

/// <summary>
/// Teste mensal de restauração (C1.12): depois do backup, se o último teste tem 30 dias ou mais,
/// restaura o backup da noite num banco temporário, compara as tabelas e as linhas com o banco atual e apaga o temporário.
/// Falhou: avisa e tenta de novo na noite seguinte. O usuário do banco precisa de CREATEDB (scripts\preparar-backup.ps1).
/// </summary>
public static class TesteRestauracao
{
    public const string Chave = "backup_ultimo_teste_restauracao";
    public const string BancoTemporario = "sistema_teste_restauracao";
    public static readonly TimeSpan Intervalo = TimeSpan.FromDays(30);

    public static bool Vencido(DateTime? ultimoUtc, DateTime agoraUtc) => ultimoUtc is null || agoraUtc - ultimoUtc >= Intervalo;

    /// <summary>
    /// Puro: mesmas tabelas e, no total, entre 80% e 120% das linhas do banco atual
    /// (o backup é da madrugada; durante o dia entram e saem registros).
    /// </summary>
    public static (bool Ok, string Texto) Comparar(IReadOnlyDictionary<string, long> atual, IReadOnlyDictionary<string, long> restaurado)
    {
        var faltam = atual.Keys.Except(restaurado.Keys).OrderBy(x => x).ToList();
        var sobram = restaurado.Keys.Except(atual.Keys).OrderBy(x => x).ToList();
        if (faltam.Count > 0 || sobram.Count > 0)
            return (false, "tabelas diferentes" +
                           (faltam.Count > 0 ? $"; faltam no backup: {string.Join(", ", faltam)}" : "") +
                           (sobram.Count > 0 ? $"; só no backup: {string.Join(", ", sobram)}" : ""));
        var totalAtual = atual.Values.Sum();
        var totalRestaurado = restaurado.Values.Sum();
        var ci = CultureInfo.GetCultureInfo("pt-BR");
        var resumo = $"{restaurado.Count} tabelas, {totalRestaurado.ToString("N0", ci)} linhas (banco atual: {totalAtual.ToString("N0", ci)})";
        if (totalRestaurado == 0 && totalAtual > 0) return (false, "o backup restaurado está vazio; " + resumo);
        if (totalAtual > 0 && (totalRestaurado < totalAtual * 0.8 || totalRestaurado > totalAtual * 1.2))
            return (false, "número de linhas muito diferente; " + resumo);
        return (true, resumo);
    }

    public static async Task<DateTime?> Ultimo(AppDbContext db, CancellationToken ct)
    {
        var v = await db.Configuracoes.Where(c => c.Chave == Chave).Select(c => c.Valor).FirstOrDefaultAsync(ct);
        return v is not null && DateTime.TryParse(v, CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d) ? d : null;
    }

    public static async Task Marcar(AppDbContext db, DateTime agoraUtc, CancellationToken ct)
    {
        var item = await db.Configuracoes.FirstOrDefaultAsync(c => c.Chave == Chave, ct);
        if (item is null)
        {
            item = new ConfiguracaoItem { Chave = Chave, Descricao = "Último teste de restauração do backup que deu certo (UTC)." };
            db.Configuracoes.Add(item);
        }
        item.Valor = agoraUtc.ToString("O", CultureInfo.InvariantCulture);
    }

    /// <summary>Restaura <paramref name="arquivo"/> (.7z ou .dump) e compara. Lança exceção se não conseguir restaurar.</summary>
    public static async Task<(bool Ok, string Texto)> Executar(Opcoes o, string arquivo, CancellationToken ct)
    {
        var tmp = Path.Combine(o.DataDir, "restauracao-tmp");
        if (Directory.Exists(tmp)) Directory.Delete(tmp, recursive: true);
        Directory.CreateDirectory(tmp);
        try
        {
            var dump = arquivo;
            if (arquivo.EndsWith(".7z", StringComparison.OrdinalIgnoreCase))
            {
                var senha = Credenciais.LerSenha(o.CredencialBackup)
                            ?? throw new InvalidOperationException("Senha do backup não cadastrada no Gerenciador de Credenciais.");
                await SevenZip.Extrair(o.SevenZipExe, senha, arquivo, tmp, ct);
                dump = Directory.EnumerateFiles(tmp, "*.dump").SingleOrDefault()
                       ?? throw new InvalidOperationException("O .7z não tem um .dump dentro.");
            }

            await Sql(o, "postgres", $"DROP DATABASE IF EXISTS {BancoTemporario}", ct);
            await Sql(o, "postgres", $"CREATE DATABASE {BancoTemporario}", ct);
            try
            {
                await PgRestore(o, dump, ct);
                var atual = await Contar(o, o.PostgresBanco, ct);
                var restaurado = await Contar(o, BancoTemporario, ct);
                return Comparar(atual, restaurado);
            }
            finally
            {
                NpgsqlConnection.ClearAllPools(); // libera conexões abertas no temporário antes do DROP
                await Sql(o, "postgres", $"DROP DATABASE IF EXISTS {BancoTemporario}", CancellationToken.None);
            }
        }
        finally
        {
            Directory.Delete(tmp, recursive: true);
        }
    }

    private static string Conexao(Opcoes o, string banco) => new NpgsqlConnectionStringBuilder(o.ConexaoPostgres) { Database = banco }.ConnectionString;

    private static async Task Sql(Opcoes o, string banco, string sql, CancellationToken ct)
    {
        await using var c = new NpgsqlConnection(Conexao(o, banco));
        await c.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(sql, c);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Linhas de cada tabela de todos os esquemas do sistema ("esquema.tabela" → linhas).</summary>
    private static async Task<Dictionary<string, long>> Contar(Opcoes o, string banco, CancellationToken ct)
    {
        await using var c = new NpgsqlConnection(Conexao(o, banco));
        await c.OpenAsync(ct);
        var tabelas = new List<string>();
        await using (var cmd = new NpgsqlCommand(
                         "select table_schema || '.' || table_name from information_schema.tables " +
                         "where table_type = 'BASE TABLE' and table_schema not in ('pg_catalog', 'information_schema') " +
                         "and left(table_schema, 3) <> 'pg_' order by 1", c)) // todos os esquemas do sistema, inclusive os que vierem
        {
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) tabelas.Add(r.GetString(0));
        }
        var contagens = new Dictionary<string, long>();
        foreach (var t in tabelas)
        {
            var partes = t.Split('.');
            await using var cmd = new NpgsqlCommand($"select count(*) from \"{partes[0]}\".\"{partes[1]}\"", c);
            contagens[t] = (long)(await cmd.ExecuteScalarAsync(ct))!;
        }
        return contagens;
    }

    private static async Task PgRestore(Opcoes o, string dump, CancellationToken ct)
    {
        var psi = new System.Diagnostics.ProcessStartInfo(Path.Combine(o.PostgresBin, "pg_restore.exe"))
        {
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var a in new[] { "--no-owner", "--no-privileges", "-h", o.PostgresHost, "-p", o.PostgresPorta.ToString(CultureInfo.InvariantCulture),
                     "-U", o.PostgresUsuario, "-d", BancoTemporario, dump })
            psi.ArgumentList.Add(a);
        psi.Environment["PGPASSWORD"] = o.PostgresSenha;
        using var p = System.Diagnostics.Process.Start(psi)!;
        var erro = await p.StandardError.ReadToEndAsync(ct);
        await p.WaitForExitAsync(ct);
        if (p.ExitCode != 0)
            throw new InvalidOperationException($"pg_restore terminou com código {p.ExitCode}: {erro.Trim()}");
    }
}
