using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using PulsarHabits.Dados;
using PulsarHabits.Telegram;

namespace PulsarHabits.Treino;

public sealed record NovoRecorde(string Exercicio, MelhorSerie Hoje, MelhorSerie Anterior, DateOnly DiaAnterior);

public sealed record MelhorMarca(string Exercicio, string Grupo, MelhorSerie Serie, DateOnly Dia);

/// <summary>
/// Recorde pessoal (C2.08): a melhor série do exercício no /treinei passa a melhor de toda a história,
/// comparando o 1RM estimado pela fórmula de Epley. Primeira vez com carga é base, não recorde. Regra pura.
/// </summary>
public static class RecordePessoal
{
    /// <summary>Diferença mínima no 1RM estimado para contar (ruído de arredondamento).</summary>
    public const double Margem = 0.1;

    private static IEnumerable<(string Chave, string Exercicio, string Grupo, MelhorSerie Serie, DateOnly Dia)> ComCarga(
        IEnumerable<(DateOnly Dia, SerieTreino S)> series) =>
        series.Where(x => x.S.CargaKg > 0 && x.S.Repeticoes > 0)
            .Select(x => (CatalogoExercicios.Normalizar(x.S.Exercicio), x.S.Exercicio, x.S.Grupo,
                new MelhorSerie(x.S.Repeticoes!.Value, x.S.CargaKg!.Value), x.Dia));

    public static List<NovoRecorde> Detectar(IEnumerable<SerieTreino> novas, IEnumerable<(DateOnly Dia, SerieTreino S)> historico)
    {
        var antes = ComCarga(historico).GroupBy(x => x.Chave)
            .ToDictionary(g => g.Key, g => g.MaxBy(x => (x.Serie.ForcaEstimada, x.Dia)));
        var r = new List<NovoRecorde>();
        foreach (var g in ComCarga(novas.Select(s => (DateOnly.MinValue, s))).GroupBy(x => x.Chave))
        {
            var hoje = g.MaxBy(x => x.Serie.ForcaEstimada);
            if (!antes.TryGetValue(g.Key, out var a)) continue; // primeira vez: base
            if (hoje.Serie.ForcaEstimada > a.Serie.ForcaEstimada + Margem)
                r.Add(new NovoRecorde(hoje.Exercicio, hoje.Serie, a.Serie, a.Dia));
        }
        return r;
    }

    public static string Texto(NovoRecorde n) =>
        string.Format(CultureInfo.GetCultureInfo("pt-BR"),
            "🏆 Recorde pessoal: {0} {1:0.#} kg x{2}, 1RM estimado {3:0.#} kg (antes {4:0.#} kg x{5} em {6:dd/MM}, {7:0.#} kg)",
            n.Exercicio, n.Hoje.CargaKg, n.Hoje.Repeticoes, n.Hoje.ForcaEstimada,
            n.Anterior.CargaKg, n.Anterior.Repeticoes, n.DiaAnterior, n.Anterior.ForcaEstimada);

    /// <summary>Melhor marca de cada exercício com carga, para o /recordes.</summary>
    public static List<MelhorMarca> Melhores(IEnumerable<(DateOnly Dia, SerieTreino S)> historico) =>
        ComCarga(historico).GroupBy(x => x.Chave)
            .Select(g => g.OrderByDescending(x => x.Serie.ForcaEstimada).ThenBy(x => x.Dia).First())
            .Select(x => new MelhorMarca(x.Exercicio, x.Grupo, x.Serie, x.Dia))
            .OrderBy(m => m.Grupo).ThenByDescending(m => m.Serie.ForcaEstimada)
            .ToList();
}

/// <summary>/recordes — melhor marca de cada exercício (1RM estimado).</summary>
public sealed class ComandoRecordes : IComando
{
    public string Nome => "recordes";
    public string Ajuda => "/recordes — melhor marca de cada exercício com carga (1RM estimado por Epley)";

    public async Task Executar(ContextoMensagem ctx, string argumentos, CancellationToken ct)
    {
        var series = await ctx.Db.Series
            .Join(ctx.Db.SessoesTreino, s => s.SessaoId, x => x.Id, (s, x) => new { x.DiaLocal, Serie = s })
            .ToListAsync(ct);
        var melhores = RecordePessoal.Melhores(series.Select(x => (x.DiaLocal, x.Serie)));
        if (melhores.Count == 0)
        {
            ctx.Responder("Ainda não há exercício com carga registrado. Use /treinei Supino reto barra 3x8 60kg.");
            return;
        }
        var ci = CultureInfo.GetCultureInfo("pt-BR");
        var quebrados = await ctx.Db.Recordes.CountAsync(ct);
        var sb = new StringBuilder("Melhores marcas (1RM estimado):\n");
        foreach (var g in melhores.GroupBy(m => m.Grupo))
        {
            sb.AppendLine(g.Key + ":");
            foreach (var m in g)
                sb.AppendLine(string.Format(ci, "• {0}: {1:0.#} kg x{2} ({3:0.#} kg) em {4:dd/MM}",
                    m.Exercicio, m.Serie.CargaKg, m.Serie.Repeticoes, m.Serie.ForcaEstimada, m.Dia));
        }
        sb.Append($"Recordes avisados no /treinei até hoje: {quebrados}.");
        ctx.Responder(sb.ToString());
    }
}
