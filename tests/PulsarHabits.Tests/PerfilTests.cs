using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PulsarHabits.Corpo;
using PulsarHabits.Dados;
using PulsarHabits.Telegram;
using Xunit;

namespace PulsarHabits.Tests;

/// <summary>C2.02: /perfil conversacional, piso configurável e histórico em nutricao.meta_diaria.</summary>
public sealed class PerfilTests : IDisposable
{
    private readonly SqliteConnection _conexao = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private long _update;

    public PerfilTests()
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

    private ContextoMensagem Ctx(string texto)
    {
        var e = new MensagemEntrada { UpdateId = ++_update, ChatId = 1, Texto = texto, RecebidaEm = DateTime.UtcNow };
        _db.Entradas.Add(e);
        _db.SaveChanges();
        return new ContextoMensagem(_db, e);
    }

    private async Task<MensagemSaida> Ultima() => await _db.Saidas.OrderByDescending(s => s.Id).FirstAsync();

    private async Task<string> Comando(string argumentos)
    {
        await new ComandoPerfil().Executar(Ctx("/perfil " + argumentos), argumentos, default);
        await _db.SaveChangesAsync();
        return (await Ultima()).Texto;
    }

    private async Task<MensagemSaida> Texto(string texto)
    {
        var perfil = await _db.Perfis.SingleAsync();
        await PerfilFluxo.Responder(Ctx(texto), perfil, PerfilConversa.Ler(perfil.EstadoConversa)!, texto, default);
        await _db.SaveChangesAsync();
        return await Ultima();
    }

    // ---- regra pura

    [Fact]
    public void Conversa_segue_as_6_perguntas()
    {
        var r = PerfilConversa.Iniciar().Rascunho!;
        foreach (var (resposta, passo) in new[] { ("178", "peso"), ("94,5 kg", "cintura"), ("101cm", "idade"), ("33", "dias"), ("4", "local") })
        {
            var p = PerfilConversa.Responder(r, resposta);
            r = p.Rascunho!;
            Assert.Equal(passo, r.Passo);
        }
        Assert.Equal(new RascunhoPerfil("local", 178, 94.5, 101, 33, 4), r);
        Assert.True(PerfilConversa.Completo(r));
    }

    [Theory]
    [InlineData("altura", "1,78")]
    [InlineData("altura", "abc")]
    [InlineData("peso", "500")]
    [InlineData("cintura", "20")]
    [InlineData("idade", "8")]
    [InlineData("dias", "9")]
    public void Resposta_fora_da_faixa_repete_a_pergunta(string passo, string resposta)
    {
        var r = new RascunhoPerfil(passo);
        var p = PerfilConversa.Responder(r, resposta);
        Assert.Equal(r, p.Rascunho);
        Assert.StartsWith("Não entendi", p.Texto);
    }

    [Fact]
    public void Cintura_pode_pular_e_cancelar_para_tudo()
    {
        var p = PerfilConversa.Responder(new RascunhoPerfil("cintura", 178, 95), "pular");
        Assert.Equal("idade", p.Rascunho!.Passo);
        Assert.Null(p.Rascunho.CinturaCm);

        var c = PerfilConversa.Responder(new RascunhoPerfil("idade", 178, 95), "Cancelar");
        Assert.True(c.Cancelado);
        Assert.Null(c.Rascunho);
    }

    [Fact]
    public void Estado_vai_e_volta_e_estado_alheio_nao_e_perfil()
    {
        var r = new RascunhoPerfil("dias", 178, 95, null, 33);
        Assert.Equal(r, PerfilConversa.Ler(PerfilConversa.Estado(r)));
        Assert.Null(PerfilConversa.Ler("corrigir_refeicao:12"));
        Assert.Null(PerfilConversa.Ler("perfil:{quebrado"));
        Assert.Null(PerfilConversa.Ler(null));
    }

