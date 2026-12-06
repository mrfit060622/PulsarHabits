using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PulsarHabits.Dados;
using PulsarHabits.Rotinas;
using Xunit;

namespace PulsarHabits.Tests;

/// <summary>C1.10: os 4 casos da política de recuperação e as rotinas vindas de core.rotina.</summary>
public sealed class RotinasTests : IDisposable
{
    private readonly SqliteConnection _conexao = new("DataSource=:memory:");
    private readonly AppDbContext _db;

    private static readonly IReadOnlyList<DefinicaoRotina> Todas = [.. PoliticaRotinas.Padrao, PoliticaRotinas.Ingles(null)];
    private static DefinicaoRotina R(string nome) => Todas.Single(r => r.Nome == nome);

    public RotinasTests()
    {
        _conexao.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conexao).Options);
        _db.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _db.Dispose();
        _conexao.Dispose();
    }

    // ------------------------------------------------------------ os 4 casos do plano
    [Fact]
    public void Caso1_ainda_faz_sentido_executa_agora()
    {
        // revisão das 21h, PC ligou às 22h (segunda, 07/12)
        Assert.Equal(PoliticaRotinas.Decisao.Executar, PoliticaRotinas.Decidir(R("resumo_noite"), new DateTime(2026, 12, 7, 22, 0, 0), false));
    }

    [Fact]
    public void Caso2_passou_da_hora_vira_pergunta()
    {
        // lembrete das 5h40, PC ligou às 10h: roda como atrasada e o texto pergunta se treinou
        Assert.Equal(PoliticaRotinas.Decisao.Atrasada, PoliticaRotinas.Decidir(R("lembrete_treino"), new DateTime(2026, 12, 7, 10, 0, 0), false));
        var texto = BomDia.Texto(DayOfWeek.Monday, horarioNormal: false, diaDeTreino: true, treinou: false, pesou: true);
        Assert.StartsWith("Treinou hoje?", texto);
    }

    [Fact]
    public void Caso3_pc_desligado_dois_dias_gera_uma_retomada()
    {
        // última execução no sábado 05/12; voltou na terça 08/12: perdeu domingo e segunda
        var ultimas = Todas.ToDictionary(r => r.Nome, _ => new DateOnly(2026, 12, 5));
        var perdidas = Retomada.Perdidas(Todas, ultimas, new DateOnly(2026, 12, 8));

        Assert.Contains(("resumo_noite", new DateOnly(2026, 12, 6)), perdidas);
        Assert.Contains(("resumo_noite", new DateOnly(2026, 12, 7)), perdidas);
        Assert.DoesNotContain(("lembrete_treino", new DateOnly(2026, 12, 6)), perdidas); // domingo não tem bom-dia
        Assert.Contains(("lembrete_treino", new DateOnly(2026, 12, 7)), perdidas);

        var texto = Retomada.Texto(perdidas, new DateTime(2026, 12, 5, 21, 0, 0))!;
        Assert.Contains("Fiquei fora 2 dias (06/12 a 07/12)", texto);
        Assert.Contains("2× resumo das 21h", texto);
        Assert.Contains("bom-dia", texto);
        Assert.Contains("O backup roda agora", texto);
    }

    [Fact]
    public void Caso4_o_que_sempre_executa_roda_mesmo_atrasado()
    {
        // backup das 2h30 com o PC ligando às 23h: ainda executa (o semanal e o mensal entram com a mesma regra na C3.12)
        Assert.Equal(PoliticaRotinas.Decisao.Executar, PoliticaRotinas.Decidir(R("backup"), new DateTime(2026, 12, 7, 23, 0, 0), false));
        Assert.Equal(PoliticaRotinas.Decisao.Executar, PoliticaRotinas.Decidir(R("resumo_noite"), new DateTime(2026, 12, 6, 23, 50, 0), false)); // domingo
    }

    [Fact]
    public void Dia_normal_nao_gera_retomada()
    {
        var ontem = Todas.ToDictionary(r => r.Nome, _ => new DateOnly(2026, 12, 7));
        Assert.Empty(Retomada.Perdidas(Todas, ontem, new DateOnly(2026, 12, 8)));
        Assert.Null(Retomada.Texto([], null));
    }

    [Fact]
    public void Rotina_sem_historico_nao_gera_perdida_e_ausencia_longa_tem_teto()
    {
        Assert.Empty(Retomada.Perdidas(Todas, new Dictionary<string, DateOnly>(), new DateOnly(2026, 12, 8)));
        var muitoAntes = new Dictionary<string, DateOnly> { ["resumo_noite"] = new(2026, 1, 1) };
        Assert.Equal(Retomada.DiasMaximos, Retomada.Perdidas(Todas, muitoAntes, new DateOnly(2026, 12, 8)).Count);
    }

    // ------------------------------------------------------------ banco
    [Fact]
    public async Task Retomada_nao_se_repete_depois_de_registrada()
    {
        foreach (var r in Todas)
            _db.Set<RotinaExecucao>().Add(new RotinaExecucao { Nome = r.Nome, DiaLocal = new DateOnly(2026, 12, 5), ExecutadaEm = DateTime.UtcNow });
        await _db.SaveChangesAsync();

        var hoje = new DateOnly(2026, 12, 8);
        Assert.NotNull(await Retomada.Avaliar(_db, Todas, hoje, null, default));
        await _db.SaveChangesAsync();
        Assert.Null(await Retomada.Avaliar(_db, Todas, hoje, null, default));
        Assert.True(await _db.Set<RotinaExecucao>().AnyAsync(e => e.Modo == "retomada" && e.DiaLocal == new DateOnly(2026, 12, 7)));
    }

    [Fact]
    public async Task Rotinas_vem_da_tabela_com_horario_do_ingles_do_perfil()
    {
        Assert.Equal(5, await _db.Rotinas.CountAsync()); // linhas iniciais da migration

        var almoco = await _db.Rotinas.SingleAsync(r => r.Nome == "foto_almoco");
        almoco.Ativa = false;
        var bomDia = await _db.Rotinas.SingleAsync(r => r.Nome == "lembrete_treino");
        bomDia.Horario = new TimeOnly(6, 10);
        await _db.SaveChangesAsync();

        var defs = await Agendador.CarregarRotinas(_db, new Perfil { InglesHorario = new TimeOnly(19, 30) }, default);
        Assert.DoesNotContain(defs, d => d.Nome == "foto_almoco");
        Assert.Equal(new TimeOnly(6, 10), defs.Single(d => d.Nome == "lembrete_treino").Horario);
        Assert.Equal(new TimeOnly(19, 30), defs.Single(d => d.Nome == "ingles").Horario);
    }

    // ------------------------------------------------------------ C1.11 aviso ao iniciar
    [Fact]
    public void Voltei_diz_de_quando_a_quando_e_as_pendencias()
    {
        var texto = AvisoInicio.Texto(new DateTime(2026, 12, 7, 3, 10, 0), new DateTime(2026, 12, 7, 7, 25, 0), 2, null);
        Assert.Equal("Voltei. Fiquei fora das 03:10 às 07:25 (4h15).\nTenho 2 mensagens suas para responder; faço agora, na ordem.", texto);
    }

    [Fact]
    public void Voltei_de_outro_dia_mostra_a_data()
    {
        var texto = AvisoInicio.Texto(new DateTime(2026, 12, 6, 23, 0, 0), new DateTime(2026, 12, 7, 0, 30, 0), 0, null);
        Assert.Equal("Voltei. Fiquei fora de 06/12 23:00 até 07/12 00:30 (1h30).", texto);
    }

    [Fact]
    public void Reinicio_curto_sem_pendencia_nao_avisa()
    {
        var agora = new DateTime(2026, 12, 7, 11, 42, 0);
        Assert.Null(AvisoInicio.Texto(agora.AddMinutes(-2), agora, 0, null));
        Assert.Contains("1 mensagem sua", AvisoInicio.Texto(agora.AddMinutes(-2), agora, 1, null));
    }

    [Fact]
    public void Retomada_substitui_o_voltei_e_primeira_vez_pede_perfil()
    {
        Assert.Equal("Voltei. Fiquei fora em 06/12.\nTenho 1 mensagem sua para responder; faço agora.",
            AvisoInicio.Texto(DateTime.Now, DateTime.Now, 1, "Voltei. Fiquei fora em 06/12."));
        Assert.Contains("/perfil", AvisoInicio.Texto(null, DateTime.Now, 0, null));
    }

    [Fact]
    public async Task Sinal_de_vida_grava_e_le_em_utc()
    {
        var t = new DateTime(2026, 12, 7, 10, 0, 0, DateTimeKind.Utc);
        await AvisoInicio.MarcarSinal(_db, t, default);
        await _db.SaveChangesAsync();
        await AvisoInicio.MarcarSinal(_db, t.AddMinutes(1), default);
        await _db.SaveChangesAsync();
        Assert.Equal(t.AddMinutes(1), await AvisoInicio.UltimoSinal(_db, default));
    }
}
