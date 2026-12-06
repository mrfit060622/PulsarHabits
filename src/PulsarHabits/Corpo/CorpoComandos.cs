using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PulsarHabits.Dados;
using PulsarHabits.IA;
using PulsarHabits.Telegram;

namespace PulsarHabits.Corpo;

internal static class Numero
{
    /// <summary>Aceita "92,4", "92.4" e a unidade junto: "108cm", "94,5 kg".</summary>
    public static bool Ler(string texto, out double valor)
    {
        var t = texto.Trim().ToLowerInvariant();
        foreach (var unidade in new[] { "cm", "kg" })
            if (t.EndsWith(unidade)) { t = t[..^unidade.Length].TrimEnd(); break; }
        return double.TryParse(t.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out valor);
    }
}

public sealed class ComandoPeso : IComando
{
    public string Nome => "peso";
    public string Ajuda => "/peso 92,4 — registra o peso (em jejum, ao acordar)";

    public async Task Executar(ContextoMensagem ctx, string argumentos, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(argumentos))
        {
            var ultimo = await BotoesPeso.UltimoPeso(ctx.Db, ct);
            ctx.Responder(BotoesPeso.Pergunta(ultimo), ultimo is { } u ? BotoesPeso.Botoes(u) : null);
            return;
        }
        if (!Numero.Ler(argumentos, out var peso) || peso is < 30 or > 300)
        {
            ctx.Responder("Use: /peso 92,4");
            return;
        }
        await Registrar(ctx, peso, ct);
    }

    public static async Task Registrar(ContextoMensagem ctx, double peso, CancellationToken ct)
    {
        var hoje = Horario.HojeLocal;
        ctx.Db.Medidas.Add(new Medida { RegistradaEm = DateTime.UtcNow, DiaLocal = hoje, PesoKg = peso });
        await ctx.Db.SaveChangesAsync(ct);

        var registros = await ctx.Db.Medidas
            .Where(m => m.PesoKg != null && m.DiaLocal >= hoje.AddDays(-14))
            .OrderBy(m => m.RegistradaEm).Select(m => new { m.DiaLocal, m.PesoKg })
            .ToListAsync(ct);
        var serie = registros.Select(r => (r.DiaLocal, r.PesoKg!.Value)).ToList();
        var media = Peso.Media7Dias(serie, hoje);
        var ritmo = Peso.RitmoSemanalPercentual(serie, hoje);

        var ci = CultureInfo.GetCultureInfo("pt-BR");
        var sb = new StringBuilder(string.Format(ci, "Peso registrado: {0:0.0} kg.", peso));
        if (media is not null) sb.Append(string.Format(ci, "\nMédia de 7 dias: {0:0.0} kg.", media));
        if (ritmo is not null) sb.Append(string.Format(ci, "\nRitmo: {0:+0.00;-0.00}% por semana.", ritmo));
        else sb.Append("\nO ritmo semanal aparece após 2 semanas de registros.");
        ctx.Responder(sb.ToString());
    }
}

/// <summary>Peso em um toque: botões em volta do último peso (passo de 0,2 kg).</summary>
public static class BotoesPeso
{
    private static readonly double[] Passos = [-0.8, -0.6, -0.4, -0.2, 0, 0.2, 0.4, 0.6, 0.8];
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    public static IReadOnlyList<IReadOnlyList<Botao>> Botoes(double ultimo) =>
        Passos.Select(p => Math.Round(ultimo + p, 1))
            .Chunk(3)
            .Select(linha => (IReadOnlyList<Botao>)linha
                .Select(v => new Botao(v.ToString("0.0", Br), "peso:" + v.ToString("0.0", CultureInfo.InvariantCulture)))
                .ToList())
            .ToList();

    public static string Pergunta(double? ultimo) => ultimo is null
        ? "Use: /peso 92,4 (em jejum, ao acordar)."
        : string.Format(Br, "Peso de hoje, em jejum? O último foi {0:0.0} kg. Toque no valor ou envie /peso 94,3.", ultimo);

