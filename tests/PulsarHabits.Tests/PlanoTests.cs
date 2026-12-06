using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PulsarHabits.Dados;
using PulsarHabits.IA;
using PulsarHabits.Rotinas;
using PulsarHabits.Telegram;
using PulsarHabits.Treino;
using Xunit;

namespace PulsarHabits.Tests;

/// <summary>C2.10: plano semanal gerado pelo agente, validado por regra pura, gravado e versionado; /treino mostra o do dia.</summary>
public sealed class PlanoTests : IDisposable
{
    private static readonly Catalogo Cat = CatalogoExercicios.Com();
    private readonly SqliteConnection _conexao = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private long _update;

    public PlanoTests()
    {
        _conexao.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conexao).Options);
        _db.Database.EnsureCreated();
        _db.Perfis.Add(new Perfil { Id = 1, DiasTreinoSemana = 4, LocalTreino = "academia", AtualizadoEm = DateTime.UtcNow });
        _db.SaveChanges();
    }

    public void Dispose()
    {
        _db.Dispose();
        _conexao.Dispose();
    }

    // ---- plano de referência: superior/inferior 2x, boxe qua e sáb, descanso dom

    private static ExercicioPlano E(string codigo, int series, int min = 8, int max = 12) =>
        new() { Codigo = codigo, Series = series, RepMin = min, RepMax = max, DescansoS = 90 };

    private static List<ExercicioPlano> Superior() =>
    [
        E("supino_reto_barra", 3), E("crucifixo_halteres", 2),
        E("remada_curvada_barra", 3), E("puxada_frente", 2),
        E("desenvolvimento_halteres", 3), E("elevacao_lateral_halteres", 2, 12, 15),
        E("rosca_direta_barra", 3), E("rosca_martelo", 2),
        E("triceps_corda", 3), E("triceps_testa", 2),
    ];

    private static List<ExercicioPlano> Inferior() =>
        [E("agachamento_livre", 4, 6, 10), E("leg_press_45", 3), E("mesa_flexora", 3), E("prancha", 3, 30, 30)];

    private static BoxePlano Boxe() => new() { Rounds = 6, MinutosPorRound = 3, Foco = "técnica" };

    private static PlanoGerado Valido() => new()
    {
        Dias =
        [
            new() { Dia = "seg", Titulo = "Superior A", Exercicios = Superior() },
            new() { Dia = "ter", Titulo = "Inferior A", Exercicios = Inferior() },
            new() { Dia = "qua", Titulo = "Boxe", Exercicios = [], Boxe = Boxe() },
            new() { Dia = "qui", Titulo = "Superior B", Exercicios = Superior() },
            new() { Dia = "sex", Titulo = "Inferior B", Exercicios = Inferior() },
            new() { Dia = "sab", Titulo = "Boxe", Exercicios = [], Boxe = Boxe() },
            new() { Dia = "dom", Exercicios = [] },
        ],
        Progressao = "dupla",
    };

    private static DiaPlano Dia(PlanoGerado p, string d) => p.Dias.Single(x => x.Dia == d);

    // ---- regras puras

    [Fact]
    public void Plano_de_referencia_passa()
    {
        Assert.Empty(RegrasPlano.Validar(Valido(), Cat, 4));
        var v = RegrasPlano.VolumePorGrupo(Valido(), Cat);
        Assert.Equal((20, 2), v["pernas"]);
        Assert.Equal((10, 2), v["peito"]);
    }

    [Fact]
    public void Grupo_em_um_dia_so_ou_com_menos_de_10_series_e_recusado()
    {
        var p = Valido();
        Dia(p, "qui").Exercicios!.RemoveAll(e => e.Codigo.StartsWith("supino") || e.Codigo.StartsWith("crucifixo"));
        Dia(p, "seg").Exercicios!.Single(e => e.Codigo == "rosca_martelo").Series = 1;
        var erros = RegrasPlano.Validar(p, Cat, 4);
        Assert.Contains("peito: treinado em 1 dia(s); precisa de 2", erros);
        Assert.Contains("peito: 5 séries na semana; precisa de 10+", erros);
        Assert.Contains("biceps: 9 séries na semana; precisa de 10+", erros);
    }

    [Fact]
    public void Sem_boxe_e_sem_descanso_e_recusado()
    {
        var p = Valido();
        Dia(p, "qua").Boxe = null;
        Dia(p, "sab").Boxe = null;
        Assert.Contains("falta boxe: pelo menos 1 dia", RegrasPlano.Validar(p, Cat, 4));

        p = Valido();
        Dia(p, "dom").Boxe = Boxe();
        Assert.Contains("falta 1 dia de descanso", RegrasPlano.Validar(p, Cat, 4));
    }

    [Fact]
    public void Dias_de_musculacao_seguem_o_perfil()
    {
        Assert.Contains("musculação em 4 dias; o perfil pede 3", RegrasPlano.Validar(Valido(), Cat, 3));
        Assert.Empty(RegrasPlano.Validar(Valido(), Cat, 6)); // fora de 3–4: aceita 3 a 4
        var p = Valido();
        p.Dias.RemoveAt(6);
        Assert.Contains("o plano precisa ter os 7 dias (seg a dom), cada um uma vez", RegrasPlano.Validar(p, Cat, 4));
    }

    [Fact]
    public void Codigo_fora_do_catalogo_e_repeticao_sem_faixa_sao_recusados()
    {
        var p = Valido();
        Dia(p, "seg").Exercicios!.Add(E("supino_voador", 2));
        Dia(p, "ter").Exercicios![0].RepMax = 7; // agachamento 6–7: sem faixa para progredir
        var erros = RegrasPlano.Validar(p, Cat, 4);
        Assert.Contains("seg: código 'supino_voador' não está no catálogo", erros);
        Assert.Contains(erros, e => e.StartsWith("ter: Agachamento livre precisa de faixa"));
        Assert.DoesNotContain(erros, e => e.Contains("Prancha")); // core pode ter faixa fixa
    }

    [Fact]
    public void Dia_com_series_demais_e_recusado()
    {
        var p = Valido();
        Dia(p, "seg").Exercicios!.Add(E("peck_deck", 6));
        Assert.Contains("seg: 31 séries no dia (máximo 30)", RegrasPlano.Validar(p, Cat, 4));
    }

    [Theory]
    [InlineData(null, null, 8, 8, null)]           // primeira vez: sem carga, começa no mínimo da faixa
    [InlineData(10, 60.0, 8, 11, 60.0)]            // dentro da faixa: mesma carga, +1 repetição
    [InlineData(6, 60.0, 8, 8, 60.0)]              // abaixo da faixa: mesma carga até o mínimo
    [InlineData(12, 60.0, 8, 8, 62.5)]             // topo da faixa: sobe 2,5 kg e volta ao mínimo
    public void Progressao_dupla(int? reps, double? carga, int repMin, int alvo, double? cargaAlvo)
    {
        var ultima = reps is null ? null : new MelhorSerie(reps.Value, carga!.Value);
        var s = ProgressaoCarga.Sugerir(ultima, repMin, 12, "peito");
        Assert.Equal(alvo, s.RepeticoesAlvo);
        Assert.Equal(cargaAlvo, s.CargaKg);
    }

    [Fact]
    public void Pernas_sobem_5_kg()
    {
        Assert.Equal(105, ProgressaoCarga.Sugerir(new MelhorSerie(10, 100), 6, 10, "pernas").CargaKg);
    }

    [Fact]
    public void Treino_do_dia_traz_carga_sugerida_e_comando_pronto()
    {
        var historico = new List<ResumoDia>
        {
            ResumoTreino.Resumir(new DateOnly(2026, 11, 30), [new SessaoTreino
            {
                Series = [new SerieTreino { Exercicio = "Supino reto barra", Grupo = "peito", Series = 3, Repeticoes = 12, CargaKg = 60 }],
            }]),
        };
        var t = TreinoDoDia.Texto(Valido(), DayOfWeek.Monday, Cat, historico);
        Assert.StartsWith("Treino de hoje (seg): Superior A", t);
        Assert.Contains("• Supino reto barra 3x8–12, descanso 90s · última 60 kg x12 (topo da faixa) → subir para 62,5 kg x8", t);
        Assert.Contains("• Remada curvada barra 3x8–12, descanso 90s · primeira vez", t);
        Assert.Contains("/treinei Supino reto barra 3x8 62,5kg, Crucifixo halteres 2x8, ", t);

        Assert.Equal("Hoje (dom) é descanso no plano. Próximo: seg, Superior A.", TreinoDoDia.Texto(Valido(), DayOfWeek.Sunday, Cat, []));
        Assert.Contains("/treinei boxe 6 rounds de 3 min", TreinoDoDia.Texto(Valido(), DayOfWeek.Wednesday, Cat, []));
    }

    [Fact]
    public void Bom_dia_usa_o_treino_do_plano()
    {
        var curto = TreinoDoDia.Curto(TreinoDoDia.Do(Valido(), DayOfWeek.Monday), Cat);
        Assert.Equal("Superior A (Supino reto barra, Crucifixo halteres, +8)", curto);
        Assert.Null(TreinoDoDia.Curto(TreinoDoDia.Do(Valido(), DayOfWeek.Sunday), Cat));

        var t = BomDia.Texto(DayOfWeek.Monday, true, true, false, true, "30/11 (peito)", curto)!;
        Assert.Contains("Treino às 6h: Superior A (Supino reto barra, Crucifixo halteres, +8).", t);
        Assert.DoesNotContain("Último treino", t);
    }

    // ---- banco: gerar, validar, gravar versão

    private sealed class IaFalsa(params PlanoGerado[] planos) : IAiEngine
    {
        private readonly Queue<PlanoGerado> _fila = new(planos);
        public List<PedidoIa> Pedidos { get; } = [];
        public Task<RespostaIa> Executar(PedidoIa pedido, CancellationToken ct)
        {
            Pedidos.Add(pedido);
            var json = JsonSerializer.Serialize(_fila.Dequeue(), JsonResposta.Opcoes);
            return Task.FromResult(new RespostaIa(json, null, 1, JsonDocument.Parse(json).RootElement));
        }
    }

    private async Task<string> Plano(IAiEngine ia, string argumentos)
    {
        var e = new MensagemEntrada { UpdateId = ++_update, ChatId = 1, Texto = "/plano " + argumentos, RecebidaEm = DateTime.UtcNow };
        _db.Entradas.Add(e);
        await _db.SaveChangesAsync();
        await new ComandoPlano(ia).Executar(new ContextoMensagem(_db, e), argumentos, default);
        await _db.SaveChangesAsync();
        return (await _db.Saidas.OrderByDescending(s => s.Id).FirstAsync()).Texto;
    }

    [Fact]
    public async Task Plano_recusado_volta_ao_agente_com_os_problemas_e_o_corrigido_e_gravado()
    {
        var semBoxe = Valido();
        Dia(semBoxe, "qua").Boxe = null;
        Dia(semBoxe, "sab").Boxe = null;
        var ia = new IaFalsa(semBoxe, Valido());

        var texto = await Plano(ia, "novo mais ombro");

        Assert.StartsWith("Plano novo gravado.\nPlano v1", texto);
        Assert.Equal(2, ia.Pedidos.Count);
        Assert.Contains("Pedido do usuário: mais ombro", ia.Pedidos[0].Prompt);
        Assert.Contains("falta boxe", JsonSerializer.Serialize(ia.Pedidos[1].Contexto));
        var r = await _db.Planos.SingleAsync();
        Assert.True(r.Ativo);
        Assert.Equal("mais ombro", r.Pedido);
        Assert.Empty(RegrasPlano.Validar(PlanoServico.Ler(r.Json), Cat, 4));
    }

    [Fact]
    public async Task Dois_planos_fora_da_regra_nao_gravam_nada()
    {
        var semDescanso = Valido();
        Dia(semDescanso, "dom").Boxe = Boxe();
        var texto = await Plano(new IaFalsa(semDescanso, semDescanso), "novo");
        Assert.StartsWith("Não gravei", texto);
        Assert.Contains("• falta 1 dia de descanso", texto);
        Assert.Empty(_db.Planos);
    }

    [Fact]
    public async Task Novo_plano_vira_nova_versao_e_o_anterior_fica_guardado()
    {
        await Plano(new IaFalsa(Valido()), "novo");
        await Plano(new IaFalsa(Valido()), "novo");

        var planos = await _db.Planos.OrderBy(p => p.Versao).ToListAsync();
        Assert.Equal([1, 2], planos.Select(p => p.Versao));
        Assert.Equal([false, true], planos.Select(p => p.Ativo));
        Assert.StartsWith("Plano v2", await Plano(new IaFalsa(), ""));
    }

    [Fact]
    public async Task Dias_de_treino_vem_do_plano_e_treino_mostra_o_de_hoje()
    {
        Assert.Null(await PlanoServico.DiasDeTreino(_db, default));
        await Plano(new IaFalsa(Valido()), "novo");

        var dias = await PlanoServico.DiasDeTreino(_db, default);
        Assert.Equal(6, dias!.Count);
        Assert.DoesNotContain(DayOfWeek.Sunday, dias);

        var e = new MensagemEntrada { UpdateId = ++_update, ChatId = 1, Texto = "/treino", RecebidaEm = DateTime.UtcNow };
        _db.Entradas.Add(e);
        await _db.SaveChangesAsync();
        await new ComandoTreino().Executar(new ContextoMensagem(_db, e), "", default);
        await _db.SaveChangesAsync();
        var texto = (await _db.Saidas.OrderByDescending(s => s.Id).FirstAsync()).Texto;
        Assert.Contains($"({RegrasPlano.Sigla(Horario.HojeLocal.DayOfWeek)})", texto);
        Assert.EndsWith("Nenhum treino registrado ainda. Use /treinei.", texto);
    }

    [Fact]
    public async Task Sem_perfil_pede_o_perfil_antes()
    {
        (await _db.Perfis.SingleAsync()).DiasTreinoSemana = null;
        await _db.SaveChangesAsync();
        Assert.Contains("Use /perfil", await Plano(new IaFalsa(), "novo"));
    }
}
