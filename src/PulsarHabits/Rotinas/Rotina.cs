using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using PulsarHabits.Dados;

namespace PulsarHabits.Rotinas;

/// <summary>
/// core.rotina (C1.10): horário e janela de cada rotina diária. Editável no banco sem recompilar;
/// o agendador relê a cada minuto. Os valores iniciais vêm de <see cref="PoliticaRotinas.Padrao"/>.
/// </summary>
public sealed class Rotina
{
    public string Nome { get; set; } = "";
    public string Descricao { get; set; } = "";
    public TimeOnly Horario { get; set; }
    /// <summary>Até quando roda como no horário.</summary>
    public TimeOnly LimiteNormal { get; set; }
    /// <summary>Até quando roda como atrasada (texto de "já passou da hora"); depois, pula.</summary>
    public TimeOnly? LimiteAtrasada { get; set; }
    public bool Domingo { get; set; }
    public bool Ativa { get; set; } = true;

    public DefinicaoRotina Definicao() => new(Nome, Horario, LimiteNormal, LimiteAtrasada, Domingo);

    public static Rotina De(DefinicaoRotina d, string descricao) => new()
    {
        Nome = d.Nome, Descricao = descricao, Horario = d.Horario, LimiteNormal = d.LimiteNormal,
        LimiteAtrasada = d.LimiteAtrasada, Domingo = d.Domingo,
    };

    /// <summary>Linhas iniciais da tabela (migration RotinasNoBanco).</summary>
    public static IReadOnlyList<Rotina> Iniciais =>
    [
        De(PoliticaRotinas.Padrao[0], "Bom-dia: treino do dia e peso em um toque. Depois das 7h vira \"treinou hoje?\"; depois do meio-dia, pula."),
        De(PoliticaRotinas.Padrao[1], "Lembrete da foto do almoço. Depois das 14h a regra de refeição cobre."),
        De(PoliticaRotinas.Padrao[2], "Resumo do dia. Roda até 23h59, inclusive domingo e em pausa."),
        De(PoliticaRotinas.Padrao[3], "Backup do banco e da mídia. PC desligado de madrugada: roda quando ligar."),
        De(PoliticaRotinas.Ingles(null), "Lembrete de inglês. O horário do /ingles horario (perfil) tem prioridade sobre esta linha."),
    ];
}

/// <summary>
/// Retomada (C1.10): quando o worker ficou fora por dias inteiros, manda UMA mensagem com o que foi perdido,
/// em vez de várias atrasadas ou nenhuma. Os dias perdidos ganham linha "retomada" em rotina_execucao,
/// então a mensagem não se repete.
/// </summary>
public static class Retomada
{
    /// <summary>Até quantos dias para trás procurar (mais que isso vira "vários dias").</summary>
    public const int DiasMaximos = 14;

    /// <summary>
    /// Puro: pares (rotina, dia) que deveriam ter rodado entre a última execução registrada e ontem.
    /// Rotina sem nenhuma execução (recém-criada) não gera perdidas.
    /// </summary>
    public static List<(string Rotina, DateOnly Dia)> Perdidas(
        IEnumerable<DefinicaoRotina> rotinas, IReadOnlyDictionary<string, DateOnly> ultimaExecucao, DateOnly hoje)
    {
        var perdidas = new List<(string, DateOnly)>();
        foreach (var r in rotinas)
        {
            if (!ultimaExecucao.TryGetValue(r.Nome, out var ultima)) continue;
            var inicio = ultima.AddDays(1);
            if (inicio < hoje.AddDays(-DiasMaximos)) inicio = hoje.AddDays(-DiasMaximos);
            for (var d = inicio; d < hoje; d = d.AddDays(1))
                if (d.DayOfWeek != DayOfWeek.Sunday || r.Domingo)
                    perdidas.Add((r.Nome, d));
        }
        return perdidas;
    }

    private static readonly Dictionary<string, string> Nomes = new()
    {
        ["lembrete_treino"] = "bom-dia",
        ["foto_almoco"] = "lembrete do almoço",
        ["resumo_noite"] = "resumo das 21h",
        ["ingles"] = "lembrete de inglês",
    };

