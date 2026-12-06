using PulsarHabits.Dados;

namespace PulsarHabits.Telegram;

/// <summary>Tudo que um comando ou fluxo precisa para tratar uma mensagem.</summary>
public sealed class ContextoMensagem(AppDbContext db, MensagemEntrada entrada)
{
    public AppDbContext Db { get; } = db;
    public MensagemEntrada Entrada { get; } = entrada;
    public long ChatId => Entrada.ChatId;

    /// <summary>Enfileira a resposta no outbox (gravada junto com o resto do processamento).</summary>
    public void Responder(string texto, IReadOnlyList<IReadOnlyList<Botao>>? botoes = null) =>
        Saida.Enfileirar(Db, ChatId, texto, botoes, "resposta", Entrada.Id);
}

/// <summary>Comando de barra, ex.: /peso 92,4</summary>
public interface IComando
{
    string Nome { get; }          // sem a barra
    string Ajuda { get; }         // uma linha para o /ajuda
    Task Executar(ContextoMensagem ctx, string argumentos, CancellationToken ct);
}

/// <summary>Resposta a botão inline. O callback_data é "prefixo:resto".</summary>
public interface IFluxoCallback
{
    string Prefixo { get; }
    Task Executar(ContextoMensagem ctx, string dados, CancellationToken ct);
}

/// <summary>Foto recebida (já baixada em Entrada.MidiaCaminho).</summary>
public interface IFluxoFoto
{
    Task Executar(ContextoMensagem ctx, CancellationToken ct);
}

/// <summary>Texto livre que não é comando.</summary>
public interface IFluxoTextoLivre
{
    Task Executar(ContextoMensagem ctx, CancellationToken ct);
}
