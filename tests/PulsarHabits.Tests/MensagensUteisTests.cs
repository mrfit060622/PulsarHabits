using PulsarHabits.Rotinas;
using PulsarHabits.Treino;
using Xunit;

namespace PulsarHabits.Tests;

public class ProgressaoTests
{
    private static readonly DateOnly Hoje = new(2026, 12, 7);

    private static ResumoDia Dia(DateOnly dia, params ItemDia[] itens) =>
        new(dia, [new GrupoDia("biceps", itens.Length, itens.Sum(i => i.Series), 0, itens)], 0);

    [Fact]
    public void Epley_estima_a_forca_maxima()
    {
        Assert.Equal(40, Progressao.Epley(30, 10), 3);   // 30 × (1 + 10/30)
        Assert.Equal(100, Progressao.Epley(100, 1));     // 1 repetição = a própria carga
    }

    [Fact]
    public void Compara_com_a_ultima_vez_do_mesmo_exercicio_mesmo_em_dia_mais_antigo()
    {
        var antes = new[]
        {
            Dia(Hoje.AddDays(-7), new ItemDia("Rosca Scott máquina", 4, 10, 30), new ItemDia("Rosca martelo", 4, 10, 24)),
            Dia(Hoje.AddDays(-3), new ItemDia("Rosca martelo", 4, 10, 24)),
        };
        var hoje = Dia(Hoje,
            new ItemDia("Rosca Scott máquina", 4, 10, 32.5),  // mais carga
            new ItemDia("rosca martelo", 4, 10, 24),          // igual (nome com outra caixa)
            new ItemDia("Rosca direta barra", 3, 8, 20),      // nunca feito
            new ItemDia("Rosca concentrada", 3, null, null)); // sem carga: fora

        var p = Progressao.Calcular(hoje, antes);

        Assert.Equal(3, p.Count);
        var scott = p.Single(x => x.Exercicio == "Rosca Scott máquina");
        Assert.Equal(Tendencia.Subiu, scott.Tendencia);
        Assert.Equal(Hoje.AddDays(-7), scott.DiaAntes);
        var martelo = p.Single(x => x.Exercicio == "rosca martelo");
        Assert.Equal(Tendencia.Igual, martelo.Tendencia);
        Assert.Equal(Hoje.AddDays(-3), martelo.DiaAntes);  // a vez mais recente
        Assert.Equal(Tendencia.Novo, p.Single(x => x.Exercicio == "Rosca direta barra").Tendencia);
    }

    [Fact]
    public void Mais_repeticoes_com_a_mesma_carga_conta_como_subida_e_menos_como_queda()
    {
        var antes = new[] { Dia(Hoje.AddDays(-2), new ItemDia("Supino reto barra", 3, 8, 60)) };
        Assert.Equal(Tendencia.Subiu, Progressao.Calcular(Dia(Hoje, new ItemDia("Supino reto barra", 3, 10, 60)), antes).Single().Tendencia);
        Assert.Equal(Tendencia.Caiu, Progressao.Calcular(Dia(Hoje, new ItemDia("Supino reto barra", 3, 6, 60)), antes).Single().Tendencia);
    }

    [Fact]
    public void Usa_a_melhor_serie_do_dia()
    {
        var antes = new[] { Dia(Hoje.AddDays(-2), new ItemDia("Supino reto barra", 3, 8, 60)) };
        var hoje = Dia(Hoje, new ItemDia("Supino reto barra", 1, 8, 50), new ItemDia("Supino reto barra", 2, 8, 62.5));
        var p = Progressao.Calcular(hoje, antes).Single();
        Assert.Equal(62.5, p.Hoje.CargaKg);
        Assert.Equal(Tendencia.Subiu, p.Tendencia);
    }

    [Fact]
    public void Texto_mostra_carga_informada_e_placar()
    {
        var antes = new[] { Dia(Hoje.AddDays(-7), new ItemDia("Rosca Scott máquina", 4, 10, 30), new ItemDia("Rosca martelo", 4, 10, 24)) };
        var hoje = Dia(Hoje, new ItemDia("Rosca Scott máquina", 4, 10, 32.5), new ItemDia("Rosca martelo", 4, 10, 24), new ItemDia("Rosca direta barra", 3, 8, 20));

        var t = Progressao.Texto(Progressao.Calcular(hoje, antes))!;

        Assert.Contains("↑ Rosca Scott máquina: 30 kg x10 → 32,5 kg x10 (30/11)", t);
        Assert.Contains("= Rosca martelo: 24 kg x10", t);
        Assert.Contains("Placar: 1 ↑ · 1 = · 0 ↓", t);
        Assert.Contains("Primeira vez com carga (base para a próxima): Rosca direta barra.", t);
    }

    [Fact]
    public void Sem_exercicio_com_carga_nao_ha_texto() =>
        Assert.Null(Progressao.Texto(Progressao.Calcular(Dia(Hoje, new ItemDia("Prancha", 3, null, null)), [])));
}

public class ResumoNoiteTests
{
    private static readonly DateOnly Segunda = new(2026, 12, 7);

