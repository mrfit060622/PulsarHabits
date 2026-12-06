using PulsarHabits.Dados;
using PulsarHabits.Treino;
using Xunit;

namespace PulsarHabits.Tests;

public class ResumoTreinoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 30);

    private static SerieTreino S(string ex, string grupo, int series, int? reps, double? kg) =>
        new() { Exercicio = ex, Grupo = grupo, Series = series, Repeticoes = reps, CargaKg = kg };

    private static SessaoTreino Sessao(DateOnly dia, int? boxe = null, params SerieTreino[] series) =>
        new() { DiaLocal = dia, BoxeRounds = boxe, Series = series.ToList() };

    [Fact]
    public void Soma_todos_os_registros_do_dia_por_grupo()
    {
        var d = ResumoTreino.Resumir(Hoje,
        [
            Sessao(Hoje, null, S("rosca scott", "biceps", 4, 10, 30)),
            Sessao(Hoje, 6, S("rosca martelo", "Biceps", 4, 10, 12), S("tríceps corda", "triceps", 3, 12, 20)),
        ]);

        Assert.Equal(3, d.Exercicios);
        Assert.Equal(11, d.Series);
        Assert.Equal(4 * 10 * 30 + 4 * 10 * 12 + 3 * 12 * 20, d.VolumeKg);
        Assert.Equal(6, d.BoxeRounds);
        var biceps = Assert.Single(d.Grupos, g => g.Grupo == "biceps"); // "Biceps" e "biceps" no mesmo grupo
        Assert.Equal(2, biceps.Exercicios);
        Assert.Equal(1680, biceps.VolumeKg);
    }

    [Fact]
    public void Sem_carga_ou_repeticao_o_volume_e_zero_mas_as_series_contam()
    {
        var d = ResumoTreino.Resumir(Hoje, [Sessao(Hoje, null, S("barra fixa", "costas", 3, 8, null), S("prancha", "core", 3, null, null))]);
        Assert.Equal(6, d.Series);
        Assert.Equal(0, d.VolumeKg);
    }

    [Fact]
    public void Compara_com_o_ultimo_treino_que_tem_grupos_em_comum_e_so_nesses_grupos()
    {
        var hoje = ResumoTreino.Resumir(Hoje, [Sessao(Hoje, null, S("rosca", "biceps", 4, 10, 30), S("supino", "peito", 4, 8, 60))]);
        var anteriores = new[]
        {
            ResumoTreino.Resumir(Hoje.AddDays(-1), [Sessao(Hoje.AddDays(-1), null, S("agachamento", "pernas", 5, 5, 100))]), // sem grupo em comum
            ResumoTreino.Resumir(Hoje.AddDays(-3), [Sessao(Hoje.AddDays(-3), null, S("rosca", "biceps", 3, 10, 25), S("remada", "costas", 4, 10, 50))]),
            ResumoTreino.Resumir(Hoje.AddDays(-7), [Sessao(Hoje.AddDays(-7), null, S("rosca", "biceps", 3, 10, 20))]),
        };

        var c = ResumoTreino.Comparar(hoje, anteriores);

        Assert.NotNull(c);
        Assert.Equal(Hoje.AddDays(-3), c.DiaAnterior);
        Assert.Equal(["biceps"], c.GruposEmComum);
        Assert.Equal(3, c.SeriesAntes);
        Assert.Equal(4, c.SeriesHoje);   // peito de hoje não entra
        Assert.Equal(750, c.VolumeAntes); // costas de antes não entra
        Assert.Equal(1200, c.VolumeHoje);
        Assert.Equal(60, c.VariacaoVolumePercentual);
    }

    [Fact]
    public void Sem_treino_anterior_dos_mesmos_grupos_nao_compara()
    {
        var hoje = ResumoTreino.Resumir(Hoje, [Sessao(Hoje, null, S("rosca", "biceps", 4, 10, 30))]);
        Assert.Null(ResumoTreino.Comparar(hoje, []));
        Assert.Contains("Primeiro treino com esses grupos", ResumoTreino.Texto(hoje, null));
    }

    [Fact]
    public void Ignora_o_proprio_dia_e_dias_futuros_na_lista()
    {
        var hoje = ResumoTreino.Resumir(Hoje, [Sessao(Hoje, null, S("rosca", "biceps", 4, 10, 30))]);
        Assert.Null(ResumoTreino.Comparar(hoje, [hoje]));
    }

    [Fact]
    public void Texto_mostra_total_do_dia_e_comparacao()
    {
        var hoje = ResumoTreino.Resumir(Hoje, [Sessao(Hoje, null, S("rosca", "biceps", 4, 10, 30))]);
        var antes = ResumoTreino.Resumir(Hoje.AddDays(-2), [Sessao(Hoje.AddDays(-2), null, S("rosca", "biceps", 4, 10, 25))]);

        var texto = ResumoTreino.Texto(hoje, ResumoTreino.Comparar(hoje, [antes]));

        Assert.Contains("Treino de 30/11: 1 exercício(s), 4 séries.", texto);
        Assert.Contains("• rosca: 4x10 · 30 kg", texto);      // carga informada, não volume
        Assert.DoesNotContain("volume", texto);
        Assert.DoesNotContain("1.200", texto);
        Assert.Contains("Comparado com 28/11 (biceps): séries 4 → 4.", texto);
    }
}
