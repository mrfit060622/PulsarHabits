namespace PulsarHabits.Ingles;

/// <summary>Repetição espaçada pelo sistema Leitner: 5 caixas, intervalos de 1, 2, 4, 8 e 16 dias.</summary>
public static class Leitner
{
    public static readonly int[] IntervaloDias = [1, 2, 4, 8, 16];
    public const int MaximoPorDia = 20;

    /// <summary>Acertou: sobe uma caixa (até a 5). Errou: volta para a 1. Devolve a caixa nova e a data da próxima revisão.</summary>
    public static (int Caixa, DateOnly Proxima) Responder(int caixaAtual, bool acertou, DateOnly hoje)
    {
        var caixa = acertou ? Math.Min(5, Math.Max(1, caixaAtual) + 1) : 1;
        return (caixa, hoje.AddDays(IntervaloDias[caixa - 1]));
    }

    /// <summary>Cartão novo: primeira revisão amanhã (hoje ele acabou de ser estudado na lição).</summary>
    public static DateOnly PrimeiraRevisao(DateOnly hoje) => hoje.AddDays(IntervaloDias[0]);
}

/// <summary>Nível ajustado pela média das notas de escrita (a IA dá a nota; a regra decide o nível).</summary>
public static class NivelIngles
{
    public static readonly string[] Niveis = ["A2", "B1", "B2", "C1"];
    public const int NotasConsideradas = 5;
    public const double SobeCom = 8.5;
    public const double DesceCom = 5.0;

    public static string Normalizar(string? nivel) =>
        Niveis.FirstOrDefault(n => string.Equals(n, nivel?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? "B1";

    /// <summary>
    /// Com 5 notas desde a última mudança de nível: média ≥ 8,5 sobe; ≤ 5 desce.
    /// <paramref name="notasNoNivelAtual"/> = notas das lições feitas no nível atual, da mais recente para a mais antiga.
    /// </summary>
    public static string Ajustar(string nivelAtual, IReadOnlyList<int> notasNoNivelAtual)
    {
        var atual = Normalizar(nivelAtual);
        if (notasNoNivelAtual.Count < NotasConsideradas) return atual;
        var media = notasNoNivelAtual.Take(NotasConsideradas).Average();
        var i = Array.IndexOf(Niveis, atual);
        if (media >= SobeCom && i < Niveis.Length - 1) return Niveis[i + 1];
        if (media <= DesceCom && i > 0) return Niveis[i - 1];
        return atual;
    }
}

/// <summary>Contagens da trilha: sequência de dias, lições na semana e minutos.</summary>
public static class ProgressoIngles
{
    public const int MinutosMaximosMedidos = 90;
    public const int MetaSemanal = 6; // critério da Fase 2: pelo menos 6 lições por semana

    /// <summary>Minutos entre o envio da lição e a correção. Nulo se passou de 90 min (respondeu em outro momento).</summary>
    public static int? Minutos(DateTime enviadaUtc, DateTime concluidaUtc)
    {
        var m = (int)Math.Round((concluidaUtc - enviadaUtc).TotalMinutes);
        return m is >= 1 and <= MinutosMaximosMedidos ? m : null;
    }

    /// <summary>Dias seguidos com lição concluída. Se hoje ainda não foi feita, conta a partir de ontem (o dia não acabou).</summary>
    public static int Sequencia(IEnumerable<DateOnly> diasConcluidos, DateOnly hoje)
    {
        var dias = diasConcluidos.ToHashSet();
        var inicio = dias.Contains(hoje) ? hoje : hoje.AddDays(-1);
        var n = 0;
        while (dias.Contains(inicio.AddDays(-n))) n++;
        return n;
    }

    /// <summary>Lições concluídas nos 7 dias que terminam hoje.</summary>
    public static int NaSemana(IEnumerable<DateOnly> diasConcluidos, DateOnly hoje) =>
        diasConcluidos.Distinct().Count(d => d > hoje.AddDays(-7) && d <= hoje);

    /// <summary>"Inglês: feito (32 min) · sequência 5 · semana 4/6" ou "Inglês: lição de hoje pendente".</summary>
    public static string LinhaResumo(bool feitoHoje, int? minutos, int sequencia, int naSemana)
    {
        var inicio = feitoHoje
            ? "Inglês: feito" + (minutos is { } m ? $" ({m} min)" : "")
            : "Inglês: lição de hoje pendente (/ingles)";
        return $"{inicio} · sequência {sequencia} · semana {naSemana}/{MetaSemanal}.";
    }
}
