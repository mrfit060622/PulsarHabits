using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PulsarHabits.Dados;
using PulsarHabits.IA;
using PulsarHabits.Telegram;
using PulsarHabits.Treino;
using Xunit;

namespace PulsarHabits.Tests;

/// <summary>C2.08: recorde pessoal (Epley) e o aceite das 20 frases do /treinei.</summary>
public sealed class RecordeTests : IDisposable
{
    private readonly SqliteConnection _conexao = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private long _update;

    public RecordeTests()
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

    private static SerieTreino S(string ex, int reps, double? carga, int series = 3) =>
        new() { Exercicio = ex, Grupo = "peito", Series = series, Repeticoes = reps, CargaKg = carga };

    private static readonly DateOnly D1 = new(2026, 11, 30);

    // ---- regra pura

    [Fact]
    public void Recorde_e_o_melhor_1rm_de_toda_a_historia()
    {
        var historico = new[] { (D1, S("Supino reto barra", 8, 60)), (D1.AddDays(3), S("Supino reto barra", 10, 55)) };

        // 62,5 x8 = 79,2 > 60 x8 = 76
        var r = Assert.Single(RecordePessoal.Detectar([S("Supino reto barra", 8, 62.5), S("Supino reto barra", 6, 62.5)], historico));
        Assert.Equal(8, r.Hoje.Repeticoes);
        Assert.Equal(D1, r.DiaAnterior);
        Assert.Equal("🏆 Recorde pessoal: Supino reto barra 62,5 kg x8, 1RM estimado 79,2 kg (antes 60 kg x8 em 30/11, 76 kg)",
            RecordePessoal.Texto(r));

        Assert.Empty(RecordePessoal.Detectar([S("Supino reto barra", 8, 60)], historico)); // igualou
        Assert.Empty(RecordePessoal.Detectar([S("Supino reto barra", 12, 50)], historico)); // 70 < 76
    }

    [Fact]
    public void Mais_repeticoes_com_a_mesma_carga_tambem_e_recorde()
    {
        Assert.Single(RecordePessoal.Detectar([S("Supino reto barra", 9, 60)], [(D1, S("Supino reto barra", 8, 60))]));
    }

    [Fact]
    public void Primeira_vez_e_sem_carga_nao_sao_recorde()
    {
        Assert.Empty(RecordePessoal.Detectar([S("Supino reto barra", 8, 60)], []));
        Assert.Empty(RecordePessoal.Detectar([S("Barra fixa", 12, null)], [(D1, S("Barra fixa", 8, null))]));
        Assert.Empty(RecordePessoal.Detectar([S("supino reto BARRA", 8, 50)], [(D1, S("Supino reto barra", 8, 60))]));
    }

    [Fact]
    public void Melhores_marcas_por_exercicio()
    {
        var m = RecordePessoal.Melhores([(D1, S("Supino reto barra", 8, 60)), (D1.AddDays(2), S("Supino reto barra", 5, 70)), (D1, S("Flexão", 20, null))]);
        var unica = Assert.Single(m);
        Assert.Equal(70, unica.Serie.CargaKg);
    }

    // ---- /treinei grava o recorde; /desfazer leva junto

    private sealed class IaFalsa(string json) : IAiEngine
    {
        public Task<RespostaIa> Executar(PedidoIa pedido, CancellationToken ct) =>
            Task.FromResult(new RespostaIa(json, null, 1, JsonDocument.Parse(json).RootElement));
    }

    private static string Json(double carga, int reps) => $$"""
        {"exercicios":[{"exercicio":"supino reto","nome_escrito":"Supino reto barra","codigo":"supino_reto_barra","grupo":"peito",
          "series":3,"repeticoes":{{reps}},"carga_kg":{{carga.ToString(System.Globalization.CultureInfo.InvariantCulture)}}}]}
        """;

    private async Task<string> Treinei(string json, DateOnly? dia = null)
    {
        var e = new MensagemEntrada { UpdateId = ++_update, ChatId = 1, Texto = "/treinei x", RecebidaEm = DateTime.UtcNow };
        _db.Entradas.Add(e);
        await _db.SaveChangesAsync();
        await new ComandoTreinei(new IaFalsa(json)).Executar(new ContextoMensagem(_db, e), "Supino reto barra", default);
        await _db.SaveChangesAsync();
        if (dia is { } d) // empurra a sessão para um dia anterior (histórico)
        {
            foreach (var s in _db.SessoesTreino) s.DiaLocal = d;
            await _db.SaveChangesAsync();
        }
        return (await _db.Saidas.OrderByDescending(s => s.Id).FirstAsync()).Texto;
    }

