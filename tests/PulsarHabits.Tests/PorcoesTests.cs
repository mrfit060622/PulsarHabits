using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PulsarHabits.Dados;
using PulsarHabits.IA;
using PulsarHabits.Nutricao;
using PulsarHabits.Telegram;
using Xunit;

namespace PulsarHabits.Tests;

/// <summary>C2.04: porção habitual aprendida no Corrigir e usada nas próximas estimativas.</summary>
public sealed class PorcoesTests : IDisposable
{
    private readonly SqliteConnection _conexao = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private long _update;

    public PorcoesTests()
    {
        _conexao.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conexao).Options);
        _db.Database.EnsureCreated();
        _db.Perfis.Add(new Perfil { Id = 1, MetaKcal = 2300, MetaProteinaG = 171, AtualizadoEm = DateTime.UtcNow });
        _db.SaveChanges();
    }

    public void Dispose()
    {
        _db.Dispose();
        _conexao.Dispose();
    }

    private sealed class IaFalsa(params string[] respostas) : IAiEngine
    {
        private readonly Queue<string> _fila = new(respostas);
        public List<PedidoIa> Pedidos { get; } = [];
        public Task<RespostaIa> Executar(PedidoIa pedido, CancellationToken ct)
        {
            Pedidos.Add(pedido);
            var json = _fila.Dequeue();
            return Task.FromResult(new RespostaIa(json, null, 1, JsonDocument.Parse(json).RootElement));
        }
    }

    private static string Estimativa(params (string Alimento, double Min, double Max)[] itens) =>
        JsonSerializer.Serialize(new
        {
            itens = itens.Select(i => new
            {
                alimento = i.Alimento, gramas_min = i.Min, gramas_max = i.Max,
                kcal_min = i.Min * 1.3, kcal_max = i.Max * 1.3, proteina_g = 5, carbo_g = 20, gordura_g = 1,
            }),
        });

    private ContextoMensagem Ctx()
    {
        var e = new MensagemEntrada { UpdateId = ++_update, ChatId = 1, Texto = "x", RecebidaEm = DateTime.UtcNow };
        _db.Entradas.Add(e);
        _db.SaveChanges();
        return new ContextoMensagem(_db, e);
    }

    private static ItemRefeicao Item(string alimento, double min, double max, string origem = "foto") =>
        new() { Alimento = alimento, GramasMin = min, GramasMax = max, Origem = origem };

    // ---- regras puras

    [Fact]
    public void So_marca_corrigido_o_que_mudou_10_por_cento_ou_mais()
    {
        var antigos = new[] { Item("Arroz branco", 180, 220), Item("feijão", 90, 110), Item("Salada", 50, 70) };
        var novos = new[] { Item("arroz branco", 150, 150), Item("Feijao", 95, 105), Item("Salada", 50, 70), Item("ovo", 50, 50) };

        Porcoes.MarcarCorrigidos(antigos, novos, "foto");

        Assert.Equal(["corrigido", "foto", "foto", "foto"], novos.Select(n => n.Origem));
    }

    [Fact]
    public void Item_ja_corrigido_continua_corrigido_numa_segunda_correcao()
    {
        var novos = new[] { Item("arroz", 150, 150) };
        Porcoes.MarcarCorrigidos([Item("arroz", 150, 150, "corrigido")], novos, "foto");
        Assert.Equal("corrigido", novos[0].Origem);
    }

    [Theory]
    [InlineData(null, 0, 152, 150)]       // primeira vez: a própria correção, a cada 5 g
    [InlineData(150.0, 1, 200, 175)]      // média com o histórico
    [InlineData(150.0, 5, 250, 175)]      // histórico pesa no máximo 3 vezes
    [InlineData(null, 0, 1, 5)]           // nunca menos de 5 g
    public void Porcao_nova_pondera_o_historico(double? atual, int vezes, double nova, double esperada)
    {
        Assert.Equal(esperada, Porcoes.Atualizar(atual, vezes, nova));
    }

    // ---- fluxo completo: estimar → corrigir → confirmar → próxima estimativa

    [Fact]
    public async Task Correcao_confirmada_vira_porcao_e_entra_na_proxima_estimativa()
    {
        var ia = new IaFalsa(
            Estimativa(("arroz branco", 180, 220), ("frango grelhado", 100, 140)),
            Estimativa(("arroz branco", 150, 150), ("frango grelhado", 100, 140)),
            Estimativa(("arroz branco", 140, 160)));
        var servico = new NutricaoService(ia);

        await servico.EstimarERascunhar(Ctx(), null, "arroz e frango", null, default);
        await _db.SaveChangesAsync();
        var refeicao = await _db.Refeicoes.SingleAsync();

        await servico.Corrigir(Ctx(), refeicao.Id, "o arroz era 150 g", default);
        await _db.SaveChangesAsync();
        Assert.Empty(_db.PorcoesHabituais); // só aprende ao confirmar

        await new CallbackRefeicao().Executar(Ctx(), $"ok:{refeicao.Id}", default);
        await _db.SaveChangesAsync();

        var porcao = await _db.PorcoesHabituais.SingleAsync();
        Assert.Equal("arroz branco", porcao.Chave);
        Assert.Equal(150, porcao.Gramas);
        Assert.Equal(1, porcao.Vezes);
        Assert.Contains("Porção guardada para as próximas: arroz branco ≈ 150 g",
            (await _db.Saidas.OrderByDescending(s => s.Id).FirstAsync()).Texto);

        await servico.EstimarERascunhar(Ctx(), null, "arroz", null, default);
        var contexto = JsonSerializer.Serialize(ia.Pedidos[^1].Contexto);
        Assert.Contains("\"porcoes_habituais\":[{\"alimento\":\"arroz branco\",\"gramas\":150}]", contexto);
    }

    [Fact]
    public async Task Refeicao_descartada_nao_ensina()
    {
        var ia = new IaFalsa(Estimativa(("arroz", 200, 200)), Estimativa(("arroz", 100, 100)));
        var servico = new NutricaoService(ia);
        await servico.EstimarERascunhar(Ctx(), null, "arroz", null, default);
        await _db.SaveChangesAsync();
        var id = (await _db.Refeicoes.SingleAsync()).Id;
        await servico.Corrigir(Ctx(), id, "era 100 g", default);
        await new CallbackRefeicao().Executar(Ctx(), $"del:{id}", default);
        await _db.SaveChangesAsync();

        Assert.Empty(_db.PorcoesHabituais);
    }

    [Fact]
    public async Task Comando_lista_e_remove()
    {
        _db.PorcoesHabituais.Add(new PorcaoHabitual { Chave = "arroz branco", Alimento = "Arroz branco", Gramas = 150, Vezes = 2, AtualizadaEm = DateTime.UtcNow });
        await _db.SaveChangesAsync();

        await new ComandoPorcoes().Executar(Ctx(), "", default);
        await _db.SaveChangesAsync();
        Assert.Contains("• Arroz branco: 150 g (2x)", (await _db.Saidas.OrderByDescending(s => s.Id).FirstAsync()).Texto);

        await new ComandoPorcoes().Executar(Ctx(), "remover arroz", default);
        await _db.SaveChangesAsync();
        Assert.Empty(_db.PorcoesHabituais);
    }
}
