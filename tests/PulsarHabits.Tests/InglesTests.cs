using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PulsarHabits.Dados;
using PulsarHabits.Ingles;
using PulsarHabits.Rotinas;
using PulsarHabits.Telegram;
using Xunit;

namespace PulsarHabits.Tests;

public class LeitnerTests
{
    private static readonly DateOnly Hoje = new(2026, 12, 7);

    [Theory]
    [InlineData(1, true, 2, 2)]
    [InlineData(2, true, 3, 4)]
    [InlineData(4, true, 5, 16)]
    [InlineData(5, true, 5, 16)]   // teto na caixa 5
    [InlineData(4, false, 1, 1)]   // errou: volta para a 1
    [InlineData(0, true, 2, 2)]    // caixa inválida tratada como 1
    public void Acertou_sobe_errou_volta_para_a_primeira(int caixa, bool acertou, int caixaNova, int dias)
    {
        var (c, proxima) = Leitner.Responder(caixa, acertou, Hoje);
        Assert.Equal(caixaNova, c);
        Assert.Equal(Hoje.AddDays(dias), proxima);
    }

    [Fact]
    public void Cartao_novo_volta_amanha() => Assert.Equal(Hoje.AddDays(1), Leitner.PrimeiraRevisao(Hoje));
}

public class NivelInglesTests
{
    [Theory]
    [InlineData("B1", new[] { 9, 9, 8, 9, 9 }, "B2")]  // média 8,8: sobe
    [InlineData("B1", new[] { 9, 9, 9, 9 }, "B1")]     // só 4 notas: ainda não decide
    [InlineData("B1", new[] { 5, 4, 6, 5, 5 }, "A2")]  // média 5: desce
    [InlineData("B1", new[] { 7, 8, 6, 7, 8 }, "B1")]  // no meio: mantém
    [InlineData("C1", new[] { 10, 10, 10, 10, 10 }, "C1")] // teto
    [InlineData("A2", new[] { 2, 3, 2, 3, 2 }, "A2")]  // piso
    [InlineData("b2", new[] { 9, 9, 9, 9, 9, 1, 1 }, "C1")] // só as 5 mais recentes contam
    public void Ajusta_pela_media_das_5_ultimas_notas_do_nivel(string nivel, int[] notas, string esperado) =>
        Assert.Equal(esperado, NivelIngles.Ajustar(nivel, notas));

    [Fact]
    public void Nivel_desconhecido_vira_B1() => Assert.Equal("B1", NivelIngles.Normalizar("intermediário"));
}

public class ProgressoInglesTests
{
    private static readonly DateOnly Hoje = new(2026, 12, 7);
    private static DateOnly D(int n) => Hoje.AddDays(-n);

    [Fact]
    public void Sequencia_nao_zera_antes_do_dia_acabar()
    {
        Assert.Equal(3, ProgressoInglesTests.Seq([D(0), D(1), D(2)]));
        Assert.Equal(2, ProgressoInglesTests.Seq([D(1), D(2)]));       // hoje ainda pendente: conta até ontem
        Assert.Equal(0, ProgressoInglesTests.Seq([D(2), D(3)]));       // ontem falhou
    }

    private static int Seq(DateOnly[] dias) => ProgressoIngles.Sequencia(dias, Hoje);

    [Fact]
    public void Semana_conta_os_7_dias_ate_hoje() =>
        Assert.Equal(3, ProgressoIngles.NaSemana([D(0), D(3), D(6), D(7), D(6)], Hoje));

    [Theory]
    [InlineData(32, 32)]
    [InlineData(90, 90)]
    [InlineData(91, null)]   // respondeu em outro momento: não mede
    [InlineData(0, null)]
    public void Minutos_medidos_entre_envio_e_correcao(int minutos, int? esperado)
    {
        var envio = new DateTime(2026, 12, 7, 23, 0, 0, DateTimeKind.Utc);
        Assert.Equal(esperado, ProgressoIngles.Minutos(envio, envio.AddMinutes(minutos)));
    }

    [Fact]
    public void Linha_do_resumo_da_noite()
    {
        Assert.Equal("Inglês: feito (32 min) · sequência 4 · semana 4/6.", ProgressoIngles.LinhaResumo(true, 32, 4, 4));
        Assert.Equal("Inglês: lição de hoje pendente (/ingles) · sequência 3 · semana 3/6.", ProgressoIngles.LinhaResumo(false, null, 3, 3));
    }
}

public class RotinaInglesTests
{
    [Fact]
    public void Lembrete_as_20h_todos_os_dias_e_atrasado_ate_23h()
    {
        var r = PoliticaRotinas.Ingles(null);
        Assert.Equal(new TimeOnly(20, 0), r.Horario);
        Assert.Equal(PoliticaRotinas.Decisao.Executar, PoliticaRotinas.Decidir(r, new DateTime(2026, 12, 13, 20, 5, 0), false)); // domingo
        Assert.Equal(PoliticaRotinas.Decisao.Atrasada, PoliticaRotinas.Decidir(r, new DateTime(2026, 12, 14, 22, 0, 0), false));
        Assert.Equal(PoliticaRotinas.Decisao.Pular, PoliticaRotinas.Decidir(r, new DateTime(2026, 12, 14, 23, 30, 0), false));
        Assert.Equal(PoliticaRotinas.Decisao.Esperar, PoliticaRotinas.Decidir(r, new DateTime(2026, 12, 14, 19, 0, 0), false));
    }