    private static DadosResumoNoite Dados(
        DateOnly? dia = null, double kcal = 1800, double prot = 150, int refeicoes = 3,
        ResumoDia? treino = null, bool diaDeTreino = true, double? media = 94.6, double? mediaAntes = 95.0,
        int sequencia = 4, params string[] alertas) =>
        new(dia ?? Segunda, kcal, prot, refeicoes, 2320, 171, treino, diaDeTreino, media, mediaAntes, sequencia, alertas);

    [Fact]
    public void Dia_completo_mostra_comida_treino_peso_e_sequencia()
    {
        var treino = new ResumoDia(Segunda, [new GrupoDia("peito", 2, 7, 0, [new ItemDia("Supino reto barra", 4, 8, 60), new ItemDia("Crucifixo halteres", 3, 12, 28)])], 6);
        var t = ResumoNoite.Texto(Dados(treino: treino, prot: 165));

        Assert.StartsWith("Resumo de 07/12", t);
        Assert.Contains("Comida (3 refeição(ões)): 1800 kcal de 2320 · 165 g de proteína de 171 g.", t);
        Assert.DoesNotContain("Faltam", t); // faltam 6 g: dentro do erro da estimativa
        Assert.Contains("Treino: 2 exercício(s), 7 séries (peito), boxe 6 rounds.", t);
        Assert.Contains("Peso (média de 7 dias): 94,6 kg (-0,4 kg na semana).", t);
        Assert.Contains("Sequência: 4 dias seguidos registrando.", t);
        Assert.DoesNotContain("\r", t);
    }

    [Fact]
    public void Sem_refeicao_e_sem_treino_em_dia_de_treino()
    {
        var t = ResumoNoite.Texto(Dados(kcal: 0, prot: 0, refeicoes: 0, sequencia: 0, media: null, mediaAntes: null));
        Assert.Contains("Comida: nada registrado hoje", t);
        Assert.Contains("Treino: nada registrado (era dia de treino).", t);
        Assert.Contains("Peso: nenhum registro nos últimos 7 dias", t);
        Assert.Contains("a sequência zerou", t);
    }

    [Fact]
    public void Dia_de_descanso_alertas_e_sexta()
    {
        var sexta = new DateOnly(2026, 12, 11);
        var t = ResumoNoite.Texto(Dados(dia: sexta, diaDeTreino: false, alertas: ["Proteína baixa há 3 dias."]));
        Assert.Contains("Treino: descanso.", t);
        Assert.Contains("Pontos de atenção:\n• Proteína baixa há 3 dias.", t);
        Assert.EndsWith("Amanhã é sábado: pesagem em jejum ao acordar (o botão vem no bom-dia).", t);
    }

    [Fact]
    public void Avisa_quando_passa_mais_de_10_por_cento_da_meta()
    {
        Assert.Contains("Passou 380 kcal da meta", ResumoNoite.Texto(Dados(kcal: 2700)));
        Assert.DoesNotContain("Passou", ResumoNoite.Texto(Dados(kcal: 2500)));
    }

    [Theory]
    [InlineData(10, null)]
    [InlineData(60, "Faltam 60 g de proteína. Para fechar: ≈ 190 g de frango grelhado, ou 2,5 dose(s) de whey.")]
    [InlineData(30, "Faltam 30 g de proteína. Para fechar: ≈ 100 g de frango grelhado, ou 1 dose(s) de whey, ou 5 ovos.")]
    public void Sugestao_de_proteina(double falta, string? esperado) =>
        Assert.Equal(esperado, ResumoNoite.SugestaoProteina(falta));

    [Fact]
    public void Falta_grande_orienta_para_amanha() =>
        Assert.Contains("não dá para fechar só no jantar", ResumoNoite.SugestaoProteina(120));

    [Fact]
    public void Sequencia_conta_de_hoje_para_tras_e_para_no_primeiro_buraco()
    {
        DateOnly D(int n) => Segunda.AddDays(-n);
        Assert.Equal(3, ResumoNoite.Sequencia([D(0), D(1), D(1), D(2), D(4)], Segunda));
        Assert.Equal(0, ResumoNoite.Sequencia([D(1), D(2)], Segunda));
    }
}

public class BomDiaContextoTests
{
    [Fact]
    public void Cita_o_ultimo_treino_em_dia_de_treino()
    {
        var ultimo = BomDia.DescreverTreino(new ResumoDia(new DateOnly(2026, 11, 30),
            [new GrupoDia("biceps", 1, 4, 0, []), new GrupoDia("triceps", 1, 4, 0, [])], 6));
        Assert.Equal("30/11 (biceps, triceps, boxe)", ultimo);

        var t = BomDia.Texto(DayOfWeek.Monday, true, true, false, true, ultimo)!;
        Assert.Contains("Último treino: 30/11 (biceps, triceps, boxe).", t);
        Assert.Null(BomDia.Texto(DayOfWeek.Monday, true, true, true, true, ultimo)); // já treinou e pesou
    }
}
