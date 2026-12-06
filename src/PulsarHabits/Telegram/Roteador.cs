namespace PulsarHabits.Telegram;

/// <summary>Decide quem trata cada mensagem: comando, foto, botão ou texto livre.</summary>
public sealed class Roteador(
    IEnumerable<IComando> comandos,
    IEnumerable<IFluxoCallback> callbacks,
    IFluxoFoto fluxoFoto,
    IFluxoTextoLivre textoLivre,
    MidiaStore midia,
    TelegramApi api,
    ILogger<Roteador> log)
{
    public async Task Processar(ContextoMensagem ctx, CancellationToken ct)
    {
        var e = ctx.Entrada;
        switch (e.Tipo)
        {
            case "texto" when e.Texto!.TrimStart().StartsWith('/'):
                await ExecutarComando(ctx, e.Texto.Trim(), ct);
                break;

            case "texto" when Teclado.Comando(e.Texto) is { } atalho:
                // botão do teclado fixo; tocar nele abandona uma correção de refeição pendente
                (await Perfis.Obter(ctx.Db, ct)).EstadoConversa = null;
                await ExecutarComando(ctx, atalho, ct);
                break;

            case "texto":
                // "Treinei supino 3x8 60kg" sem barra é registro, não conversa (a IA não grava nada).
                // Exceção: resposta a um "Corrigir" de refeição, que o texto livre trata. (Na lição de inglês, "treinei ..." continua sendo registro.)
                if (EhRegistroSemBarra(e.Texto) && !EmConversaQueLeTexto((await Perfis.Obter(ctx.Db, ct)).EstadoConversa))
                    await ExecutarComando(ctx, "/" + e.Texto!.Trim(), ct);
                else
                    await textoLivre.Executar(ctx, ct);
                break;

            case "foto":
                if (e.MidiaCaminho is null && e.FileId is not null)
                {
                    var (caminho, hash) = await midia.Baixar(e.FileId, e.Id, ct);
                    e.MidiaCaminho = caminho;
                    e.MidiaHash = hash;
                }
                await fluxoFoto.Executar(ctx, ct);
                break;

            case "callback":
                await ExecutarCallback(ctx, ct);
                break;

            default:
                ctx.Responder("Ainda não sei tratar esse tipo de mensagem. Mande texto ou foto.");
                break;
        }
    }

    /// <summary>Correção de refeição e /perfil em conversa leem a resposta, mesmo que pareça registro ("peso 95").</summary>
    internal static bool EmConversaQueLeTexto(string? estado) =>
        estado?.StartsWith("corrigir_refeicao:") == true || estado?.StartsWith(Corpo.PerfilConversa.Prefixo) == true;

    private static readonly string[] RegistrosSemBarra = ["treinei", "comi", "peso", "cintura"];

    /// <summary>Texto que começa com "treinei", "comi", "peso" ou "cintura" seguido do valor (ex.: "Treinei rosca 4x10 12kg", "peso 94,3").</summary>
    internal static bool EhRegistroSemBarra(string? texto)
    {
        var partes = (texto ?? "").Trim().Split(' ', 2, StringSplitOptions.TrimEntries);
        if (partes.Length != 2 || partes[1].Length == 0) return false;
        var palavra = partes[0].TrimEnd(':', ',').ToLowerInvariant();
        if (!RegistrosSemBarra.Contains(palavra)) return false;
        // "peso está subindo?" é pergunta; "peso 94,3" é registro
        return palavra is "treinei" or "comi" || char.IsDigit(partes[1][0]);
    }

    internal static (string Nome, string Argumentos) SepararComando(string texto)
    {
        var partes = texto.TrimStart('/').Split(' ', 2, StringSplitOptions.TrimEntries);
        var nome = Treino.CatalogoExercicios.Normalizar(partes[0].Split('@')[0]); // /peso@MeuBot → peso; /exercícios → exercicios
        return (nome, partes.Length > 1 ? partes[1] : "");
    }

    private async Task ExecutarComando(ContextoMensagem ctx, string texto, CancellationToken ct)
    {
        var (nome, argumentos) = SepararComando(texto);
        var comando = comandos.FirstOrDefault(c => c.Nome == nome);
        if (comando is null)
        {
            ctx.Responder($"Não conheço /{nome}. Veja /ajuda.");
            return;
        }
        await comando.Executar(ctx, argumentos, ct);
    }

    private async Task ExecutarCallback(ContextoMensagem ctx, CancellationToken ct)
    {
        var e = ctx.Entrada;
        if (e.CallbackId is not null)
        {
            try { await api.ResponderCallback(e.CallbackId, null, ct); }
            catch (Exception ex) { log.LogDebug(ex, "Callback já expirado"); } // expira em poucos minutos; não é erro
        }

        var dados = e.CallbackDados ?? "";
        var prefixo = dados.Split(':', 2)[0];
        var fluxo = callbacks.FirstOrDefault(c => c.Prefixo == prefixo);
        if (fluxo is null)
        {
            log.LogWarning("Callback sem fluxo: {Dados}", dados);
            return;
        }
        await fluxo.Executar(ctx, dados.Length > prefixo.Length ? dados[(prefixo.Length + 1)..] : "", ct);
    }
}