    [Fact]
    public void Horario_perto_da_meia_noite_nao_da_a_volta()
    {
        var r = PoliticaRotinas.Ingles(new TimeOnly(23, 30));
        Assert.Equal(PoliticaRotinas.Decisao.Executar, PoliticaRotinas.Decidir(r, new DateTime(2026, 12, 14, 23, 45, 0), false));
    }

    [Fact]
    public void Inglês_no_resumo_da_noite()
    {
        var d = new DadosResumoNoite(new DateOnly(2026, 12, 7), 0, 0, 0, null, null, null, false, null, null, 1, [],
            "Inglês: feito (30 min) · sequência 1 · semana 1/6.");
        Assert.Contains("Inglês: feito (30 min)", ResumoNoite.Texto(d));
    }

    [Theory]
    [InlineData("🇬🇧 Inglês", "/ingles")]
    [InlineData("ingles", "/ingles")]
    public void Botao_do_teclado(string texto, string comando) => Assert.Equal(comando, Teclado.Comando(texto));
}

public sealed class InglesBancoTests : IDisposable
{
    private readonly SqliteConnection _conexao = new("DataSource=:memory:");
    private readonly AppDbContext _db;

    public InglesBancoTests()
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

    [Fact]
    public async Task Cartoes_da_licao_e_dos_erros_sem_repetir_frente()
    {
        var dia = new DateOnly(2026, 12, 7);
        _db.CartoesIngles.Add(new CartaoIngles { Frente = "Roll back", Verso = "reverter", ProximaRevisao = dia, CriadoEm = DateTime.UtcNow });
        var licao = new LicaoIngles { DiaLocal = dia, Tema = "Rollback", ConteudoJson = "{}", EnviadaEm = DateTime.UtcNow };
        _db.LicoesIngles.Add(licao);
        await _db.SaveChangesAsync();

        var n = await InglesService.CriarCartoes(_db, licao,
            [
                new TermoIngles { Termo = "roll back.", Significado = "reverter" },          // já existe (caixa e ponto não importam)
                new TermoIngles { Termo = "error rate", Significado = "taxa de erro", Exemplo = "The error rate spiked." },
                new TermoIngles { Termo = "hotfix", Significado = "" },                     // sem significado: ignora
            ],
            [
                new TermoIngles { Termo = "we rolled back yesterday", Significado = "simple past" },
                new TermoIngles { Termo = "a", Significado = "1" }, new TermoIngles { Termo = "b", Significado = "2" },
                new TermoIngles { Termo = "c", Significado = "3" },                         // só os 3 primeiros erros
            ], default);
        await _db.SaveChangesAsync();

        Assert.Equal(4, n);
        var novos = await _db.CartoesIngles.Where(c => c.LicaoId == licao.Id).ToListAsync();
        Assert.All(novos, c => Assert.Equal(dia.AddDays(1), c.ProximaRevisao));
        Assert.Equal(["error rate"], novos.Where(c => c.Origem == "vocabulario").Select(c => c.Frente));
        Assert.Equal(3, novos.Count(c => c.Origem == "erro"));
    }

    [Fact]
    public void Texto_da_licao_tem_as_quatro_partes()
    {
        var t = InglesService.TextoLicao(new DateOnly(2026, 12, 7), "B1", new LicaoGerada
        {
            Tema = "Rollback",
            Vocabulario = [new TermoIngles { Termo = "roll back", Significado = "reverter", Exemplo = "We rolled back." }],
            Leitura = "Text.",
            Perguntas = ["Why?", "When?", "Who?"],
            Escrita = "Describe a rollback.",
            Dica = "simple past",
        });
        Assert.StartsWith("Inglês 07/12 · nível B1 · Rollback", t);
        Assert.Contains("1) Vocabulário", t);
        Assert.Contains("Q3. Who?", t);
        Assert.Contains("3) Escrita", t);
        Assert.Contains("revisão dos cartões", t);
    }

    [Fact]
    public void Texto_da_correcao_com_nota_ajustes_e_nivel_novo()
    {
        var t = InglesService.TextoCorrecao(new CorrecaoIngles
        {
            Nota = 12,
            Correcoes = [new ItemCorrecao { Original = "we have rolled back yesterday", Corrigido = "we rolled back yesterday", Explicacao = "simple past" }],
            TextoCorrigido = "We rolled back yesterday.",
        }, 28, 6, "B2");
        Assert.StartsWith("Correção · nota 10/10 · 28 min", t);  // nota limitada a 10
        Assert.Contains("• \"we have rolled back yesterday\" → \"we rolled back yesterday\" (simple past)", t);
        Assert.Contains("6 cartão(ões) novo(s)", t);
        Assert.EndsWith("Nível ajustado para B2 pela média das últimas notas.", t);
    }
}