    public static async Task<double?> UltimoPeso(AppDbContext db, CancellationToken ct) =>
        await db.Medidas.Where(m => m.PesoKg != null).OrderByDescending(m => m.RegistradaEm).Select(m => m.PesoKg).FirstOrDefaultAsync(ct)
        ?? (await Perfis.Obter(db, ct)).PesoKg;
}

/// <summary>Botão de peso: peso:94.6</summary>
public sealed class CallbackPeso : IFluxoCallback
{
    public string Prefixo => "peso";

    public async Task Executar(ContextoMensagem ctx, string dados, CancellationToken ct)
    {
        if (!double.TryParse(dados, NumberStyles.Float, CultureInfo.InvariantCulture, out var peso) || peso is < 30 or > 300) return;
        // clique repetido no mesmo valor não duplica
        var limite = DateTime.UtcNow.AddMinutes(-10);
        if (await ctx.Db.Medidas.AnyAsync(m => m.PesoKg == peso && m.RegistradaEm > limite, ct)) return;
        await ComandoPeso.Registrar(ctx, peso, ct);
    }
}

public sealed class ComandoCintura : IComando
{
    public string Nome => "cintura";
    public string Ajuda => "/cintura 101 — registra a cintura (cm, na altura do umbigo)";

    public async Task Executar(ContextoMensagem ctx, string argumentos, CancellationToken ct)
    {
        if (!Numero.Ler(argumentos, out var cm) || cm is < 40 or > 200)
        {
            ctx.Responder("Use: /cintura 101");
            return;
        }
        var anterior = await ctx.Db.Medidas.Where(m => m.CinturaCm != null)
            .OrderByDescending(m => m.RegistradaEm).Select(m => m.CinturaCm).FirstOrDefaultAsync(ct);
        ctx.Db.Medidas.Add(new Medida { RegistradaEm = DateTime.UtcNow, DiaLocal = Horario.HojeLocal, CinturaCm = cm });

        var ci = CultureInfo.GetCultureInfo("pt-BR");
        var perfil = await Perfis.Obter(ctx.Db, ct);
        var texto = string.Format(ci, "Cintura registrada: {0:0.0} cm.", cm);
        if (anterior is not null) texto += string.Format(ci, " Anterior: {0:0.0} cm ({1:+0.0;-0.0} cm).", anterior, cm - anterior);
        if (perfil.AlturaCm is { } alt) texto += string.Format(ci, "\nRelação cintura-altura: {0:0.00} (referência de saúde: abaixo de 0,50).", cm / alt);
        ctx.Responder(texto);
    }
}

// ---------------------------------------------------------------- foto do corpo
public sealed class AnaliseFotos
{
    /// <summary>Pose da foto ATUAL: frente | lado | costas | outra.</summary>
    public string? Pose { get; set; }
    /// <summary>Data (yyyy-MM-dd) da foto anterior da mesma pose usada na comparação; nulo se não havia.</summary>
    public string? ComparadaCom { get; set; }
    public List<string> MudancasVisiveis { get; set; } = [];
    public string? OQueOsNumerosMostram { get; set; }
    public string? QualidadeDaFoto { get; set; }
    public string? Confianca { get; set; }
    public string? ProximoPasso { get; set; }
}

public sealed class CorpoService(IAiEngine ia)
{
    public static Task<FotoProgresso?> FotoRepetida(AppDbContext db, string? hash, CancellationToken ct) =>
        string.IsNullOrEmpty(hash)
            ? Task.FromResult<FotoProgresso?>(null)
            : db.FotosProgresso.FirstOrDefaultAsync(f => f.Hash == hash, ct);

    public const string Protocolo =
        "Protocolo para comparar: a cada 2 semanas, sábado ao acordar, em jejum, mesmo lugar e luz, mesma roupa, câmera na altura do umbigo; 3 fotos: frente, lado e costas (pode mandar as três juntas).";

