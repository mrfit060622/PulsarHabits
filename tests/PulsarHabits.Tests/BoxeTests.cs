using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PulsarHabits.Dados;
using PulsarHabits.IA;
using PulsarHabits.Telegram;
using PulsarHabits.Treino;
using Xunit;

namespace PulsarHabits.Tests;

/// <summary>C2.09: boxe por blocos (rounds, tempo, foco, esforço) em treino.boxe_sessao.</summary>
public sealed class BoxeTests : IDisposable
{
    private readonly SqliteConnection _conexao = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private long _update;

    public BoxeTests()
    {
        _conexao.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conexao).Options);
        _db.Database.EnsureCreated();
        _db.Perfis.Add(new Perfil { Id = 1, AtualizadoEm = DateTime.UtcNow });
        _db.SaveChanges();
    }

    public void Dispose()
    {
        _db.Dispose();
        _conexao.Dispose();
    }

    // ---- regras puras

    [Theory]
    [InlineData("Técnica", "tecnica")]
    [InlineData("fundamentos de jab", "tecnica")]
    [InlineData("saco de pancada", "saco")]
    [InlineData("aparador com o professor", "manopla")]
    [InlineData("luta leve", "sparring")]
    [InlineData("shadow boxing", "sombra")]
    [InlineData("corrida", null)]
    [InlineData(null, null)]
    public void Foco_vira_vocabulario_fixo(string? texto, string? codigo) => Assert.Equal(codigo, FocoBoxe.Normalizar(texto));

    private static BoxeBloco B(int rounds, double? min = 3, string? foco = "saco", int? esforco = 7, long id = 0) =>
        new() { Id = id, Rounds = rounds, MinutosPorRound = min, Foco = foco, Esforco = esforco };

    [Fact]
    public void Texto_do_bloco()
    {
        Assert.Equal("6 rounds de 3 min, saco, esforço 8", BoxeTexto.Bloco(B(6, esforco: 8)));
        Assert.Equal("4 rounds", BoxeTexto.Bloco(B(4, null, null, null)));
    }

    [Fact]
    public void Pergunta_so_o_que_falta()
    {
        Assert.Equal((null, null), BoxeTexto.Perguntas(9, [B(6)]));

        var (texto, botoes) = BoxeTexto.Perguntas(9, [B(6, foco: null, esforco: null)]);
        Assert.Equal("Boxe: qual foi o foco? E o esforço de 1 a 10?", texto);
        Assert.Equal(3, botoes!.Count);
        Assert.Equal("boxe:9:f:tecnica", botoes[0][0].CallbackData);
        Assert.Equal("boxe:9:e:10", botoes[2][^1].CallbackData);

        Assert.Equal("Boxe: esforço de 1 a 10?", BoxeTexto.Perguntas(9, [B(6, esforco: null)]).Texto);
    }

    [Fact]
    public void Resumo_de_4_semanas_por_foco_e_semana()
    {
        var hoje = new DateOnly(2026, 12, 6);
        var d = new DadosResumoBoxe(hoje,
        [
            (hoje, B(6, esforco: 8, id: 5)),
            (hoje.AddDays(-2), B(3, foco: "tecnica", esforco: 6, id: 4)),
            (hoje.AddDays(-9), B(5, min: null, foco: null, esforco: null, id: 3)),
            (hoje.AddDays(-40), B(10, id: 1)), // fora das 4 semanas
        ]);
        Assert.Equal(
            "Boxe nas últimas 4 semanas: 3 dia(s), 14 rounds, 27 min (há rounds sem tempo).\n" +
            "Últimos 7 dias: 2 dia(s), 9 rounds (7 dias antes: 5).\n" +
            "Rounds por foco: saco 6 · sem foco 5 · técnica 3.\n" +
            "Esforço médio: 7.\n" +
            "Último: 06/12, 6 rounds de 3 min, saco, esforço 8.",
            ResumoBoxe.Texto(d).Replace("\r\n", "\n"));
        Assert.StartsWith("Nenhum boxe", ResumoBoxe.Texto(new DadosResumoBoxe(hoje, [])));
    }

    // ---- /treinei → blocos, botões, /desfazer

    private sealed class IaFalsa(string json) : IAiEngine
    {
        public Task<RespostaIa> Executar(PedidoIa pedido, CancellationToken ct) =>
            Task.FromResult(new RespostaIa(json, null, 1, JsonDocument.Parse(json).RootElement));
    }

    private ContextoMensagem Ctx(string texto)
    {
        var e = new MensagemEntrada { UpdateId = ++_update, ChatId = 1, Texto = texto, RecebidaEm = DateTime.UtcNow };
        _db.Entradas.Add(e);
        _db.SaveChanges();
        return new ContextoMensagem(_db, e);
    }

    private async Task<MensagemSaida> Ultima() => await _db.Saidas.OrderByDescending(s => s.Id).FirstAsync();

    private async Task<MensagemSaida> Treinei(string json, string texto = "boxe")
    {
        await new ComandoTreinei(new IaFalsa(json)).Executar(Ctx("/treinei " + texto), texto, default);
        await _db.SaveChangesAsync();
        return await Ultima();
    }

    [Fact]
    public async Task Dois_blocos_viram_duas_linhas_e_o_total_do_dia()
    {
        var s = await Treinei("""
            {"exercicios":[],"esforco_1a10":7,
             "boxe":[{"rounds":3,"minutos_por_round":3,"foco":"técnica"},{"rounds":4,"minutos_por_round":2,"foco":"saco","esforco_1a10":9}]}
            """);

        var blocos = await _db.BoxeBlocos.OrderBy(b => b.Id).ToListAsync();
        Assert.Equal(["tecnica", "saco"], blocos.Select(b => b.Foco));
        Assert.Equal([7, 9], blocos.Select(b => b.Esforco)); // bloco sem esforço usa o do treino
        Assert.Equal(7, (await _db.SessoesTreino.SingleAsync()).BoxeRounds);
        Assert.Contains("• Boxe: 3 rounds de 3 min, técnica, esforço 7", s.Texto);
        Assert.Contains("• Boxe: 4 rounds de 2 min, saco, esforço 9", s.Texto);
        Assert.Null(s.BotoesJson); // nada a perguntar
    }

    [Fact]
    public async Task Sem_foco_e_esforco_pergunta_e_os_botoes_gravam()
    {
        var s = await Treinei("""{"exercicios":[],"boxe":[{"rounds":6,"minutos_por_round":null,"foco":null}]}""");
        Assert.Contains("Tempo de round não informado", s.Texto);
        Assert.EndsWith("Boxe: qual foi o foco? E o esforço de 1 a 10?", s.Texto);
        var registro = (await _db.RegistrosTreinei.SingleAsync()).Id;
        Assert.Contains($"boxe:{registro}:f:saco", s.BotoesJson);

        await new CallbackBoxe().Executar(Ctx(""), $"{registro}:f:sparring", default);
        await new CallbackBoxe().Executar(Ctx(""), $"{registro}:e:8", default);
        await new CallbackBoxe().Executar(Ctx(""), $"{registro}:e:99", default); // inválido: ignora
        await _db.SaveChangesAsync();

        var b = await _db.BoxeBlocos.SingleAsync();
        Assert.Equal("sparring", b.Foco);
        Assert.Equal(8, b.Esforco);
        Assert.Equal("Esforço do boxe gravado: 8.", (await Ultima()).Texto);
    }

    [Fact]
    public async Task Desfazer_tira_os_blocos_e_botao_velho_avisa()
    {
        await Treinei("""{"exercicios":[],"boxe":[{"rounds":3,"minutos_por_round":3,"foco":"saco","esforco_1a10":6}]}""");
        await Treinei("""{"exercicios":[],"boxe":[{"rounds":4,"minutos_por_round":3,"foco":null,"esforco_1a10":6}]}""");
        var ultimo = await _db.RegistrosTreinei.OrderByDescending(r => r.Id).FirstAsync();

        await Desfazer.Aplicar(_db, "treino", ultimo.Id, default);
        await _db.SaveChangesAsync();

        Assert.Equal(3, (await _db.BoxeBlocos.SingleAsync()).Rounds);
        Assert.Equal(3, (await _db.SessoesTreino.SingleAsync()).BoxeRounds);

        await new CallbackBoxe().Executar(Ctx(""), $"{ultimo.Id}:f:saco", default);
        await _db.SaveChangesAsync();
        Assert.Contains("não existe mais", (await Ultima()).Texto);
    }

    [Fact]
    public async Task Comando_boxe_resume_do_banco()
    {
        await Treinei("""{"exercicios":[],"boxe":[{"rounds":5,"minutos_por_round":3,"foco":"manopla","esforco_1a10":7}]}""");
        await new ComandoBoxe().Executar(Ctx("/boxe"), "", default);
        await _db.SaveChangesAsync();
        Assert.StartsWith("Boxe nas últimas 4 semanas: 1 dia(s), 5 rounds, 15 min.", (await Ultima()).Texto);
    }
}
