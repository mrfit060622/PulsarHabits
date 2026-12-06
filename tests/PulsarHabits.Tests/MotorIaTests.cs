using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PulsarHabits.Configuracao;
using PulsarHabits.Corpo;
using PulsarHabits.Dados;
using PulsarHabits.IA;
using PulsarHabits.Ingles;
using PulsarHabits.Nutricao;
using PulsarHabits.Treino;
using Xunit;

namespace PulsarHabits.Tests;

/// <summary>Bridge falso: cada chamada devolve a próxima resposta da fila (ou lança a exceção).</summary>
internal sealed class BridgeFalso(params Func<HttpResponseMessage>[] respostas) : HttpMessageHandler
{
    private readonly Queue<Func<HttpResponseMessage>> _fila = new(respostas);
    public List<JsonNode> Pedidos { get; } = [];
    public List<string?> Tokens { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Pedidos.Add(JsonNode.Parse(await request.Content!.ReadAsStringAsync(ct))!);
        Tokens.Add(request.Headers.TryGetValues("X-Bridge-Token", out var v) ? v.Single() : null);
        return _fila.Dequeue()();
    }

    public static Func<HttpResponseMessage> Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        () => new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    public static Func<HttpResponseMessage> Erro(string tipo, HttpStatusCode status = HttpStatusCode.OK) =>
        Json($$"""{"ok":false,"erro":{"tipo":"{{tipo}}","mensagem":"falso"},"duracao_ms":5}""", status);

    public static Func<HttpResponseMessage> Ok(string texto = "oi", string json = "null") =>
        Json($$"""{"ok":true,"texto":{{JsonSerializer.Serialize(texto)}},"json":{{json}},"sessao_id":"s1","turnos":1,"duracao_ms":7}""");
}

/// <summary>C1.06: motor de IA contra um bridge falso, cobrindo os tipos de erro do contrato.</summary>
public sealed class MotorIaTests : IDisposable
{
    private readonly SqliteConnection _conexao = new("DataSource=:memory:");
    private readonly ServiceProvider _sp;

    public MotorIaTests()
    {
        _conexao.Open();
        _sp = new ServiceCollection()
            .AddDbContext<AppDbContext>(o => o.UseSqlite(_conexao))
            .BuildServiceProvider();
        using var s = _sp.CreateScope();
        s.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureCreated();
    }

    public void Dispose()
    {
        _sp.Dispose();
        _conexao.Dispose();
    }

    private ClaudeBridgeEngine Motor(BridgeFalso bridge) =>
        new(new HttpClient(bridge),
            Options.Create(new Opcoes { BridgeUrl = "http://falso", BridgeToken = "tk" }),
            _sp.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<ClaudeBridgeEngine>.Instance) { EsperaRetentativa = TimeSpan.Zero };

    private List<ChamadaIa> Chamadas()
    {
        using var s = _sp.CreateScope();
        return s.ServiceProvider.GetRequiredService<AppDbContext>().ChamadasIa.OrderBy(c => c.Id).ToList();
    }

    private static readonly PedidoIa Pedido = new("geral", "oi", CorrelacaoId: "c1");

    [Fact]
    public async Task Sucesso_manda_token_e_esquema_e_devolve_o_json()
    {
        var bridge = new BridgeFalso(BridgeFalso.Ok("{\"nota\":7}", "{\"nota\":7}"));
        var r = await Motor(bridge).Executar(Pedido with { EsquemaJson = Esquemas.CorrecaoIngles, SessaoId = "abc" }, default);

        Assert.Equal(7, r.Json!.Value.GetProperty("nota").GetInt32());
        Assert.Equal("s1", r.SessaoId);
        Assert.Equal("tk", bridge.Tokens.Single());
        Assert.Equal("object", (string?)bridge.Pedidos[0]["esquema_json"]!["type"]);
        Assert.Equal("abc", (string?)bridge.Pedidos[0]["sessao_id"]);
        var c = Assert.Single(Chamadas());
        Assert.True(c.Sucesso);
        Assert.Equal("c1", c.CorrelacaoId);
    }

    [Theory]
    [InlineData("limite")]
    [InlineData("login")]
    [InlineData("rede")]
    public async Task Limite_login_e_rede_ficam_pendentes_sem_retentar(string tipo)
    {
        var bridge = new BridgeFalso(BridgeFalso.Erro(tipo));
        var ex = await Assert.ThrowsAsync<IaIndisponivelException>(() => Motor(bridge).Executar(Pedido, default));
        Assert.Equal(tipo, ex.Tipo);
        Assert.Single(bridge.Pedidos);
        Assert.Equal(tipo, Assert.Single(Chamadas()).TipoErro);
    }