    /// <summary>Puro: o texto da mensagem de retomada; null se não houve dia perdido.</summary>
    public static string? Texto(IReadOnlyList<(string Rotina, DateOnly Dia)> perdidas, DateTime? ultimaAtividadeLocal)
    {
        var dias = perdidas.Select(p => p.Dia).Distinct().OrderBy(d => d).ToList();
        if (dias.Count == 0) return null;

        var ci = CultureInfo.GetCultureInfo("pt-BR");
        var sb = new StringBuilder("Voltei. ");
        sb.Append(dias.Count == 1
            ? $"Fiquei fora em {dias[0].ToString("dd/MM", ci)}"
            : $"Fiquei fora {dias.Count} dias ({dias[0].ToString("dd/MM", ci)} a {dias[^1].ToString("dd/MM", ci)})");
        if (ultimaAtividadeLocal is { } u) sb.Append($"; desligado desde {u.ToString("dd/MM HH:mm", ci)}");
        sb.Append(".\n");

        var itens = perdidas.Where(p => Nomes.ContainsKey(p.Rotina))
            .GroupBy(p => p.Rotina)
            .Select(g => g.Count() == 1 ? Nomes[g.Key] : $"{g.Count()}× {Nomes[g.Key]}")
            .ToList();
        if (itens.Count > 0) sb.Append("Não enviei: ").Append(string.Join(", ", itens)).Append(".\n");
        if (perdidas.Any(p => p.Rotina == "backup")) sb.Append("O backup roda agora.\n");
        sb.Append("Para não perder o histórico: /peso de hoje e, se lembrar, o que comeu e treinou nesses dias (/comi, /treinei).");
        return sb.ToString();
    }

    /// <summary>Calcula as perdidas, registra os dias como "retomada" e devolve o texto (ou null). Não salva.</summary>
    public static async Task<string?> Avaliar(AppDbContext db, IReadOnlyList<DefinicaoRotina> rotinas, DateOnly hoje,
        DateTime? ultimaAtividadeLocal, CancellationToken ct)
    {
        var ultimas = await db.Set<RotinaExecucao>()
            .GroupBy(e => e.Nome)
            .Select(g => new { Nome = g.Key, Dia = g.Max(e => e.DiaLocal) })
            .ToDictionaryAsync(x => x.Nome, x => x.Dia, ct);
        var perdidas = Perdidas(rotinas, ultimas, hoje);
        foreach (var (rotina, dia) in perdidas)
            db.Set<RotinaExecucao>().Add(new RotinaExecucao { Nome = rotina, DiaLocal = dia, ExecutadaEm = DateTime.UtcNow, Modo = "retomada" });
        return Texto(perdidas, ultimaAtividadeLocal);
    }
}

/// <summary>
/// Aviso ao iniciar (C1.11): "Voltei. Fiquei fora das X às Y" + pendências.
/// O agendador grava um sinal de vida a cada minuto; ao subir, X é o último sinal.
/// Queda curta sem nada pendente (ex.: publicação) não gera mensagem.
/// </summary>
public static class AvisoInicio
{
    public const string ChaveSinal = "worker_ultimo_sinal";
    public static readonly TimeSpan ForaMinimo = TimeSpan.FromMinutes(5);

    /// <summary>Puro. Null = não avisar.</summary>
    public static string? Texto(DateTime? foraDesdeLocal, DateTime agoraLocal, int entradasPendentes, string? retomada)
    {
        var pendencias = entradasPendentes switch
        {
            0 => null,
            1 => "Tenho 1 mensagem sua para responder; faço agora.",
            _ => $"Tenho {entradasPendentes} mensagens suas para responder; faço agora, na ordem.",
        };
        if (retomada is not null)
            return pendencias is null ? retomada : retomada + "\n" + pendencias;
        if (foraDesdeLocal is not { } desde)
            return "PulsarHabits iniciado. Comece pelo /perfil.";

        var fora = agoraLocal - desde;
        if (fora < ForaMinimo && pendencias is null) return null;

        var ci = CultureInfo.GetCultureInfo("pt-BR");
        var periodo = desde.Date == agoraLocal.Date
            ? $"das {desde.ToString("HH:mm", ci)} às {agoraLocal.ToString("HH:mm", ci)}"
            : $"de {desde.ToString("dd/MM HH:mm", ci)} até {agoraLocal.ToString("dd/MM HH:mm", ci)}";
        var duracao = fora.TotalHours >= 1 ? $"{(int)fora.TotalHours}h{fora.Minutes:00}" : $"{Math.Max(1, (int)fora.TotalMinutes)} min";
        return $"Voltei. Fiquei fora {periodo} ({duracao})." + (pendencias is null ? "" : "\n" + pendencias);
    }

    /// <summary>Grava o sinal de vida (UTC). Não salva.</summary>
    public static async Task MarcarSinal(AppDbContext db, DateTime agoraUtc, CancellationToken ct)
    {
        var item = await db.Configuracoes.FirstOrDefaultAsync(c => c.Chave == ChaveSinal, ct);
        if (item is null)
        {
            item = new ConfiguracaoItem { Chave = ChaveSinal, Descricao = "Último minuto em que o worker estava de pé (UTC)." };
            db.Configuracoes.Add(item);
        }
        item.Valor = agoraUtc.ToString("O", CultureInfo.InvariantCulture);
    }

    public static async Task<DateTime?> UltimoSinal(AppDbContext db, CancellationToken ct)
    {
        var v = await db.Configuracoes.Where(c => c.Chave == ChaveSinal).Select(c => c.Valor).FirstOrDefaultAsync(ct);
        return v is not null && DateTime.TryParse(v, CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d) ? d : null;
    }
}
