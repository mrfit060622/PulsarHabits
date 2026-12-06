namespace PulsarHabits.Telegram;

public enum TipoFalhaEnvio
{
    /// <summary>Rede, timeout, 5xx do Telegram: tenta de novo sem limite, pausando o envio inteiro (mantém a ordem).</summary>
    Transitoria,
    /// <summary>429 do Telegram: pausa o envio pelo tempo que ele mandou esperar.</summary>
    LimiteTelegram,
    /// <summary>400/403/404: reenviar não muda nada (texto recusado, bot bloqueado, chat inexistente).</summary>
    Permanente,
}

/// <summary>Esperas e classificação de falhas da entrada (C1.08) e da saída (C1.09). Funções puras, testadas.</summary>
public static class Tentativas
{
    /// <summary>Falhas que não são "IA fora" antes de desistir da mensagem e avisar.</summary>
    public const int MaxEntrada = 5;

    /// <summary>Intervalo mínimo entre duas mensagens para o mesmo chat (o Telegram pede no máximo ~1 por segundo).</summary>
    public static readonly TimeSpan IntervaloMesmoChat = TimeSpan.FromMilliseconds(1050);

    private static TimeSpan Dobrando(double baseSeg, int n, double tetoSeg) =>
        TimeSpan.FromSeconds(Math.Min(tetoSeg, baseSeg * Math.Pow(2, Math.Max(0, Math.Min(n, 20) - 1))));

    /// <summary>IA indisponível: 20 s, 40 s, 80 s, 160 s, depois 5 min. Sem limite de tentativas.</summary>
    public static TimeSpan EsperaEntradaIa(int tentativas) => Dobrando(20, tentativas, 300);

    /// <summary>Erro da própria mensagem: 15 s, 30 s, 60 s, 120 s; na 5ª falha desiste.</summary>
    public static TimeSpan EsperaEntradaErro(int tentativas) => Dobrando(15, tentativas, 300);

    /// <summary>Envio: 5 s, 10 s, 20 s… até 5 min, contando as falhas seguidas.</summary>
    public static TimeSpan EsperaEnvio(int falhasSeguidas) => Dobrando(5, falhasSeguidas, 300);

    public static (TipoFalhaEnvio Tipo, TimeSpan Pausa) ClassificarEnvio(Exception ex, int falhasSeguidas) => ex switch
    {
        TelegramException { Codigo: 429 } t => (TipoFalhaEnvio.LimiteTelegram, TimeSpan.FromSeconds((t.RetryAfter ?? 5) + 1)),
        TelegramException { Codigo: 400 or 403 or 404 } => (TipoFalhaEnvio.Permanente, TimeSpan.Zero),
        _ => (TipoFalhaEnvio.Transitoria, EsperaEnvio(falhasSeguidas)),
    };
}
