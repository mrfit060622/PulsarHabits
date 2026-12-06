using Microsoft.EntityFrameworkCore;
using PulsarHabits.Dados;
using PulsarHabits.IA;

namespace PulsarHabits.Telegram;

/// <summary>
/// Processa a entrada pendente, uma por vez e em ordem.
/// Sucesso: registros + respostas + status "processada" gravados numa única SaveChanges.
/// IA fora (limite, login, timeout, rede, token): a mensagem fica pendente e volta depois, sem limite de tentativas; o aviso vai uma vez por queda.
/// Outro erro: até 5 tentativas com espera crescente (15 s, 30 s, 60 s, 120 s), depois status erro e aviso.
/// </summary>
public sealed class InboxProcessor(IServiceScopeFactory scopes, ILogger<InboxProcessor> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var processou = await ProcessarProxima(ct);
                if (!processou) await Task.Delay(TimeSpan.FromSeconds(1), ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
            catch (Exception ex)
            {
                log.LogError(ex, "Erro inesperado no processador de entrada");
                await Task.Delay(TimeSpan.FromSeconds(5), ct);
            }
        }
    }

    private async Task<bool> ProcessarProxima(CancellationToken ct)
    {
        long id;
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var agora = DateTime.UtcNow;
            var proxima = await db.Entradas
                .Where(e => e.Status == StatusEntrada.Pendente && e.ProximaTentativaEm <= agora)
                .OrderBy(e => e.UpdateId)
                .Select(e => (long?)e.Id)
                .FirstOrDefaultAsync(ct);
            if (proxima is null) return false;
            id = proxima.Value;
        }

        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var roteador = scope.ServiceProvider.GetRequiredService<Roteador>();
            var entrada = await db.Entradas.SingleAsync(e => e.Id == id, ct);

            using (log.BeginScope(new Dictionary<string, object> { ["Correlacao"] = entrada.CorrelacaoId }))
            {
                // "digitando…" enquanto processa (a IA leva de 5 a 20 s); só visual, fora da transação
                using var digitando = CancellationTokenSource.CreateLinkedTokenSource(ct);
                _ = MostrarDigitando(scope.ServiceProvider.GetRequiredService<TelegramApi>(), entrada.ChatId, digitando.Token);
                try { await roteador.Processar(new ContextoMensagem(db, entrada), ct); }
                finally { await digitando.CancelAsync(); }
                entrada.Status = StatusEntrada.Processada;
                entrada.ProcessadaEm = DateTime.UtcNow;
                entrada.UltimoErro = null;
                await db.SaveChangesAsync(ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            await RegistrarFalha(id, ex, ct);
        }
        return true;
    }

    private static async Task MostrarDigitando(TelegramApi api, long chatId, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await api.EnviarAcao(chatId, "typing", ct);
                await Task.Delay(TimeSpan.FromSeconds(4.5), ct);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception) { return; } // sem indicador não é problema
        }
    }

    private async Task RegistrarFalha(long id, Exception ex, CancellationToken ct)
    {
        using var scope = scopes.CreateScope(); // contexto novo: descarta o que foi feito pela metade
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var entrada = await db.Entradas.SingleAsync(e => e.Id == id, ct);
        var agora = DateTime.UtcNow;
        entrada.Tentativas++;
        entrada.UltimoErro = ex.Message.Length > 1000 ? ex.Message[..1000] : ex.Message;

        if (ex is IaIndisponivelException ind)
        {
            var proxima = agora + Tentativas.EsperaEntradaIa(entrada.Tentativas);
            entrada.ProximaTentativaEm = proxima;
            // Todas as que esperam a IA voltam juntas, na ordem de chegada (C1.08):
            // sem isso, uma mensagem nova poderia ser respondida antes de uma antiga.
            await AlinharEsperaIa(db, id, proxima, ct);
            if (entrada.Tentativas == 1 && await AvisoIa.Avaliar(db, ind.Tipo, agora, ct) is { } aviso)
                Saida.Enfileirar(db, entrada.ChatId, aviso, origem: "sistema", entradaId: id);
            log.LogWarning("Entrada {Id} adiada até {Proxima:HH:mm:ss}: {Erro}", id, proxima, ex.Message);
        }
        else if (entrada.Tentativas >= Tentativas.MaxEntrada)
        {
            entrada.Status = StatusEntrada.Erro;
            Saida.Enfileirar(db, entrada.ChatId, TextoDesistencia(entrada), origem: "sistema", entradaId: id);
            log.LogError(ex, "Entrada {Id} desistida após {N} tentativas", id, entrada.Tentativas);
        }
        else
        {
            entrada.ProximaTentativaEm = agora + Tentativas.EsperaEntradaErro(entrada.Tentativas);
            log.LogWarning(ex, "Entrada {Id} falhou (tentativa {N})", id, entrada.Tentativas);
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Pendentes que falharam por IA fora passam a ter a mesma próxima tentativa.</summary>
    internal static async Task AlinharEsperaIa(AppDbContext db, long id, DateTime proxima, CancellationToken ct)
    {
        var esperando = await db.Entradas
            .Where(e => e.Status == StatusEntrada.Pendente && e.Id != id
                        && e.UltimoErro != null && e.UltimoErro.StartsWith(IaIndisponivelException.Prefixo))
            .ToListAsync(ct);
        foreach (var e in esperando) e.ProximaTentativaEm = proxima;
    }

    internal static string TextoDesistencia(MensagemEntrada e)
    {
        var oque = e.Tipo switch
        {
            "foto" => "sua foto",
            "callback" => "o botão que você tocou",
            _ => string.IsNullOrWhiteSpace(e.Texto) ? "sua mensagem"
                 : $"\"{(e.Texto.Length > 40 ? e.Texto[..40] + "…" : e.Texto)}\"",
        };
        return $"Não consegui processar {oque} depois de {e.Tentativas} tentativas, então desisti dela. " +
               $"Pode mandar de novo. Erro: {e.UltimoErro}";
    }
}
