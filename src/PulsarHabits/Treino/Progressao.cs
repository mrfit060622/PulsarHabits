using System.Globalization;
using System.Text;

namespace PulsarHabits.Treino;

public enum Tendencia { Subiu, Igual, Caiu, Novo }

/// <summary>Melhor série do exercício no dia (maior força estimada).</summary>
public sealed record MelhorSerie(int Repeticoes, double CargaKg)
{
    public double ForcaEstimada => Progressao.Epley(CargaKg, Repeticoes);
}

public sealed record ProgressaoExercicio(string Exercicio, Tendencia Tendencia, MelhorSerie Hoje, MelhorSerie? Antes, DateOnly? DiaAntes);

/// <summary>
/// Progressão de força por exercício: a melhor série do dia contra a melhor da última vez que o mesmo exercício foi feito.
/// Força estimada pela fórmula de Epley (1RM ≈ carga × (1 + reps/30)), então mais carga ou mais repetições contam.
/// Regra pura; só entram séries com carga e repetições.
/// </summary>
public static class Progressao
{
    /// <summary>Variação menor que 1% conta como "manteve" (ruído de arredondamento de carga).</summary>
    public const double Margem = 0.01;

    public static double Epley(double cargaKg, int repeticoes) =>
        repeticoes <= 1 ? cargaKg : cargaKg * (1 + repeticoes / 30.0);

    private static MelhorSerie? Melhor(IEnumerable<ItemDia> itens) =>
        itens.Where(i => i.CargaKg > 0 && i.Repeticoes > 0)
            .Select(i => new MelhorSerie(i.Repeticoes!.Value, i.CargaKg!.Value))
            .MaxBy(m => m.ForcaEstimada);

    private static IEnumerable<IGrouping<string, ItemDia>> PorExercicio(ResumoDia d) =>
        d.Grupos.SelectMany(g => g.Itens).GroupBy(i => CatalogoExercicios.Normalizar(i.Exercicio));

    /// <summary>Melhor série da última vez que o exercício foi feito (para a carga sugerida do plano).</summary>
    public static MelhorSerie? UltimaMelhor(string exercicio, IEnumerable<ResumoDia> dias)
    {
        var chave = CatalogoExercicios.Normalizar(exercicio);
        foreach (var d in dias.OrderByDescending(d => d.Dia))
            if (PorExercicio(d).FirstOrDefault(g => g.Key == chave) is { } mesmo && Melhor(mesmo) is { } m) return m;
        return null;
    }

    public static List<ProgressaoExercicio> Calcular(ResumoDia hoje, IEnumerable<ResumoDia> anteriores)
    {
        var antes = anteriores.Where(a => a.Dia < hoje.Dia).OrderByDescending(a => a.Dia).ToList();
        var resultado = new List<ProgressaoExercicio>();
        foreach (var ex in PorExercicio(hoje))
        {
            var melhorHoje = Melhor(ex);
            if (melhorHoje is null) continue; // peso corporal / sem carga: fora da comparação

            MelhorSerie? melhorAntes = null;
            DateOnly? diaAntes = null;
            foreach (var a in antes)
            {
                var mesmo = PorExercicio(a).FirstOrDefault(g => g.Key == ex.Key);
                if (mesmo is null || Melhor(mesmo) is not { } m) continue;
                melhorAntes = m;
                diaAntes = a.Dia;
                break;
            }

            var tendencia = melhorAntes is null
                ? Tendencia.Novo
                : ((melhorHoje.ForcaEstimada - melhorAntes.ForcaEstimada) / melhorAntes.ForcaEstimada) switch
                {
                    > Margem => Tendencia.Subiu,
                    < -Margem => Tendencia.Caiu,
                    _ => Tendencia.Igual,
                };
            resultado.Add(new ProgressaoExercicio(ex.First().Exercicio, tendencia, melhorHoje, melhorAntes, diaAntes));
        }
        return resultado;
    }

    /// <summary>Uma linha por exercício comparado e um placar no fim. Nulo se não há nada com carga.</summary>
    public static string? Texto(IReadOnlyList<ProgressaoExercicio> p)
    {
        if (p.Count == 0) return null;
        var ci = CultureInfo.GetCultureInfo("pt-BR");
        string S(MelhorSerie m) => string.Format(ci, "{0:0.#} kg x{1}", m.CargaKg, m.Repeticoes);

        var comparados = p.Where(x => x.Tendencia != Tendencia.Novo).ToList();
        var novos = p.Where(x => x.Tendencia == Tendencia.Novo).Select(x => x.Exercicio).ToList();
        var sb = new StringBuilder();
        if (comparados.Count > 0)
        {
            sb.AppendLine("Progressão (melhor série vs última vez):");
            foreach (var x in comparados.OrderBy(x => x.Tendencia))
            {
                var seta = x.Tendencia switch { Tendencia.Subiu => "↑", Tendencia.Caiu => "↓", _ => "=" };
                sb.AppendLine(x.Tendencia == Tendencia.Igual
                    ? $"{seta} {x.Exercicio}: {S(x.Hoje)}"
                    : string.Format(ci, "{0} {1}: {2} → {3} ({4:dd/MM})", seta, x.Exercicio, S(x.Antes!), S(x.Hoje), x.DiaAntes));
            }
            sb.AppendLine(string.Format(ci, "Placar: {0} ↑ · {1} = · {2} ↓",
                comparados.Count(x => x.Tendencia == Tendencia.Subiu),
                comparados.Count(x => x.Tendencia == Tendencia.Igual),
                comparados.Count(x => x.Tendencia == Tendencia.Caiu)));
        }
        if (novos.Count > 0)
            sb.AppendLine("Primeira vez com carga (base para a próxima): " + string.Join(", ", novos) + ".");
        return sb.ToString().TrimEnd();
    }
}