    [Fact]
    public async Task Treinei_avisa_e_grava_o_recorde_e_desfazer_apaga()
    {
        Assert.DoesNotContain("Recorde", await Treinei(Json(60, 8), D1));
        Assert.Empty(_db.Recordes);

        var texto = await Treinei(Json(62.5, 8));
        Assert.Contains("🏆 Recorde pessoal: Supino reto barra 62,5 kg x8", texto);
        var rec = await _db.Recordes.SingleAsync();
        Assert.Equal(62.5, rec.CargaKg);
        Assert.Equal(76, rec.UmRmAnteriorKg, 3);

        var registro = await _db.RegistrosTreinei.OrderByDescending(r => r.Id).FirstAsync();
        await Desfazer.Aplicar(_db, "treino", registro.Id, default);
        await _db.SaveChangesAsync();
        Assert.Empty(_db.Recordes);
    }

    [Fact]
    public async Task Comando_recordes_lista_as_melhores()
    {
        await Treinei(Json(60, 8), D1);
        var e = new MensagemEntrada { UpdateId = ++_update, ChatId = 1, Texto = "/recordes", RecebidaEm = DateTime.UtcNow };
        _db.Entradas.Add(e);
        await _db.SaveChangesAsync();
        await new ComandoRecordes().Executar(new ContextoMensagem(_db, e), "", default);
        await _db.SaveChangesAsync();
        Assert.Contains("• Supino reto barra: 60 kg x8 (76 kg) em 30/11", (await _db.Saidas.OrderByDescending(s => s.Id).FirstAsync()).Texto);
    }

    // ---- aceite das 20 frases: o arquivo e a comparação

    private static string Arquivo([System.Runtime.CompilerServices.CallerFilePath] string aqui = "") =>
        Path.Combine(Path.GetDirectoryName(aqui)!, "..", "treinei.json");

    [Fact]
    public void Arquivo_de_aceite_tem_20_frases_com_codigos_do_catalogo()
    {
        var casos = AceiteTreinei.Ler(File.ReadAllText(Arquivo()));
        Assert.Equal(20, casos.Count);
        var cat = CatalogoExercicios.Com();
        foreach (var c in casos)
        {
            Assert.True(c.Exercicios.Count + c.Boxe.Count > 0, c.Texto);
            foreach (var e in c.Exercicios)
                Assert.All([e.Codigo, .. e.Ou ?? []], codigo => Assert.NotNull(cat.Codigo(codigo)));
            Assert.All(c.Boxe, b => Assert.Contains(b.Foco, FocoBoxe.Todos.Select(f => f.Codigo)));
        }
    }

    private static TreinoInterpretado T(string nomeEscrito, string codigo, int series, int? reps, double? carga, params BoxeInterpretado[] boxe) => new()
    {
        Exercicios = [new ExercicioInterpretado { Exercicio = nomeEscrito, NomeEscrito = nomeEscrito, Codigo = codigo, Series = series, Repeticoes = reps, CargaKg = carga }],
        Boxe = [.. boxe],
    };

    [Fact]
    public void Comparacao_do_aceite()
    {
        var cat = CatalogoExercicios.Com();
        var caso = new CasoTreinei
        {
            Texto = "remada 4x10 50 e 3 rounds no saco de 3 min", Grava = false,
            Exercicios = [new ExercicioEsperado { Codigo = "remada_curvada_barra", Ou = ["remada_baixa_polia"], Series = 4, Repeticoes = 10, CargaKg = 50 }],
            Boxe = [new BoxeEsperado { Rounds = 3, MinutosPorRound = 3, Foco = "saco" }],
        };
        var saco = new BoxeInterpretado { Rounds = 3, MinutosPorRound = 3, Foco = "saco de pancada" };

        Assert.Empty(AceiteTreinei.Diferencas(caso, T("remada", "remada_baixa_polia", 4, 10, 50, saco), cat));
        Assert.Equal(["remada_baixa_polia: 4x10 100kg (esperado 4x10 50kg)"],
            AceiteTreinei.Diferencas(caso, T("remada", "remada_baixa_polia", 4, 10, 100, saco), cat));
        Assert.Contains("faltou remada_curvada_barra", AceiteTreinei.Diferencas(caso, T("supino", "supino_reto_barra", 4, 10, 50, saco), cat));
        Assert.Contains(AceiteTreinei.Diferencas(caso, T("remada", "remada_baixa_polia", 4, 10, 50), cat), d => d.StartsWith("boxe []"));
        Assert.Contains("gravaria direto (esperado pedir confirmação)",
            AceiteTreinei.Diferencas(caso, T("Remada baixa polia", "remada_baixa_polia", 4, 10, 50, saco), cat));
    }
}
