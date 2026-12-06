namespace PulsarHabits.Telegram;

// DTOs mínimos da Bot API (https://core.telegram.org/bots/api), serializados em snake_case.

public sealed class RespostaTg<T>
{
    public bool Ok { get; set; }
    public T? Result { get; set; }
    public string? Description { get; set; }
    public int? ErrorCode { get; set; }
    public TgParametrosErro? Parameters { get; set; }
}

/// <summary>Em 429 ("Too Many Requests") o Telegram diz quantos segundos esperar.</summary>
public sealed class TgParametrosErro
{
    public int? RetryAfter { get; set; }
}

public sealed class TgUpdate
{
    public long UpdateId { get; set; }
    public TgMessage? Message { get; set; }
    public TgCallbackQuery? CallbackQuery { get; set; }
}

public sealed class TgMessage
{
    public long MessageId { get; set; }
    public TgChat Chat { get; set; } = new();
    public long Date { get; set; }
    public string? Text { get; set; }
    public string? Caption { get; set; }
    public string? MediaGroupId { get; set; }
    public List<TgPhotoSize>? Photo { get; set; }
}

public sealed class TgChat
{
    public long Id { get; set; }
}

public sealed class TgPhotoSize
{
    public string FileId { get; set; } = "";
    public int Width { get; set; }
    public int Height { get; set; }
    public long? FileSize { get; set; }
}

public sealed class TgCallbackQuery
{
    public string Id { get; set; } = "";
    public TgMessage? Message { get; set; }
    public string? Data { get; set; }
}

public sealed class TgFile
{
    public string FileId { get; set; } = "";
    public string? FilePath { get; set; }
}

/// <summary>Botão inline: texto visível + dado devolvido no callback (até 64 bytes).</summary>
public sealed record Botao(string Text, string CallbackData);

public sealed class TelegramException(string metodo, string descricao, int? codigo, int? retryAfter = null)
    : Exception($"Telegram {metodo}: {descricao} ({codigo})")
{
    public int? Codigo { get; } = codigo;
    public int? RetryAfter { get; } = retryAfter;
}
