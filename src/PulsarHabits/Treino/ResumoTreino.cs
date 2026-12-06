using System.Globalization;
using System.Text;
using PulsarHabits.Dados;

namespace PulsarHabits.Treino;

public sealed record ItemDia(string Exercicio, int Series, int? Repeticoes, double? CargaKg);

/// <summary>VolumeKg fica só para cálculo; o texto mostra a carga informada de cada exercício.</summary>
public sealed record GrupoDia(string Grupo, int Exercicios, int Series, double VolumeKg, IReadOnlyList<ItemDia> Itens);

/// <summary>Treino de um dia inteiro: todos os /treinei do dia somados.</summary>
public sealed record ResumoDia(DateOnly Dia, IReadOnlyList<GrupoDia> Grupos, int BoxeRounds)
{
    public int Exercicios => Grupos.Sum(g => g.Exercicios);
    public int Series => Grupos.Sum(g => g.Series);
    public double VolumeKg => Grupos.Sum(g => g.VolumeKg);
    public bool Vazio => Grupos.Count == 0 && BoxeRounds == 0;
}

/// <summary>Comparação do dia com o treino anterior, só nos grupos que os dois têm em comum.</summary>
public sealed record ComparacaoTreino(DateOnly DiaAnterior, IReadOnlyList<string> GruposEmComum,
    int SeriesHoje, int SeriesAntes, double VolumeHoje, double VolumeAntes)
{
    /// <summary>Variação % do volume; nulo se não havia carga no anterior.</summary>
    public double? VariacaoVolumePercentual =>
        VolumeAntes > 0 ? Math.Round((VolumeHoje - VolumeAntes) / VolumeAntes * 100, 1) : null;
}

/// <summary>Regras puras do resumo diário de treino (sem banco, sem IA).</summary>
public static class ResumoTreino
{
    /// <summary>Volume de uma linha = séries × repetições × carga. Sem repetição ou carga, conta 0 (peso corporal, cardio).</summary>
    public static double Volume(SerieTreino s) =>
        s.Repeticoes is { } r && s.CargaKg is { } c ? Math.Max(1, s.Series) * r * c : 0;

    public static string GrupoOuOutros(string? grupo) =>
        string.IsNullOrWhiteSpace(grupo) ? "outros" : grupo.Trim().ToLowerInvariant();

    public static ResumoDia Resumir(DateOnly dia, IEnumerable<SessaoTreino> sessoesDoDia)
    {
        var lista = sessoesDoDia.ToList();
        var grupos = lista.SelectMany(s => s.Series)
            .GroupBy(s => GrupoOuOutros(s.Grupo))
            .Select(g => new GrupoDia(g.Key, g.Count(), g.Sum(x => Math.Max(1, x.Series)), g.Sum(Volume),
                g.Select(x => new ItemDia(x.Exercicio, Math.Max(1, x.Series), x.Repeticoes, x.CargaKg)).ToList()))
            .OrderByDescending(g => g.Series).ThenBy(g => g.Grupo)
            .ToList();
        return new ResumoDia(dia, grupos, lista.Sum(s => s.BoxeRounds ?? 0));
    }

    /// <summary>
    /// Compara o dia com o treino anterior mais recente que tenha pelo menos um grupo em comum.
    /// Nulo se não houver (ex.: primeiro treino desses grupos).
    /// </summary>
    public static ComparacaoTreino? Comparar(ResumoDia hoje, IEnumerable<ResumoDia> anteriores)
    {
        var gruposHoje = hoje.Grupos.Select(g => g.Grupo).ToHashSet();
        var anterior = anteriores
            .Where(a => a.Dia < hoje.Dia && a.Grupos.Any(g => gruposHoje.Contains(g.Grupo)))
            .OrderByDescending(a => a.Dia)
            .FirstOrDefault();
        if (anterior is null) return null;

        var comuns = anterior.Grupos.Select(g => g.Grupo).Where(gruposHoje.Contains).OrderBy(g => g).ToList();
        GrupoDia[] Filtrar(ResumoDia r) => r.Grupos.Where(g => comuns.Contains(g.Grupo)).ToArray();
        var h = Filtrar(hoje);
        var a = Filtrar(anterior);
        return new ComparacaoTreino(anterior.Dia, comuns,
            h.Sum(g => g.Series), a.Sum(g => g.Series), h.Sum(g => g.VolumeKg), a.Sum(g => g.VolumeKg));
    }

    public static string Texto(ResumoDia d, ComparacaoTreino? c)
    {
        var ci = CultureInfo.GetCultureInfo("pt-BR");
        var sb = new StringBuilder(string.Format(ci, "Treino de {0:dd/MM}: {1} exercício(s), {2} séries", d.Dia, d.Exercicios, d.Series));
        if (d.BoxeRounds > 0) sb.Append(string.Format(ci, ", boxe {0} rounds", d.BoxeRounds));
        sb.AppendLine(".");
        foreach (var g in d.Grupos)
        {
            sb.AppendLine(string.Format(ci, "{0} ({1} séries):", g.Grupo, g.Series));
            foreach (var i in g.Itens)
                sb.AppendLine(string.Format(ci, "• {0}: {1}x{2}{3}", i.Exercicio, i.Series, i.Repeticoes?.ToString() ?? "?",
                    i.CargaKg is { } kg ? string.Format(ci, " · {0:0.#} kg", kg) : ""));
        }

        if (c is null)
        {
            if (d.Grupos.Count > 0) sb.Append("Primeiro treino com esses grupos: a comparação aparece no próximo.");
        }
        else
        {
            sb.Append(string.Format(ci, "Comparado com {0:dd/MM} ({1}): séries {2} → {3}.",
                c.DiaAnterior, string.Join(", ", c.GruposEmComum), c.SeriesAntes, c.SeriesHoje));
        }
        return sb.ToString().TrimEnd();
    }

    /// <summary>"treinei Supino reto barra 3x8 60kg, ..., boxe 6 rounds": o dia em formato de comando, para copiar e reenviar.</summary>
    public static string ComandoParaRepetir(ResumoDia d)
    {
        var partes = d.Grupos.SelectMany(g => g.Itens)
            .Select(i => ValidacaoTreino.Trecho(i.Exercicio,
                new ExercicioInterpretado { Series = i.Series, Repeticoes = i.Repeticoes, CargaKg = i.CargaKg }))
            .ToList();
        if (d.BoxeRounds > 0) partes.Add($"boxe {d.BoxeRounds} rounds");
        return "treinei " + string.Join(", ", partes);
    }
}
