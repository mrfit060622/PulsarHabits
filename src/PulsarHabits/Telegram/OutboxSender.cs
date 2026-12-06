using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PulsarHabits.Dados;

namespace PulsarHabits.Telegram;

/// <summary>
/// Envia o outbox em ordem de criação (C1.09).
/// - Rede fora, timeout ou 5xx: pausa o envio inteiro com espera crescente e tenta de novo sem limite.
///   A pausa é geral, não por mensagem, para a ordem não se perder quando a rede volta.
/// - 429 do Telegram: pausa pelo retry_after que ele mandou.
/// - 400/403/404: a mensagem vai para erro na hora (reenviar não mudaria nada) e as outras seguem.
/// - No máximo ~1 mensagem por segundo para o mesmo chat.
/// Limite conhecido: se o Telegram recebeu a mensagem mas a resposta se perdeu, ela é reenviada (duplicata rara).
/// </summary>
public sealed class OutboxSender(
    IServiceScopeFactory scopes,
    TelegramApi api,
    ILogger<OutboxSender> log) : BackgroundService
{
    internal TimeSpan Intervalo { get; set; } = Tentativas.IntervaloMesmoChat;
    internal DateTime PausaAte { get; private set; } = DateTime.MinValue;
    private int _falhasSeguidas;
    private readonly Dictionary<long, DateTime> _ultimoEnvio = [];

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var falta = PausaAte - DateTime.UtcNow;
                if (falta > TimeSpan.Zero)
                {
                    await Task.Delay(falta < TimeSpan.FromSeconds(2) ? falta : TimeSpan.FromSeconds(2), ct);
                    continue;
                }
                var enviou = await EnviarLote(ct);
                if (!enviou) await Task.Delay(TimeSpan.FromSeconds(1), ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
            catch (Exception ex)
            {
                log.LogError(ex, "Erro no envio do outbox");
                await Task.Delay(TimeSpan.FromSeconds(10), ct);
            }
        }
    }

    /// <summary>Envia até 10 pendentes. Devolve false se não havia nada.</summary>
    internal async Task<bool> EnviarLote(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var agora = DateTime.UtcNow;

        var pendentes = await db.Saidas
            .Where(s => s.Status == StatusSaida.Pendente && s.ProximaTentativaEm <= agora)
            .OrderBy(s => s.Id)
            .Take(10)
            .ToListAsync(ct);
        if (pendentes.Count == 0) return false;

        foreach (var s in pendentes)
        {
            await EsperarVezDoChat(s.ChatId, ct);
            try
            {
                await Enviar(s, ct);
                s.Status = StatusSaida.Enviada;
                s.EnviadaEm = DateTime.UtcNow;
                _falhasSeguidas = 0;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                s.Tentativas++;
                s.UltimoErro = ex.Message.Length > 1000 ? ex.Message[..1000] : ex.Message;
                var (tipo, pausa) = Tentativas.ClassificarEnvio(ex, ++_falhasSeguidas);
                if (tipo == TipoFalhaEnvio.Permanente)
                {
                    s.Status = StatusSaida.Erro;
                    _falhasSeguidas = 0;
                    log.LogError(ex, "Saída {Id} recusada pelo Telegram; não será reenviada", s.Id);
                }
                else
                {
                    PausaAte = DateTime.UtcNow + pausa;
                    log.LogWarning("Envio pausado por {Pausa} ({Tipo}) na saída {Id}: {Erro}", pausa, tipo, s.Id, ex.Message);
                    await db.SaveChangesAsync(ct);
                    return true; // para o lote: as seguintes esperam a pausa, na ordem
                }
            }
            finally
            {
                _ultimoEnvio[s.ChatId] = DateTime.UtcNow;
            }
            await db.SaveChangesAsync(ct);
        }
        return true;
    }

    private async Task EsperarVezDoChat(long chatId, CancellationToken ct)
    {
        if (!_ultimoEnvio.TryGetValue(chatId, out var ultimo)) return;
        var falta = ultimo + Intervalo - DateTime.UtcNow;
        if (falta > TimeSpan.Zero) await Task.Delay(falta, ct);
    }

    private Task Enviar(MensagemSaida s, CancellationToken ct)
    {
        var botoes = s.BotoesJson is null
            ? null
            : JsonSerializer.Deserialize<List<List<Botao>>>(s.BotoesJson)?.Select(l => (IReadOnlyList<Botao>)l).ToList();
        if (s.ImagemCaminho is { } img && File.Exists(img))
            return api.EnviarFoto(s.ChatId, img, s.Texto, botoes, ct);
        if (s.ImagemCaminho is not null)
            log.LogWarning("Imagem da saída {Id} não existe mais; enviando só o texto", s.Id);
        return api.EnviarMensagem(s.ChatId, s.Texto, botoes, ct);
    }
}
