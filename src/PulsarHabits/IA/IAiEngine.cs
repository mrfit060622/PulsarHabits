using System.Text.Json;

namespace PulsarHabits.IA;

/// <param name="EsquemaJson">JSON Schema da resposta (ver <see cref="Esquemas"/>). O bridge confere e pede correção uma vez.</param>
/// <param name="SessaoId">Retoma uma sessão anterior do Claude.</param>
/// <param name="AgenteTom">De qual agente vem o /tom; nulo = o próprio <paramref name="Agente"/>.</param>
public sealed record PedidoIa(
    string Agente,
    string Prompt,
    object? Contexto = null,
    IReadOnlyList<string>? Arquivos = null,
    int? MaxTurnos = null,
    int TimeoutSegundos = 180,
    string? CorrelacaoId = null,
    object? EsquemaJson = null,
    string? SessaoId = null,
    string? AgenteTom = null);

/// <param name="Json">Objeto já conferido contra o esquema pelo bridge; nulo quando o pedido não tinha esquema.</param>
public sealed record RespostaIa(string Texto, string? SessaoId, int DuracaoMs, JsonElement? Json = null);

/// <summary>Motor de IA. Hoje: bridge com o Claude Code. Amanhã: API direta (mesma interface).</summary>
public interface IAiEngine
{
    Task<RespostaIa> Executar(PedidoIa pedido, CancellationToken ct);
}

/// <summary>
/// Falha passageira (limite da assinatura, login, timeout, rede, token, bridge fora):
/// a mensagem fica pendente e é reprocessada, sem contar como erro definitivo.
/// </summary>
public sealed class IaIndisponivelException(string tipo, string mensagem) : Exception($"{Prefixo}({tipo}): {mensagem}")
{
    /// <summary>Início da mensagem; a entrada guarda em UltimoErro e o processador usa para achar quem espera a IA.</summary>
    public const string Prefixo = "IA indisponível ";

    public string Tipo { get; } = tipo;
}

/// <summary>Falha do pedido em si (agente inexistente, resposta fora do formato, erro interno): conta tentativa.</summary>
public sealed class IaFalhaException(string tipo, string mensagem) : Exception($"Falha da IA ({tipo}): {mensagem}")
{
    public string Tipo { get; } = tipo;
}
