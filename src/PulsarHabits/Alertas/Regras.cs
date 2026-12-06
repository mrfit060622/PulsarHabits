using System.Globalization;
using PulsarHabits.Corpo;

namespace PulsarHabits.Alertas;

/// <summary>Fotografia dos dados no momento da avaliação. Montada pelo motor; as regras só leem.</summary>
public sealed record DadosAvaliacao(
    DateTime AgoraLocal,
    IReadOnlySet<DayOfWeek> DiasDeTreino,
    bool TreinouHoje,
    bool AlmocoRegistradoHoje,
    int? MetaProteinaG,
    IReadOnlyList<(DateOnly Dia, double ProteinaG, int Refeicoes)> ProteinaUltimosDias,
    IReadOnlyList<(DateOnly Dia, double PesoKg)> Pesos)
{
    public DateOnly Hoje => DateOnly.FromDateTime(AgoraLocal);
}

public sealed record Evento(string Regra, int Prioridade, bool Seguranca, string Texto, IReadOnlyDictionary<string, object?> Dados);

/// <summary>Regra de alerta: pura, sem banco e sem IA. Decide QUANDO e POR QUÊ.</summary>
public interface IRegra
{
    string Nome { get; }
    Evento? Avaliar(DadosAvaliacao d);
}

public static class DiasDeTreino
{
    /// <summary>Distribuição padrão a partir de quantos dias por semana o usuário treina.</summary>
    public static IReadOnlySet<DayOfWeek> Padrao(int? dias) => (dias ?? 0) switch
    {
        >= 6 => new HashSet<DayOfWeek> { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday },
        5 => new HashSet<DayOfWeek> { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday },
        4 => new HashSet<DayOfWeek> { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Thursday, DayOfWeek.Friday },
        3 => new HashSet<DayOfWeek> { DayOfWeek.Monday, DayOfWeek.Wednesday, DayOfWeek.Friday },
        2 => new HashSet<DayOfWeek> { DayOfWeek.Tuesday, DayOfWeek.Friday },
        1 => new HashSet<DayOfWeek> { DayOfWeek.Wednesday },
        _ => new HashSet<DayOfWeek>(),
    };
}

/// <summary>Dia de treino planejado sem registro até as 8h.</summary>
public sealed class RegraTreinoPerdido : IRegra
{
    public string Nome => "treino_perdido";

    public Evento? Avaliar(DadosAvaliacao d)
    {
        if (!d.DiasDeTreino.Contains(d.AgoraLocal.DayOfWeek) || d.AgoraLocal.Hour < 8 || d.TreinouHoje) return null;
        return new Evento(Nome, 2, false,
            "Hoje era dia de treino e não há registro até agora. Treinou? Registre com /treinei. Não treinou? Encaixe 30 min ainda hoje.",
            new Dictionary<string, object?> { ["dia"] = d.Hoje.ToString("yyyy-MM-dd") });
    }
}

/// <summary>Nenhum almoço registrado até as 14h (seg–sáb).</summary>
public sealed class RegraRefeicaoSemRegistro : IRegra
{
    public string Nome => "refeicao_sem_registro";

    public Evento? Avaliar(DadosAvaliacao d)
    {
        if (d.AgoraLocal.DayOfWeek == DayOfWeek.Sunday || d.AgoraLocal.Hour < 14 || d.AlmocoRegistradoHoje) return null;
        return new Evento(Nome, 3, false,
            "Almoço sem registro hoje. Mande a foto (mesmo depois de comer) ou use /comi.",
            new Dictionary<string, object?> { ["dia"] = d.Hoje.ToString("yyyy-MM-dd") });
    }
}

/// <summary>Proteína abaixo de 80% da meta em 3 dias completos seguidos (só dias com refeições registradas).</summary>
public sealed class RegraProteinaBaixa : IRegra
{
    public const double Limite = 0.8;
    public string Nome => "proteina_baixa";

    public Evento? Avaliar(DadosAvaliacao d)
    {
        if (d.MetaProteinaG is not { } meta || meta <= 0) return null;
        var ultimos3 = Enumerable.Range(1, 3).Select(i => d.Hoje.AddDays(-i)).ToList();
        var dias = ultimos3.Select(dia => d.ProteinaUltimosDias.FirstOrDefault(p => p.Dia == dia)).ToList();
        if (dias.Any(p => p.Refeicoes == 0)) return null; // sem registro não é "baixa": é falta de dado
        if (!dias.All(p => p.ProteinaG < meta * Limite)) return null;

        var ci = CultureInfo.GetCultureInfo("pt-BR");
        var valores = string.Join(", ", dias.Select(p => string.Format(ci, "{0:0} g", p.ProteinaG)));
        return new Evento(Nome, 2, false,
            $"Proteína abaixo de 80% da meta ({meta} g) nos últimos 3 dias: {valores}. Sem proteína, o déficit come músculo. Hoje: inclua uma fonte de proteína em cada refeição.",
            new Dictionary<string, object?> { ["meta"] = meta, ["dias"] = dias.Select(p => new { dia = p.Dia.ToString("yyyy-MM-dd"), p.ProteinaG }).ToList() });
    }
}

/// <summary>Perda acima de 1% do peso por semana, duas semanas seguidas (média de 7 dias). Alerta de segurança.</summary>
public sealed class RegraPerdaRapida : IRegra
{
    public const double LimitePercentual = -1.0;
    public string Nome => "perda_rapida";

    public Evento? Avaliar(DadosAvaliacao d)
    {
        var esta = Peso.RitmoSemanalPercentual(d.Pesos, d.Hoje);
        var anterior = Peso.RitmoSemanalPercentual(d.Pesos, d.Hoje.AddDays(-7));
        if (esta is null || anterior is null) return null;
        if (esta >= LimitePercentual || anterior >= LimitePercentual) return null;

        var ci = CultureInfo.GetCultureInfo("pt-BR");
        return new Evento(Nome, 1, true,
            string.Format(ci, "Atenção: você está perdendo peso rápido demais ({0:0.0}% e {1:0.0}% nas duas últimas semanas). Acima de 1% por semana aumenta a perda de músculo. Aumente as calorias de hoje e, se houver tontura ou fraqueza, procure um profissional.", anterior, esta),
            new Dictionary<string, object?> { ["ritmo_semana_atual"] = esta, ["ritmo_semana_anterior"] = anterior });
    }
}
