using System.Globalization;
using System.Text;
using PulsarHabits.Treino;

namespace PulsarHabits.Rotinas;

/// <summary>Tudo que o resumo das 21h precisa, já buscado do banco.</summary>
public sealed record DadosResumoNoite(
    DateOnly Hoje,
    double Kcal,
    double ProteinaG,
    int Refeicoes,
    int? MetaKcal,
    int? MetaProteinaG,
    ResumoDia? Treino,
    bool DiaDeTreino,
    double? MediaPesoHoje,
    double? MediaPesoSemanaPassada,
    int Sequencia,
    IReadOnlyList<string> Alertas,
    string? Ingles = null);

/// <summary>Resumo das 21h: o que faltou e como fechar, não só os números. Regra pura.</summary>
public static class ResumoNoite
{
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    // Referências de proteína (TACO / rótulo comum): frango grelhado 31 g/100 g, whey 24 g/dose, ovo 6 g/unidade.
    private const double ProteinaFrangoPorGrama = 0.31;
    private const double ProteinaPorDoseWhey = 24;
    private const double ProteinaPorOvo = 6;

    /// <summary>Abaixo disso, a diferença está dentro do erro da estimativa da foto.</summary>
    public const double FaltaMinimaG = 20;
    /// <summary>Acima disso, não dá para fechar só no jantar sem exagerar.</summary>
    public const double FaltaMaximaNoJantarG = 90;

    public static string Texto(DadosResumoNoite d)
    {
        var sb = new StringBuilder(string.Format(Br, "Resumo de {0:dd/MM}\n", d.Hoje));

        // comida
        if (d.Refeicoes == 0)
        {
            sb.AppendLine("Comida: nada registrado hoje. Ainda conta se registrar agora: 📷 Refeição → repetir uma recente.");
        }
        else
        {
            sb.Append(string.Format(Br, "Comida ({0} refeição(ões)): {1:0} kcal", d.Refeicoes, d.Kcal));
            if (d.MetaKcal is { } mk) sb.Append(string.Format(Br, " de {0}", mk));
            sb.Append(string.Format(Br, " · {0:0} g de proteína", d.ProteinaG));
            if (d.MetaProteinaG is { } mp) sb.Append(string.Format(Br, " de {0} g", mp));
            sb.AppendLine(".");
            if (d.MetaProteinaG is { } meta && SugestaoProteina(meta - d.ProteinaG) is { } sugestao) sb.AppendLine(sugestao);
            if (d.MetaKcal is { } metaK && d.Kcal > metaK * 1.1)
                sb.AppendLine(string.Format(Br, "Passou {0:0} kcal da meta. Um dia não muda nada; a média da semana, sim.", d.Kcal - metaK));
        }

        // treino
        if (d.Treino is { Vazio: false } t)
        {
            var grupos = string.Join(", ", t.Grupos.Select(g => g.Grupo));
            sb.Append(string.Format(Br, "Treino: {0} exercício(s), {1} séries", t.Exercicios, t.Series));
            if (grupos.Length > 0) sb.Append($" ({grupos})");
            if (t.BoxeRounds > 0) sb.Append(string.Format(Br, ", boxe {0} rounds", t.BoxeRounds));
            sb.AppendLine(".");
        }
        else
        {
            sb.AppendLine(d.DiaDeTreino ? "Treino: nada registrado (era dia de treino)." : "Treino: descanso.");
        }

        // peso
        if (d.MediaPesoHoje is { } media)
        {
            sb.Append(string.Format(Br, "Peso (média de 7 dias): {0:0.0} kg", media));
            if (d.MediaPesoSemanaPassada is { } antes)
                sb.Append(string.Format(Br, " ({0:+0.0;-0.0;0.0} kg na semana)", media - antes));
            sb.AppendLine(".");
        }
        else
        {
            sb.AppendLine("Peso: nenhum registro nos últimos 7 dias. Amanhã cedo o bom-dia traz os botões.");
        }

        if (d.Ingles is not null) sb.AppendLine(d.Ingles);

        // constância
        if (d.Sequencia >= 2) sb.AppendLine(string.Format(Br, "Sequência: {0} dias seguidos registrando.", d.Sequencia));
        else if (d.Sequencia == 0) sb.AppendLine("Hoje ficou sem nenhum registro: a sequência zerou. Amanhã recomeça.");

        if (d.Alertas.Count > 0)
        {
            sb.AppendLine().AppendLine("Pontos de atenção:");
            foreach (var a in d.Alertas) sb.AppendLine("• " + a);
        }
        if (BomDia.LinhaAmanha(d.Hoje.DayOfWeek) is { } amanha) sb.AppendLine().AppendLine(amanha);
        return sb.ToString().Replace("\r\n", "\n").TrimEnd(); // AppendLine no Windows gera \r\n
    }

    /// <summary>O que comer para fechar a proteína do dia. Nulo se já bateu (ou faltou menos que o erro da estimativa).</summary>
    public static string? SugestaoProteina(double faltaG)
    {
        if (faltaG < FaltaMinimaG) return null;
        if (faltaG > FaltaMaximaNoJantarG)
            return string.Format(Br,
                "Faltam {0:0} g de proteína: não dá para fechar só no jantar. Amanhã, cerca de 40 g por refeição (≈ 130 g de frango grelhado ou 1,5 dose de whey).",
                faltaG);

        var frango = Math.Round(faltaG / ProteinaFrangoPorGrama / 10) * 10;
        var doses = Math.Max(1, Math.Round(faltaG / ProteinaPorDoseWhey * 2) / 2);
        var ovos = (int)Math.Ceiling(faltaG / ProteinaPorOvo);
        var sb = new StringBuilder(string.Format(Br, "Faltam {0:0} g de proteína. Para fechar: ≈ {1:0} g de frango grelhado, ou {2:0.#} dose(s) de whey", faltaG, frango, doses));
        if (ovos <= 6) sb.Append(string.Format(Br, ", ou {0} ovos", ovos));
        return sb.Append('.').ToString();
    }

    /// <summary>Dias seguidos com algum registro (refeição confirmada, peso ou treino), contando de hoje para trás.</summary>
    public static int Sequencia(IEnumerable<DateOnly> diasComRegistro, DateOnly hoje)
    {
        var dias = diasComRegistro.ToHashSet();
        var n = 0;
        while (dias.Contains(hoje.AddDays(-n))) n++;
        return n;
    }
}
