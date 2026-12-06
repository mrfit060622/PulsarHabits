using System.Net;
using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PulsarHabits.Configuracao;
using PulsarHabits.Dados;
using PulsarHabits.IA;
using PulsarHabits.Telegram;
using Xunit;

namespace PulsarHabits.Tests;

/// <summary>C1.08 e C1.09: esperas, classificação de falhas, ordem e outbox contra um Telegram falso.</summary>
public sealed class TentativasTests
{
    [Fact]
    public void Esperas_crescem_e_tem_teto()
    {
        Assert.Equal([15, 30, 60, 120], Enumerable.Range(1, 4).Select(t => Tentativas.EsperaEntradaErro(t).TotalSeconds));
        Assert.Equal([20, 40, 80, 160, 300, 300], Enumerable.Range(1, 6).Select(t => Tentativas.EsperaEntradaIa(t).TotalSeconds));
        Assert.Equal([5, 10, 20], Enumerable.Range(1, 3).Select(t => Tentativas.EsperaEnvio(t).TotalSeconds));
        Assert.Equal(300, Tentativas.EsperaEnvio(1000).TotalSeconds);
    }

    [Fact]
    public void Classifica_falhas_de_envio()
    {
        Assert.Equal((TipoFalhaEnvio.LimiteTelegram, TimeSpan.FromSeconds(8)),
            Tentativas.ClassificarEnvio(new TelegramException("sendMessage", "Too Many Requests", 429, 7), 1));
        Assert.Equal(TipoFalhaEnvio.Permanente, Tentativas.ClassificarEnvio(new TelegramException("sendMessage", "Bad Request", 400), 1).Tipo);
        Assert.Equal(TipoFalhaEnvio.Permanente, Tentativas.ClassificarEnvio(new TelegramException("sendMessage", "Forbidden", 403), 1).Tipo);
        Assert.Equal((TipoFalhaEnvio.Transitoria, TimeSpan.FromSeconds(10)),
            Tentativas.ClassificarEnvio(new HttpRequestException("sem rede"), 2));
        Assert.Equal(TipoFalhaEnvio.Transitoria, Tentativas.ClassificarEnvio(new TelegramException("sendMessage", "Bad Gateway", 502), 1).Tipo);
        Assert.Equal(TipoFalhaEnvio.Transitoria, Tentativas.ClassificarEnvio(new TaskCanceledException(), 1).Tipo);
    }
}

public sealed class BackupReservaTests
{
    [FactWindows]
    public void Drive_desmontado_usa_a_reserva_local()
    {
        var reserva = Rotinas.Backup.PastaReserva(@"G:\Meu Drive\PulsarHabits-backup", @"C:\dados", r => r != @"G:\");
        Assert.Equal(Path.Combine(@"C:\dados", "backup-reserva"), reserva);
    }

    [FactWindows]
    public void Drive_montado_usa_a_pasta_normal()
    {
        Assert.Null(Rotinas.Backup.PastaReserva(@"G:\Meu Drive\PulsarHabits-backup", @"C:\dados", _ => true));
    }
}

/// <summary>Telegram falso: cada chamada devolve a próxima resposta da fila.</summary>
internal sealed class TelegramFalso(params Func<HttpResponseMessage>[] respostas) : HttpMessageHandler
{
    private readonly Queue<Func<HttpResponseMessage>> _fila = new(respostas);
    public List<(string Metodo, string Corpo)> Chamadas { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Chamadas.Add((request.RequestUri!.Segments[^1], await request.Content!.ReadAsStringAsync(ct)));
        return _fila.Count > 0 ? _fila.Dequeue()() : Ok()();
    }

    public static Func<HttpResponseMessage> Ok() => Json("""{"ok":true,"result":{"message_id":1}}""");
    public static Func<HttpResponseMessage> Erro(int codigo, string extra = "") =>
        Json($$"""{"ok":false,"error_code":{{codigo}},"description":"falso"{{extra}}}""", (HttpStatusCode)codigo);
    public static Func<HttpResponseMessage> SemRede() => () => throw new HttpRequestException("Nenhuma conexão");

    private static Func<HttpResponseMessage> Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        () => new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}

public sealed class EntradaSaidaTests : IDisposable
{
    private readonly SqliteConnection _conexao = new("DataSource=:memory:");
    private readonly ServiceProvider _sp;

    public EntradaSaidaTests()
    {
        _conexao.Open();
        _sp = new ServiceCollection().AddDbContext<AppDbContext>(o => o.UseSqlite(_conexao)).BuildServiceProvider();
        Db().Database.EnsureCreated();
    }

    public void Dispose()
    {
        _sp.Dispose();
        _conexao.Dispose();
    }

    private AppDbContext Db() => _sp.CreateScope().ServiceProvider.GetRequiredService<AppDbContext>();

    private OutboxSender Enviador(TelegramFalso tg) =>
        new(_sp.GetRequiredService<IServiceScopeFactory>(),
            new TelegramApi(new HttpClient(tg), Options.Create(new Opcoes { TelegramToken = "x" })),
            NullLogger<OutboxSender>.Instance) { Intervalo = TimeSpan.Zero };

    private void Enfileirar(params string[] textos)
    {
        using var db = Db();
        foreach (var t in textos) Saida.Enfileirar(db, 42, t);
        db.SaveChanges();
    }

    private List<MensagemSaida> Saidas()
    {
        using var db = Db();
        return db.Saidas.OrderBy(s => s.Id).ToList();
    }

