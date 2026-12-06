using System.Text.Json;
using PulsarHabits.Dados;

namespace PulsarHabits.Telegram;

/// <summary>Coloca mensagens no outbox. Não salva: quem chama salva junto com o resto (mesma transação).</summary>
public static class Saida
{
    public const int LimiteTexto = 4000;
    public const int LimiteLegenda = 1000;

    public static MensagemSaida Enfileirar(
        AppDbContext db,
        long chatId,
        string texto,
        IReadOnlyList<IReadOnlyList<Botao>>? botoes = null,
        string origem = "resposta",
        long? entradaId = null,
        string? imagem = null)
    {
        var agora = DateTime.UtcNow;
        texto = TextoTelegram.Limpar(texto);
        // Limites do Telegram: 4096 caracteres por mensagem, 1024 na legenda de uma foto.
        var limite = imagem is null ? LimiteTexto : LimiteLegenda;
        var m = new MensagemSaida
        {
            ChatId = chatId,
            Texto = texto.Length > limite ? texto[..limite] + "…" : texto,
            BotoesJson = botoes is null ? null : JsonSerializer.Serialize(botoes),
            ImagemCaminho = imagem,
            Origem = origem,
            EntradaId = entradaId,
            CriadaEm = agora,
            ProximaTentativaEm = agora,
            Status = StatusSaida.Pendente,
        };
        db.Saidas.Add(m);
        return m;
    }

    public static IReadOnlyList<IReadOnlyList<Botao>> Linha(params Botao[] botoes) =>
        new List<IReadOnlyList<Botao>> { botoes };
}
