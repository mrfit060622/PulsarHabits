using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using PulsarHabits.Configuracao;

namespace PulsarHabits.Telegram;

/// <summary>Cliente HTTP direto da Bot API: sem dependência de biblioteca de terceiros.</summary>
public sealed class TelegramApi(HttpClient http, IOptions<Opcoes> opcoes)
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private string Base => $"https://api.telegram.org/bot{opcoes.Value.TelegramToken}/";

    private async Task<T> Chamar<T>(string metodo, object corpo, CancellationToken ct)
    {
        using var resp = await http.PostAsJsonAsync(Base + metodo, corpo, Json, ct);
        return await Ler<T>(metodo, resp, ct);
    }

    private static async Task<T> Ler<T>(string metodo, HttpResponseMessage resp, CancellationToken ct)
    {
        RespostaTg<T>? r;
        try { r = await resp.Content.ReadFromJsonAsync<RespostaTg<T>>(Json, ct); }
        catch (JsonException) { r = null; } // ex.: página de erro do proxy em 502
        if (r is null || !r.Ok)
            throw new TelegramException(metodo, r?.Description ?? resp.StatusCode.ToString(),
                r?.ErrorCode ?? (int)resp.StatusCode, r?.Parameters?.RetryAfter);
        return r.Result!;
    }

    public Task<List<TgUpdate>> ObterUpdates(long offset, int timeoutSegundos, CancellationToken ct) =>
        Chamar<List<TgUpdate>>("getUpdates", new
        {
            offset,
            timeout = timeoutSegundos,
            allowed_updates = new[] { "message", "callback_query" },
        }, ct);

    /// <summary>Sem botões inline, a mensagem leva o teclado fixo (ele continua visível depois).</summary>
    private static object Markup(IReadOnlyList<IReadOnlyList<Botao>>? botoes) => botoes is null
        ? new { keyboard = Teclado.Linhas.Select(l => l.Select(t => new { text = t })), resize_keyboard = true, is_persistent = true }
        : new { inline_keyboard = botoes.Select(l => l.Select(b => new { text = b.Text, callback_data = b.CallbackData })) };

    public Task<TgMessage> EnviarMensagem(long chatId, string texto, IReadOnlyList<IReadOnlyList<Botao>>? botoes, CancellationToken ct) =>
        Chamar<TgMessage>("sendMessage", new { chat_id = chatId, text = texto, reply_markup = Markup(botoes) }, ct);

    /// <summary>Foto do disco com legenda e botões (multipart/form-data).</summary>
    public async Task<TgMessage> EnviarFoto(long chatId, string caminho, string? legenda, IReadOnlyList<IReadOnlyList<Botao>>? botoes, CancellationToken ct)
    {
        await using var arquivo = File.OpenRead(caminho);
        using var form = new MultipartFormDataContent
        {
            { new StringContent(chatId.ToString(System.Globalization.CultureInfo.InvariantCulture)), "chat_id" },
            { new StringContent(JsonSerializer.Serialize(Markup(botoes), Json)), "reply_markup" },
            { new StreamContent(arquivo), "photo", Path.GetFileName(caminho) },
        };
        if (!string.IsNullOrEmpty(legenda)) form.Add(new StringContent(legenda), "caption");
        using var resp = await http.PostAsync(Base + "sendPhoto", form, ct);
        return await Ler<TgMessage>("sendPhoto", resp, ct);
    }

    /// <summary>Mostra "digitando…" por até 5 s. Só visual: falha é ignorada por quem chama.</summary>
    public Task<bool> EnviarAcao(long chatId, string acao, CancellationToken ct) =>
        Chamar<bool>("sendChatAction", new { chat_id = chatId, action = acao }, ct);

    public Task<bool> ResponderCallback(string callbackId, string? texto, CancellationToken ct) =>
        Chamar<bool>("answerCallbackQuery", new { callback_query_id = callbackId, text = texto }, ct);

    public Task<TgFile> ObterArquivo(string fileId, CancellationToken ct) =>
        Chamar<TgFile>("getFile", new { file_id = fileId }, ct);

    public async Task BaixarArquivo(string filePath, Stream destino, CancellationToken ct)
    {
        var url = $"https://api.telegram.org/file/bot{opcoes.Value.TelegramToken}/{filePath}";
        using var resp = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();
        await resp.Content.CopyToAsync(destino, ct);
    }
}