    public async Task RegistrarFoto(ContextoMensagem ctx, MensagemEntrada fotoEntrada, CancellationToken ct)
    {
        var hoje = Horario.HojeLocal;
        // Mesma imagem (mesmo hash) de novo: compararia a foto com ela mesma. Avisa e não chama a IA.
        if (await FotoRepetida(ctx.Db, fotoEntrada.MidiaHash, ct) is { } repetida)
        {
            ctx.Responder($"Essa foto já foi registrada em {repetida.DiaLocal:dd/MM}. Para comparar, tire uma foto nova (mesmo lugar, luz e roupa).");
            return;
        }
        // "Antes" = conjunto do dia mais recente anterior a hoje (uma foto por pose). Fotos de hoje não entram.
        var recentes = await ctx.Db.FotosProgresso
            .OrderByDescending(f => f.RegistradaEm)
            .Take(20)
            .ToListAsync(ct);
        var anteriores = FotosCorpo.Anteriores(recentes, hoje).Where(a => File.Exists(a.Caminho)).ToList();
        var posesDeHoje = recentes.Where(f => f.DiaLocal == hoje).Select(f => f.Pose).ToList();
        var medidas = await ctx.Db.Medidas
            .Where(m => m.DiaLocal >= hoje.AddDays(-60))
            .OrderBy(m => m.DiaLocal)
            .Select(m => new { dia = m.DiaLocal.ToString("yyyy-MM-dd"), peso_kg = m.PesoKg, cintura_cm = m.CinturaCm })
            .ToListAsync(ct);

        var arquivos = new List<string> { fotoEntrada.MidiaCaminho! };
        arquivos.AddRange(anteriores.Select(a => a.Caminho));

        var r = await ia.Executar(new PedidoIa(
            "treino",
            "Tarefa \"comparar_fotos\". A primeira imagem é a ATUAL; as demais são ANTERIORES, na ordem de `fotos_anteriores`. " +
            "Identifique a pose da ATUAL e compare só com a ANTERIOR da mesma pose. Responda em JSON no formato definido.",
            Contexto: new
            {
                hoje = hoje.ToString("yyyy-MM-dd"),
                fotos_anteriores = anteriores.Select(a => new { dia = a.DiaLocal.ToString("yyyy-MM-dd"), pose = a.Pose ?? "desconhecida" }),
                poses_ja_registradas_hoje = posesDeHoje.Where(p => p is not null),
                medidas,
            },
            Arquivos: arquivos,
            MaxTurnos: 8,
            TimeoutSegundos: 240,
            CorrelacaoId: ctx.Entrada.CorrelacaoId,
            EsquemaJson: Esquemas.AnaliseFotos), ct);

        var analise = JsonResposta.Ler<AnaliseFotos>(r);
        var pose = FotosCorpo.NormalizarPose(analise.Pose);
        posesDeHoje.Add(pose);

        var titulo = DateOnly.TryParse(analise.ComparadaCom, CultureInfo.InvariantCulture, out var dataAnterior)
            ? $"Foto de {pose} · comparação com {dataAnterior:dd/MM}:"
            : $"Foto de {pose} · base registrada (não havia foto anterior dessa pose):";
        var resumo = new StringBuilder(titulo + "\n");
        foreach (var m in analise.MudancasVisiveis) resumo.AppendLine("• " + m);
        if (!string.IsNullOrWhiteSpace(analise.OQueOsNumerosMostram)) resumo.AppendLine(analise.OQueOsNumerosMostram);
        if (!string.IsNullOrWhiteSpace(analise.QualidadeDaFoto)) resumo.AppendLine("Foto: " + analise.QualidadeDaFoto);
        if (!string.IsNullOrWhiteSpace(analise.ProximoPasso)) resumo.AppendLine("Próximo passo: " + analise.ProximoPasso);

        ctx.Db.FotosProgresso.Add(new FotoProgresso
        {
            RegistradaEm = DateTime.UtcNow,
            DiaLocal = hoje,
            Caminho = fotoEntrada.MidiaCaminho!,
            Hash = fotoEntrada.MidiaHash,
            Pose = pose,
            EntradaId = fotoEntrada.Id,
            AnaliseJson = JsonSerializer.Serialize(analise),
            Resumo = resumo.ToString(),
        });

        var fim = FotosCorpo.LinhaConjunto(posesDeHoje);
        if (posesDeHoje.Count == 1) fim += "\n" + Protocolo; // protocolo só na primeira foto do dia
        ctx.Responder(resumo.ToString().TrimEnd() + "\n\n" + fim);
    }
}