    [Fact]
    public void Piso_configurado_segura_a_meta()
    {
        var semPiso = CalculadoraMetas.Calcular(95, 178, 33, 4);
        var comPiso = CalculadoraMetas.Calcular(95, 178, 33, 4, pisoKcal: 2500);
        Assert.False(semPiso.NoPiso);
        Assert.True(comPiso.NoPiso);
        Assert.Equal(2500, comPiso.MetaKcal);
        Assert.Equal(2500, comPiso.Piso);
        Assert.Equal(semPiso.Tmb, semPiso.Piso);
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(5000)]
    public void Piso_fora_da_faixa_e_recusado(int piso)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CalculadoraMetas.Calcular(95, 178, 33, 4, pisoKcal: piso));
    }

    [Theory]
    [InlineData("corrigir_refeicao:3", true)]
    [InlineData("perfil:{}", true)]
    [InlineData("ingles_resposta:4", false)]
    [InlineData(null, false)]
    public void Conversa_de_perfil_le_o_texto_mesmo_que_pareca_registro(string? estado, bool le)
    {
        Assert.Equal(le, Roteador.EmConversaQueLeTexto(estado));
    }

    // ---- de ponta a ponta no banco

    [Fact]
    public async Task Perfil_vazio_comeca_a_conversa_e_o_botao_grava_tudo()
    {
        Assert.StartsWith("Vamos montar seu perfil", await Comando(""));
        await Texto("178");
        await Texto("95");
        await Texto("101");
        await Texto("33");
        var pergunta = await Texto("4");
        Assert.Contains("perfil:local:casa", pergunta.BotoesJson);

        await new CallbackPerfil().Executar(Ctx(""), "local:casa", default);
        await _db.SaveChangesAsync();

        var p = await _db.Perfis.SingleAsync();
        Assert.Null(p.EstadoConversa);
        Assert.Equal("casa", p.LocalTreino);
        Assert.Equal(178, p.AlturaCm);
        Assert.NotNull(p.MetaKcal);
        var meta = await _db.MetasDiarias.SingleAsync();
        Assert.Equal(p.MetaKcal, meta.Kcal);
        Assert.Equal(p.MetaProteinaG, meta.ProteinaG);
        var medida = await _db.Medidas.SingleAsync();
        Assert.Equal(95, medida.PesoKg);
        Assert.Equal(101, medida.CinturaCm);
        Assert.StartsWith("Perfil salvo: 178 cm, 95 kg, cintura 101 cm, 33 anos, 4 dia(s) de musculação (casa)", (await Ultima()).Texto);
    }

    [Fact]
    public async Task Botao_velho_nao_grava()
    {
        await new CallbackPerfil().Executar(Ctx(""), "local:casa", default);
        await _db.SaveChangesAsync();
        Assert.Contains("já terminou", (await Ultima()).Texto);
        Assert.Empty(_db.MetasDiarias);
    }

    [Fact]
    public async Task Forma_de_uma_linha_continua_e_grava_a_meta()
    {
        Assert.StartsWith("Perfil salvo", await Comando("178 95 33 4"));
        Assert.Equal(1, await _db.MetasDiarias.CountAsync());
        Assert.Contains("Meta (fase deficit)", await Comando(""));
    }

    [Fact]
    public async Task Piso_recalcula_e_guarda_nova_meta()
    {
        await Comando("178 95 33 4");
        var texto = await Comando("piso 2500");
        Assert.Contains("Meta recalculada: 2500 kcal", texto);
        Assert.Equal(2500, (await _db.Perfis.SingleAsync()).MetaKcal);
        Assert.Equal(2, await _db.MetasDiarias.CountAsync());
        Assert.True((await _db.MetasDiarias.OrderBy(m => m.Id).LastAsync()).NoPiso);

        await Comando("piso padrao");
        Assert.Null(await PerfilServico.Piso(_db, default));
        Assert.NotEqual(2500, (await _db.Perfis.SingleAsync()).MetaKcal);
    }

    [Fact]
    public async Task Piso_invalido_nao_muda_nada()
    {
        Assert.StartsWith("Use /perfil piso", await Comando("piso 800"));
        Assert.Null(await PerfilServico.Piso(_db, default));
    }
}
