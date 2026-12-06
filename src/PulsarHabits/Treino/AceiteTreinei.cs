using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using PulsarHabits.IA;

namespace PulsarHabits.Treino;

/// <summary>Um caso de tests\treinei.json: frase e o que o /treinei deve entender dela.</summary>
public sealed class CasoTreinei
{
    public string Texto { get; set; } = "";
    public List<ExercicioEsperado> Exercicios { get; set; } = [];
    public List<BoxeEsperado> Boxe { get; set; } = [];
    /// <summary>true = grava direto (nomes padrão); false = devolve o comando corrigido para confirmar.</summary>
    public bool Grava { get; set; }
}

public sealed class ExercicioEsperado
{
    public string Codigo { get; set; } = "";
    /// <summary>Outros códigos aceitos quando a frase é ambígua ("remada").</summary>
    public List<string>? Ou { get; set; }
    public int Series { get; set; }
    public int? Repeticoes { get; set; }
    public double? CargaKg { get; set; }
}

public sealed class BoxeEsperado
{
    public int Rounds { get; set; }
    public double? MinutosPorRound { get; set; }
    public string? Foco { get; set; }
}

/// <summary>
/// Aceite da C2.08: as frases de tests\treinei.json passam pelo mesmo caminho do /treinei (agente + ValidacaoTreino)
/// e são comparadas com o esperado. Rodar: PulsarHabits.exe --aceite-treinei tests\treinei.json (scripts\testar-treinei.ps1).
/// </summary>
public static class AceiteTreinei
{
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    public static List<CasoTreinei> Ler(string json) =>
        JsonSerializer.Deserialize<List<CasoTreinei>>(json, JsonResposta.Opcoes) ?? [];

    private static string Desc(int series, int? reps, double? carga) =>
        string.Format(Br, "{0}x{1}{2}", series, reps?.ToString() ?? "?", carga is { } c ? string.Format(Br, " {0:0.#}kg", c) : "");

    /// <summary>Diferenças entre o esperado e o que o agente + a validação produziram. Vazia = acerto. Regra pura.</summary>
    public static List<string> Diferencas(CasoTreinei caso, TreinoInterpretado t, Catalogo catalogo)
    {
        var dif = new List<string>();
        var reais = t.Exercicios.Select(e => (Codigo: catalogo.NomeExato(e.NomeEscrito)?.Codigo ?? e.Codigo ?? "?", e)).ToList();
        foreach (var esp in caso.Exercicios)
        {
            var aceitos = new HashSet<string>([esp.Codigo, .. esp.Ou ?? []]);
            var i = reais.FindIndex(r => aceitos.Contains(r.Codigo));
            if (i < 0) { dif.Add($"faltou {esp.Codigo}"); continue; }
            var (codigo, e) = reais[i];
            reais.RemoveAt(i);
            var cargaOk = esp.CargaKg is null ? e.CargaKg is null : e.CargaKg is { } c && Math.Abs(c - esp.CargaKg.Value) < 0.01;
            if (Math.Max(1, e.Series) != esp.Series || e.Repeticoes != esp.Repeticoes || !cargaOk)
                dif.Add($"{codigo}: {Desc(e.Series, e.Repeticoes, e.CargaKg)} (esperado {Desc(esp.Series, esp.Repeticoes, esp.CargaKg)})");
        }
        dif.AddRange(reais.Select(r => $"sobrou {r.Codigo}"));

        static string B(int? r, double? m, string? f) => string.Format(Br, "{0}r {1:0.#}min {2}", r, m, f ?? "-");
        var boxeReal = (t.Boxe ?? []).Where(b => b.Rounds is > 0)
            .Select(b => B(b.Rounds, b.MinutosPorRound, FocoBoxe.Normalizar(b.Foco))).Order().ToList();
        var boxeEsp = caso.Boxe.Select(b => B(b.Rounds, b.MinutosPorRound, b.Foco)).Order().ToList();
        if (!boxeReal.SequenceEqual(boxeEsp))
            dif.Add($"boxe [{string.Join("; ", boxeReal)}] (esperado [{string.Join("; ", boxeEsp)}])");

        var grava = ValidacaoTreino.Validar(t, catalogo).Ok;
        if (grava != caso.Grava) dif.Add(grava ? "gravaria direto (esperado pedir confirmação)" : "pediria confirmação (esperado gravar)");
        return dif;
    }

    /// <summary>Roda todos os casos no agente real. Devolve acertos e total.</summary>
    public static async Task<(int Acertos, int Total)> Rodar(IAiEngine ia, Catalogo catalogo, IReadOnlyList<CasoTreinei> casos,
        Action<string> escrever, CancellationToken ct)
    {
        var acertos = 0;
        for (var i = 0; i < casos.Count; i++)
        {
            var caso = casos[i];
            var relogio = Stopwatch.StartNew();
            try
            {
                var t = await ComandoTreinei.Interpretar(ia, catalogo, caso.Texto, $"aceite-treinei-{i + 1}", ct);
                var dif = Diferencas(caso, t, catalogo);
                if (dif.Count == 0) acertos++;
                escrever($"{i + 1,2}. {(dif.Count == 0 ? "ok  " : "ERRO")} {relogio.ElapsedMilliseconds / 1000.0:0.0}s: {caso.Texto}"
                         + (dif.Count == 0 ? "" : "\n      " + string.Join("\n      ", dif)));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                escrever($"{i + 1,2}. ERRO {ex.GetType().Name}: {ex.Message} | {caso.Texto}");
            }
        }
        escrever($"Acerto: {acertos}/{casos.Count} ({(casos.Count == 0 ? 0 : acertos * 100 / casos.Count)}%). Meta: 20/20.");
        return (acertos, casos.Count);
    }
}
