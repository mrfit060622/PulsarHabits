using System.Text.RegularExpressions;

namespace PulsarHabits.IA;

/// <summary>Resposta do agente roteador (ADR 0004).</summary>
public sealed record Roteamento(string Dominio, string Intencao, double Confianca);

/// <summary>O que fazer com um texto livre depois do roteador.</summary>
public abstract record DestinoTexto
{
    /// <summary>Refeição descrita: vai para o fluxo do /comi (rascunho com confirmação).</summary>
    public sealed record Refeicao : DestinoTexto;

    /// <summary>Registro que a IA não grava: responde com o comando pronto.</summary>
    public sealed record Sugestao(string Texto) : DestinoTexto;

    /// <summary>Conversa com o agente geral; <paramref name="Dominio"/> nulo quando não houve roteamento confiável.</summary>
    public sealed record Conversa(string? Dominio, string? Intencao) : DestinoTexto;
}

/// <summary>
/// Roteador de texto livre (C1.15, ADR 0004): o agente "roteador" (Haiku) devolve {dominio, intencao, confianca};
/// as regras abaixo, puras, decidem o destino.
/// </summary>
public sealed class RoteadorIa(IAiEngine ia, ILogger<RoteadorIa> log)
{
    public const double ConfiancaMinima = 0.6;
    public const int PalavrasMinimas = 4;
    public static readonly string[] Dominios = ["nutricao", "treino", "corpo", "ingles", "sistema", "geral"];

    /// <summary>Até 3 palavras ("ok", "valeu", "bom dia") não vale uma chamada a mais: vai direto para o geral.</summary>
    public static bool PrecisaRotear(string texto) =>
        texto.Split((char[])[' ', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries).Length >= PalavrasMinimas;

    /// <summary>Nulo quando o roteador falhou (resposta fora do formato etc.). IA indisponível sobe: a mensagem fica pendente.</summary>
    public async Task<Roteamento?> Classificar(string texto, string? correlacaoId, CancellationToken ct)
    {
        try
        {
            var r = await ia.Executar(new PedidoIa("roteador", "Classifique a mensagem abaixo.\n\nMENSAGEM:\n" + texto,
                TimeoutSegundos: 60, CorrelacaoId: correlacaoId, EsquemaJson: Esquemas.Roteamento), ct);
            var rot = JsonResposta.Ler<Roteamento>(r);
            log.LogInformation("Roteador: {Dominio}/{Intencao} ({Confianca:0.00})", rot.Dominio, rot.Intencao, rot.Confianca);
            return rot;
        }
        catch (IaFalhaException ex)
        {
            log.LogWarning("Roteador falhou ({Erro}); vai para o geral", ex.Message);
            return null;
        }
    }

    public static DestinoTexto Decidir(Roteamento? r, string texto)
    {
        if (r is null || r.Confianca < ConfiancaMinima || !Dominios.Contains(r.Dominio))
            return new DestinoTexto.Conversa(null, null);
        if (r.Intencao == "registro")
        {
            switch (r.Dominio)
            {
                case "nutricao": return new DestinoTexto.Refeicao();
                case "treino":
                    return new DestinoTexto.Sugestao(
                        "Isso parece um treino, mas não foi registrado. Para gravar, mande começando com \"treinei\", " +
                        "ex.: treinei Agachamento livre 4x10 80kg, boxe 6 rounds (nomes em /exercicios).");
                case "corpo":
                    return new DestinoTexto.Sugestao(SugestaoCorpo(texto));
            }
        }
        return new DestinoTexto.Conversa(r.Dominio, r.Intencao);
    }

    private static readonly Regex Numero = new(@"\d{2,3}(?:[.,]\d{1,2})?", RegexOptions.Compiled);

    /// <summary>"me pesei e deu 93,8" → /peso 93,8; "cintura 99 cm" → /cintura 99.</summary>
    internal static string SugestaoCorpo(string texto)
    {
        var cintura = texto.Contains("cintura", StringComparison.OrdinalIgnoreCase);
        var cmd = cintura ? "/cintura" : "/peso";
        var m = Numero.Match(texto);
        var valor = m.Success ? m.Value.Replace('.', ',') : (cintura ? "99" : "93,8");
        return $"Isso não foi registrado. Para gravar, mande: {cmd} {valor}" +
               (m.Success ? "" : " (com o seu valor)") + (cintura ? "" : " — ou toque em ⚖️ Peso.");
    }

    /// <summary>Agente cujo /tom vale para a conversa: o do domínio, quando há um agente com esse nome.</summary>
    public static string? AgenteDoTom(string? dominio) =>
        dominio is "nutricao" or "treino" or "ingles" ? dominio : dominio == "corpo" ? "treino" : null;
}
