using System.Net;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PulsarHabits.Configuracao;
using PulsarHabits.Dados;
using PulsarHabits.Monitoramento;
using Xunit;

namespace PulsarHabits.Tests;

/// <summary>C1.13: ping do worker para o Healthchecks.io.</summary>
public sealed class HealthchecksTests
{
    private sealed class Captura : HttpMessageHandler
    {
        public List<string> Urls { get; } = [];
        public TaskCompletionSource Chamou { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Urls.Add(request.RequestUri!.ToString());
            Chamou.TrySetResult();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }

    private sealed class Fabrica(HttpMessageHandler h) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(h, disposeHandler: false);
    }

    private static async Task<List<string>> Rodar(string url, bool bancoOk)
    {
        using var conexao = new SqliteConnection(bancoOk ? "DataSource=:memory:" : "DataSource=Z:/nao/existe/x.db;Mode=ReadOnly");
        using var sp = new ServiceCollection().AddDbContext<AppDbContext>(o => o.UseSqlite(conexao)).BuildServiceProvider();
        var captura = new Captura();
        var hc = new Healthchecks(new Fabrica(captura), Options.Create(new Opcoes { HealthcheckWorkerUrl = url }),
            sp.GetRequiredService<IServiceScopeFactory>(), NullLogger<Healthchecks>.Instance);
        using var cts = new CancellationTokenSource();
        await hc.StartAsync(cts.Token);
        if (url != "") await captura.Chamou.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await cts.CancelAsync();
        await hc.StopAsync(CancellationToken.None);
        return captura.Urls;
    }

    [Fact]
    public async Task Banco_de_pe_pinga_a_url()
    {
        Assert.Equal(["https://hc-ping.com/abc"], await Rodar("https://hc-ping.com/abc", bancoOk: true));
    }

    [Fact]
    public async Task Banco_fora_avisa_com_fail()
    {
        Assert.Equal(["https://hc-ping.com/abc/fail"], await Rodar("https://hc-ping.com/abc", bancoOk: false));
    }

    [Fact]
    public async Task Sem_url_nao_pinga()
    {
        Assert.Empty(await Rodar("", bancoOk: true));
    }
}