    [Fact]
    public async Task Token_recusado_401_fica_pendente()
    {
        var bridge = new BridgeFalso(BridgeFalso.Erro("auth", HttpStatusCode.Unauthorized));
        var ex = await Assert.ThrowsAsync<IaIndisponivelException>(() => Motor(bridge).Executar(Pedido, default));
        Assert.Equal("auth", ex.Tipo);
        Assert.Single(bridge.Pedidos);
    }

    [Fact]
    public async Task Timeout_retenta_uma_vez_e_pode_dar_certo()
    {
        var bridge = new BridgeFalso(BridgeFalso.Erro("timeout"), BridgeFalso.Ok());
        var r = await Motor(bridge).Executar(Pedido, default);
        Assert.Equal("oi", r.Texto);
        Assert.Equal([false, true], Chamadas().Select(c => c.Sucesso));
    }

    [Fact]
    public async Task Timeout_duas_vezes_fica_pendente()
    {
        var bridge = new BridgeFalso(BridgeFalso.Erro("timeout"), BridgeFalso.Erro("timeout"));
        var ex = await Assert.ThrowsAsync<IaIndisponivelException>(() => Motor(bridge).Executar(Pedido, default));
        Assert.Equal("timeout", ex.Tipo);
        Assert.Equal(2, Chamadas().Count);
    }

    [Fact]
    public async Task Interno_retenta_uma_vez_e_depois_falha()
    {
        var bridge = new BridgeFalso(BridgeFalso.Erro("interno"), BridgeFalso.Erro("interno"));
        var ex = await Assert.ThrowsAsync<IaFalhaException>(() => Motor(bridge).Executar(Pedido, default));
        Assert.Equal("interno", ex.Tipo);
        Assert.Equal(2, bridge.Pedidos.Count);
    }

    [Theory]
    [InlineData("esquema_invalido")]
    [InlineData("invalido")]
    public async Task Erro_do_pedido_falha_sem_retentar(string tipo)
    {
        var bridge = new BridgeFalso(BridgeFalso.Erro(tipo, tipo == "invalido" ? HttpStatusCode.BadRequest : HttpStatusCode.OK));
        var ex = await Assert.ThrowsAsync<IaFalhaException>(() => Motor(bridge).Executar(Pedido, default));
        Assert.Equal(tipo, ex.Tipo);
        Assert.Single(bridge.Pedidos);
    }

    [Fact]
    public async Task Bridge_fora_do_ar_fica_pendente()
    {
        var bridge = new BridgeFalso(() => throw new HttpRequestException("Nenhuma conexão pôde ser feita"));
        var ex = await Assert.ThrowsAsync<IaIndisponivelException>(() => Motor(bridge).Executar(Pedido, default));
        Assert.Equal("bridge_fora", ex.Tipo);
    }

    [Fact]
    public async Task Resposta_sem_json_conta_como_interno_e_nao_como_sucesso()
    {
        Func<HttpResponseMessage> texto500 = () => new HttpResponseMessage(HttpStatusCode.InternalServerError)
            { Content = new StringContent("Internal Server Error") };
        var bridge = new BridgeFalso(texto500, texto500);
        var ex = await Assert.ThrowsAsync<IaFalhaException>(() => Motor(bridge).Executar(Pedido, default));
        Assert.Equal("interno", ex.Tipo);
        Assert.All(Chamadas(), c => Assert.False(c.Sucesso));
    }

    [Theory]
    [InlineData("limite", true, false)]
    [InlineData("login", true, false)]
    [InlineData("timeout", true, true)]
    [InlineData("rede", true, false)]
    [InlineData("auth", true, false)]
    [InlineData("interno", false, true)]
    [InlineData("esquema_invalido", false, false)]
    [InlineData("invalido", false, false)]
    public void Politica_por_tipo(string tipo, bool passageiro, bool retenta)
    {
        Assert.Equal(passageiro, ClaudeBridgeEngine.EhPassageiro(tipo));
        Assert.Equal(retenta, ClaudeBridgeEngine.DeveRetentar(tipo));
    }

    // ------------------------------------------------------------ aviso único
    [Fact]
    public void Aviso_vai_uma_vez_por_queda()
    {
        var t0 = new DateTime(2026, 12, 4, 10, 0, 0, DateTimeKind.Utc);
        Assert.True(AvisoIa.DeveAvisar(null, null));                       // primeira queda
        Assert.False(AvisoIa.DeveAvisar(t0, t0.AddMinutes(-5)));           // ainda caída
        Assert.True(AvisoIa.DeveAvisar(t0, t0.AddMinutes(30)));            // voltou e caiu de novo
    }

