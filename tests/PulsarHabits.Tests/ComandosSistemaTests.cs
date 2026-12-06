using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PulsarHabits.Dados;
using PulsarHabits.Rotinas;
using PulsarHabits.Telegram;
using Xunit;

namespace PulsarHabits.Tests;

/// <summary>C1.14: /silencio, /tom e /status.</summary>
public sealed class ComandosSistemaTests : IDisposable
{
    private readonly SqliteConnection _conexao = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private long _update;

    public ComandosSistemaTests()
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

    private async Task<string> Rodar(IComando comando, string argumentos)
    {
        var entrada = new MensagemEntrada { UpdateId = ++_update, ChatId = 1, Texto = "/" + comando.Nome, RecebidaEm = DateTime.UtcNow };
        _db.Entradas.Add(entrada);
        await _db.SaveChangesAsync();
        await comando.Executar(new ContextoMensagem(_db, entrada), argumentos, CancellationToken.None);
        await _db.SaveChangesAsync();
        return (await _db.Saidas.OrderByDescending(s => s.Id).FirstAsync()).Texto;
    }

    // ---- /silencio

    [Theory]
    [InlineData("2026-12-07 22:00", "2026-12-08 05:00")] // à noite: até as 5h de amanhã
    [InlineData("2026-12-07 03:00", "2026-12-07 05:00")] // de madrugada: até as 5h de hoje
    [InlineData("2026-12-07 05:00", "2026-12-08 05:00")]
    [InlineData("2026-12-07 12:30", "2026-12-08 05:00")]
    public void Silencio_sem_duracao_vai_ate_as_5h(string agora, string ate)
    {
        Assert.Equal(DateTime.Parse(ate), Silencio.AteLocal(DateTime.Parse(agora)));
    }

    [Fact]
    public void Silencio_ativo_so_antes_do_fim()
    {
        var agora = new DateTime(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);
        Assert.True(Silencio.Ativo(agora.AddMinutes(1), agora));
        Assert.False(Silencio.Ativo(agora, agora));
        Assert.False(Silencio.Ativo(null, agora));
    }

    [Theory]
    [InlineData("resumo_noite", false, false, true)]
    [InlineData("resumo_noite", true, false, true)]   // pausa deixa o resumo
    [InlineData("resumo_noite", false, true, false)]  // silêncio corta até o resumo
    [InlineData("foto_almoco", true, false, false)]
    [InlineData("foto_almoco", false, true, false)]
    [InlineData("ingles", false, false, true)]
    public void Pausa_e_silencio_nas_rotinas(string rotina, bool pausado, bool silencio, bool envia)
    {
        Assert.Equal(envia, PoliticaRotinas.Envia(rotina, pausado, silencio));
    }

    [Fact]
    public async Task Silencio_grava_o_fim_e_off_apaga()
    {
        var texto = await Rodar(new ComandoSilencio(), "3h");
        Assert.StartsWith("Silêncio até", texto);
        var ate = await Silencio.Ate(_db, CancellationToken.None);
        Assert.NotNull(ate);
        Assert.InRange(ate!.Value - DateTime.UtcNow, TimeSpan.FromMinutes(179), TimeSpan.FromMinutes(181));

        await Rodar(new ComandoSilencio(), "off");
        Assert.Null(await Silencio.Ate(_db, CancellationToken.None));
    }

    [Fact]
    public async Task Silencio_com_argumento_invalido_nao_grava()
    {
        Assert.StartsWith("Use /silencio", await Rodar(new ComandoSilencio(), "amanha"));
        Assert.Null(await Silencio.Ate(_db, CancellationToken.None));
    }

    // ---- /tom

    [Theory]
    [InlineData("nutricao duro", "nutricao", "duro")]
    [InlineData("Nutrição leve", "nutricao", "leve")]
    [InlineData("treino padrao", "treino", null)]
    [InlineData("inglês padrão", "ingles", null)]
    public void Tom_le_agente_e_tom(string argumentos, string agente, string? tom)
    {
        var r = Tons.Ler(argumentos);
        Assert.NotNull(r);
        Assert.Equal([agente], r!.Value.Agentes);
        Assert.Equal(tom, r.Value.Tom);
    }

    [Theory]
    [InlineData("")]
    [InlineData("nutricao")]
    [InlineData("financas duro")]
    [InlineData("treino bravo")]
    [InlineData("treino duro demais")]
    public void Tom_invalido(string argumentos)
    {
        Assert.Null(Tons.Ler(argumentos));
    }