    // ------------------------------------------------------------ C1.09 outbox
    [Fact]
    public async Task Rede_fora_pausa_e_depois_envia_as_tres_na_ordem_sem_duplicar()
    {
        var tg = new TelegramFalso(TelegramFalso.SemRede());
        var enviador = Enviador(tg);
        Enfileirar("um", "dois", "tres");

        await enviador.EnviarLote(default); // rede fora: para no primeiro
        Assert.True(enviador.PausaAte > DateTime.UtcNow);
        Assert.All(Saidas(), s => Assert.Equal(StatusSaida.Pendente, s.Status));

        await enviador.EnviarLote(default); // rede voltou
        var enviados = tg.Chamadas.Skip(1).Select(c => c.Corpo).ToList();
        Assert.Equal(3, enviados.Count);
        Assert.Contains("\"um\"", enviados[0]);
        Assert.Contains("\"dois\"", enviados[1]);
        Assert.Contains("\"tres\"", enviados[2]);
        Assert.All(Saidas(), s => Assert.Equal(StatusSaida.Enviada, s.Status));
    }

    [Fact]
    public async Task Limite_429_respeita_o_retry_after()
    {
        var enviador = Enviador(new TelegramFalso(TelegramFalso.Erro(429, ""","parameters":{"retry_after":30}""")));
        Enfileirar("um");
        await enviador.EnviarLote(default);
        Assert.InRange((enviador.PausaAte - DateTime.UtcNow).TotalSeconds, 29, 31);
        Assert.Equal(StatusSaida.Pendente, Saidas()[0].Status);
    }

    [Fact]
    public async Task Recusa_400_vai_para_erro_e_as_outras_seguem()
    {
        var tg = new TelegramFalso(TelegramFalso.Erro(400));
        var enviador = Enviador(tg);
        Enfileirar("ruim", "boa");
        await enviador.EnviarLote(default);
        Assert.Equal([StatusSaida.Erro, StatusSaida.Enviada], Saidas().Select(s => s.Status));
        Assert.Equal(DateTime.MinValue, enviador.PausaAte);
    }

    [Fact]
    public async Task Imagem_vai_por_sendPhoto_com_legenda_e_botoes()
    {
        var foto = Path.GetTempFileName();
        await File.WriteAllBytesAsync(foto, [1, 2, 3]);
        try
        {
            using (var db = Db())
            {
                Saida.Enfileirar(db, 42, "legenda da foto", Saida.Linha(new Botao("Ok", "ok:1")), imagem: foto);
                db.SaveChanges();
            }
            var tg = new TelegramFalso();
            await Enviador(tg).EnviarLote(default);
            var (metodo, corpo) = Assert.Single(tg.Chamadas);
            Assert.Equal("sendPhoto", metodo);
            Assert.Contains("legenda da foto", corpo);
            Assert.Contains("inline_keyboard", corpo);
            Assert.Equal(StatusSaida.Enviada, Saidas()[0].Status);
        }
        finally { File.Delete(foto); }
    }

    [Fact]
    public void Legenda_de_foto_respeita_o_limite_do_telegram()
    {
        using var db = Db();
        var m = Saida.Enfileirar(db, 42, new string('a', 3000), imagem: "x.jpg");
        Assert.True(m.Texto.Length <= 1024);
        Assert.Equal(4001, Saida.Enfileirar(db, 42, new string('a', 5000)).Texto.Length);
    }

    // ------------------------------------------------------------ C1.08 entrada
    private static MensagemEntrada Entrada(long update, string? erro, DateTime proxima) => new()
    {
        UpdateId = update, ChatId = 42, Tipo = "texto", Texto = "msg " + update, RecebidaEm = DateTime.UtcNow,
        ProximaTentativaEm = proxima, UltimoErro = erro, Tentativas = erro is null ? 0 : 1,
    };

    [Fact]
    public async Task Quem_espera_a_ia_volta_junto_e_na_ordem()
    {
        var agora = DateTime.UtcNow;
        var ia = new IaIndisponivelException("limite", "x").Message;
        using var db = Db();
        var antiga = Entrada(1, ia, agora.AddSeconds(20));
        var outroErro = Entrada(2, "Falha da IA (interno): x", agora.AddSeconds(15));
        var falhouAgora = Entrada(3, null, agora);
        db.Entradas.AddRange(antiga, outroErro, falhouAgora);
        await db.SaveChangesAsync();

        var proxima = agora.AddSeconds(160);
        await InboxProcessor.AlinharEsperaIa(db, falhouAgora.Id, proxima, default);

        Assert.Equal(proxima, antiga.ProximaTentativaEm);           // espera a IA: alinhada
        Assert.Equal(agora.AddSeconds(15), outroErro.ProximaTentativaEm); // erro de outro tipo: não mexe
    }

    [Fact]
    public void Aviso_de_desistencia_diz_o_que_falhou()
    {
        var e = Entrada(1, "Falha da IA (interno): x", DateTime.UtcNow);
        e.Tentativas = 5;
        var texto = InboxProcessor.TextoDesistencia(e);
        Assert.Contains("\"msg 1\"", texto);
        Assert.Contains("5 tentativas", texto);
        Assert.Contains("mandar de novo", texto);
        e.Tipo = "foto";
        Assert.Contains("sua foto", InboxProcessor.TextoDesistencia(e));
    }
}