    [Fact]
    public async Task Avaliar_marca_o_aviso_e_nao_repete_ate_a_ia_voltar()
    {
        using var s = _sp.CreateScope();
        var db = s.ServiceProvider.GetRequiredService<AppDbContext>();
        var t0 = new DateTime(2026, 12, 4, 10, 0, 0, DateTimeKind.Utc);

        Assert.Contains("login", await AvisoIa.Avaliar(db, "login", t0, default));
        await db.SaveChangesAsync();
        Assert.Null(await AvisoIa.Avaliar(db, "login", t0.AddMinutes(5), default));

        db.ChamadasIa.Add(new ChamadaIa { Agente = "geral", InicioEm = t0.AddMinutes(10), Sucesso = true });
        await db.SaveChangesAsync();
        Assert.Contains("limite", await AvisoIa.Avaliar(db, "limite", t0.AddMinutes(20), default));
    }

    [Fact]
    public void Textos_de_aviso_dizem_o_que_fazer()
    {
        Assert.Contains("rode claude", AvisoIa.Texto("login"));
        Assert.Contains("limite", AvisoIa.Texto("limite"));
        Assert.Contains("Reinicie", AvisoIa.Texto("auth"));
        Assert.Contains("indisponível", AvisoIa.Texto("rede"));
    }
}

/// <summary>Os esquemas mandados ao bridge batem com as classes que leem a resposta.</summary>
public sealed class EsquemasTests
{
    public static TheoryData<string, Type> Casos => new()
    {
        { nameof(Esquemas.EstimativaRefeicao), typeof(EstimativaRefeicao) },
        { nameof(Esquemas.AnaliseFotos), typeof(AnaliseFotos) },
        { nameof(Esquemas.TreinoInterpretado), typeof(TreinoInterpretado) },
        { nameof(Esquemas.LicaoGerada), typeof(LicaoGerada) },
        { nameof(Esquemas.CorrecaoIngles), typeof(CorrecaoIngles) },
        { nameof(Esquemas.Roteamento), typeof(Roteamento) },
        { nameof(Esquemas.PlanoGerado), typeof(PlanoGerado) },
    };

    private static JsonNode Esquema(string nome) =>
        (JsonNode)typeof(Esquemas).GetProperty(nome)!.GetValue(null)!;

    [Theory]
    [MemberData(nameof(Casos))]
    public void Todo_campo_do_esquema_existe_na_classe(string nome, Type tipo)
    {
        var doEsquema = new HashSet<string>();
        Coletar(Esquema(nome), doEsquema);
        var daClasse = new HashSet<string>();
        Propriedades(tipo, daClasse, []);
        Assert.Empty(doEsquema.Except(daClasse));
        Assert.DoesNotContain("@", Esquema(nome).ToJsonString()); // marcadores trocados
    }

    [Fact]
    public void Json_ja_conferido_e_lido_sem_extrair_do_texto()
    {
        var json = JsonDocument.Parse("""{"nota":"8","correcoes":[],"cartoes":[{"termo":"a","significado":"b"}]}""").RootElement;
        var c = JsonResposta.Ler<CorrecaoIngles>(new RespostaIa("texto que não é json", "s", 1, json));
        Assert.Equal(8, c.Nota);
        Assert.Single(c.Cartoes);
    }

    [Fact]
    public void Esforco_do_treino_e_lido_com_o_nome_do_agente()
    {
        var t = JsonResposta.Ler<TreinoInterpretado>("""{"exercicios":[],"esforco_1a10":8}""");
        Assert.Equal(8, t.Esforco1a10);
    }

    [Fact]
    public void Sem_json_continua_extraindo_do_texto()
    {
        var c = JsonResposta.Ler<CorrecaoIngles>(new RespostaIa("Segue: {\"nota\": 5}", "s", 1));
        Assert.Equal(5, c.Nota);
    }

    private static void Coletar(JsonNode? no, HashSet<string> nomes)
    {
        switch (no)
        {
            case JsonObject o:
                if (o["properties"] is JsonObject props)
                    foreach (var (k, _) in props) nomes.Add(k);
                foreach (var (_, v) in o) Coletar(v, nomes);
                break;
            case JsonArray a:
                foreach (var v in a) Coletar(v, nomes);
                break;
        }
    }

    private static void Propriedades(Type t, HashSet<string> nomes, HashSet<Type> vistos)
    {
        if (!vistos.Add(t)) return;
        foreach (var p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            nomes.Add(p.GetCustomAttribute<System.Text.Json.Serialization.JsonPropertyNameAttribute>()?.Name
                      ?? JsonNamingPolicy.SnakeCaseLower.ConvertName(p.Name));
            var alvo = Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType;
            if (alvo.IsGenericType && alvo.GetGenericTypeDefinition() == typeof(List<>)) alvo = alvo.GetGenericArguments()[0];
            if (alvo.IsClass && alvo != typeof(string) && alvo.Namespace?.StartsWith("PulsarHabits") == true)
                Propriedades(alvo, nomes, vistos);
        }
    }
}
