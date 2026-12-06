using Microsoft.Extensions.Options;
using PulsarHabits.Configuracao;

namespace PulsarHabits.Monitoramento;

/// <summary>
/// C1.13: "estou vivo" para o Healthchecks.io a cada 5 minutos. Se os pings param, o Healthchecks manda e-mail.
/// URL em HEALTHCHECK_WORKER_URL no config.json (vazia = desligado). A URL funciona como senha: nunca é logada.
/// Só pinga se o banco responde: worker de pé com o banco fora também deve alertar.
/// </summary>
public sealed class Healthchecks(
    IHttpClientFactory http,
    IOptions<Opcoes> opcoes,
    IServiceScopeFactory scopes,
    ILogger<Healthchecks> log) : BackgroundService
{
    public static readonly TimeSpan Intervalo = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var url = opcoes.Value.HealthcheckWorkerUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            log.LogInformation("Healthchecks desligado (HEALTHCHECK_WORKER_URL vazio)");
            return;
        }
        log.LogInformation("Healthchecks ligado: ping a cada {Min} min", Intervalo.TotalMinutes);
        var falhasSeguidas = 0;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var bancoOk = await BancoResponde(ct);
                using var cliente = http.CreateClient(nameof(Healthchecks));
                // /fail avisa na hora quando o worker está de pé mas o banco não.
                using var resp = await cliente.GetAsync(bancoOk ? url : url.TrimEnd('/') + "/fail", ct);
                resp.EnsureSuccessStatusCode();
                if (falhasSeguidas > 0) log.LogInformation("Healthchecks voltou a responder");
                falhasSeguidas = 0;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                // Sem internet o ping falha; o próprio Healthchecks alerta pela ausência. Loga só a primeira vez.
                if (falhasSeguidas++ == 0) log.LogWarning("Ping do Healthchecks falhou: {Erro}", ex.GetType().Name);
            }
            await Task.Delay(Intervalo, ct);
        }
    }

    private async Task<bool> BancoResponde(CancellationToken ct)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<Dados.AppDbContext>();
            return await db.Database.CanConnectAsync(ct);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return false;
        }
    }
}