    [Fact]
    public void Tom_todos_vale_para_os_quatro()
    {
        Assert.Equal(Tons.Agentes, Tons.Ler("todos leve")!.Value.Agentes);
    }

    [Fact]
    public void Tom_entra_no_fim_do_prompt_e_padrao_nao_muda_nada()
    {
        Assert.Equal("Responda.", Tons.Aplicar("Responda.", null));
        Assert.Equal("Responda.", Tons.Aplicar("Responda.", "qualquer"));
        Assert.StartsWith("Responda.\n\nTOM PEDIDO PELO USUÁRIO: duro.", Tons.Aplicar("Responda.", "duro"));
        Assert.Contains("leve", Tons.Aplicar("Responda.", "leve"));
    }

    [Fact]
    public async Task Tom_grava_por_agente_e_padrao_volta()
    {
        await Rodar(new ComandoTom(), "todos duro");
        await Rodar(new ComandoTom(), "ingles leve");
        Assert.Equal("duro", await Tons.Ler(_db, "nutricao", CancellationToken.None));
        Assert.Equal("leve", await Tons.Ler(_db, "ingles", CancellationToken.None));

        await Rodar(new ComandoTom(), "nutricao padrao");
        Assert.Null(await Tons.Ler(_db, "nutricao", CancellationToken.None));

        var resumo = await Rodar(new ComandoTom(), "");
        Assert.Contains("• nutricao: padrão", resumo);
        Assert.Contains("• treino: duro", resumo);
        Assert.Contains("• ingles: leve", resumo);
    }

    // ---- /status

    private static readonly DateTime Agora = new(2026, 12, 7, 15, 0, 0);

    private static DadosStatus Base() => new(
        NoArDesdeLocal: Agora.AddHours(-3), BridgeOk: true,
        UltimaIaOkLocal: Agora.AddMinutes(-10), UltimoErroIa: null,
        EntradasPendentes: 0, EntradasComErroHoje: 0, SaidasNaFila: 0,
        UltimoBackupLocal: Agora.Date.AddHours(2.5), UltimoTesteRestauracaoLocal: null,
        ProativasHoje: 2, LimiteProativas: 4, PausaAteLocal: null, SilencioAteLocal: null);

    [Fact]
    public void Status_tudo_ok()
    {
        var t = StatusSistema.Texto(Base(), Agora);
        Assert.Contains("Bridge: ok", t);
        Assert.Contains("IA: última resposta ok hoje 14:50", t);
        Assert.Contains("Backup: hoje 02:30; teste de restauração: nunca", t);
        Assert.Contains("Proativas hoje: 2 de 4", t);
        Assert.DoesNotContain("ATRASADO", t);
        Assert.DoesNotContain("Pausa", t);
        Assert.DoesNotContain("Silêncio", t);
    }

    [Fact]
    public void Status_mostra_problemas()
    {
        var d = Base() with
        {
            BridgeOk = false,
            UltimoErroIa = (Agora.AddMinutes(-5), "bridge_fora"),
            EntradasPendentes = 3,
            EntradasComErroHoje = 1,
            UltimoBackupLocal = Agora.AddDays(-2),
            PausaAteLocal = Agora.AddDays(2),
            SilencioAteLocal = Agora.AddHours(14),
        };
        var t = StatusSistema.Texto(d, Agora);
        Assert.Contains("Bridge: FORA", t);
        Assert.Contains("depois disso, erro bridge_fora hoje 14:55", t);
        Assert.Contains("3 sua(s) pendente(s), 0 na fila de envio, 1 com erro hoje", t);
        Assert.Contains("(ATRASADO)", t);
        Assert.Contains("Pausa até 09/12 15:00", t);
        Assert.Contains("Silêncio até 08/12 05:00", t);
    }

    [Fact]
    public void Status_erro_antigo_nao_aparece()
    {
        var d = Base() with { UltimoErroIa = (Agora.AddHours(-2), "timeout") };
        Assert.DoesNotContain("erro timeout", StatusSistema.Texto(d, Agora));
    }

    [Fact]
    public void Status_pausa_vencida_nao_aparece()
    {
        var d = Base() with { PausaAteLocal = Agora.AddHours(-1), SilencioAteLocal = Agora.AddMinutes(-1) };
        var t = StatusSistema.Texto(d, Agora);
        Assert.DoesNotContain("Pausa", t);
        Assert.DoesNotContain("Silêncio", t);
    }
}
