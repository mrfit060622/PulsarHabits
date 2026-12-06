using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PulsarHabits.Configuracao;
using PulsarHabits.Dados;

namespace PulsarHabits.Telegram;

/// <summary>
/// Long polling. Regra de ouro: grava o update no banco e SÓ DEPOIS avança o offset.
/// Se o processo cair entre as duas coisas, o Telegram reenvia e o índice único em UpdateId evita duplicar.
/// </summary>
public sealed class TelegramPoller(
    IServiceScopeFactory scopes,
    TelegramApi api,
    IOptions<Opcoes> opcoes,
    ILogger<TelegramPoller> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        long offset = await OffsetInicial(ct);
        log.LogInformation("Polling do Telegram iniciado (offset {Offset})", offset);

        while (!ct.IsCancellationRequested)
        {
            try
            {
                var updates = await api.ObterUpdates(offset, 30, ct);
                if (updates.Count == 0) continue;

                await Gravar(updates, ct);
                offset = updates.Max(u => u.UpdateId) + 1; // confirma só depois de gravar
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Falha no polling; nova tentativa em 5s");
                await Task.Delay(TimeSpan.FromSeconds(5), ct);
            }
        }
    }

    private async Task<long> OffsetInicial(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var ultimo = await db.Entradas.MaxAsync(e => (long?)e.UpdateId, ct);
        return ultimo.HasValue ? ultimo.Value + 1 : 0;
    }

    private async Task Gravar(List<TgUpdate> updates, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var ids = updates.Select(u => u.UpdateId).ToList();
        var existentes = await db.Entradas.Where(e => ids.Contains(e.UpdateId)).Select(e => e.UpdateId).ToListAsync(ct);

        foreach (var u in updates.Where(u => !existentes.Contains(u.UpdateId)))
        {
            var entrada = Converter(u);
            if (entrada.ChatId != opcoes.Value.ChatId)
            {
                log.LogWarning("Update {Id} de chat não autorizado {Chat}: ignorado", u.UpdateId, entrada.ChatId);
                entrada.Status = StatusEntrada.Ignorada;
                entrada.Texto = null;
                entrada.Bruto = "";
            }
            db.Entradas.Add(entrada);
        }
        await db.SaveChangesAsync(ct);
    }

    internal static MensagemEntrada Converter(TgUpdate u)
    {
        var agora = DateTime.UtcNow;
        var e = new MensagemEntrada
        {
            UpdateId = u.UpdateId,
            RecebidaEm = agora,
            ProximaTentativaEm = agora,
            Status = StatusEntrada.Pendente,
            Bruto = JsonSerializer.Serialize(u, TelegramApi.Json),
        };

        if (u.CallbackQuery is { } cb)
        {
            e.Tipo = "callback";
            e.ChatId = cb.Message?.Chat.Id ?? 0;
            e.CallbackId = cb.Id;
            e.CallbackDados = cb.Data;
        }
        else if (u.Message is { } m)
        {
            e.ChatId = m.Chat.Id;
            if (m.Photo is { Count: > 0 })
            {
                e.Tipo = "foto";
                e.FileId = m.Photo.OrderByDescending(p => p.Width * p.Height).First().FileId; // maior resolução
                e.Texto = m.Caption;
                e.MidiaGrupo = m.MediaGroupId;
            }
            else if (m.Text is not null)
            {
                e.Tipo = "texto";
                e.Texto = m.Text;
            }
            else
            {
                e.Tipo = "outro";
            }
        }
        else
        {
            e.Tipo = "outro";
        }
        return e;
    }
}
