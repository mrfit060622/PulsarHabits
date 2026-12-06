using PulsarHabits.Rotinas;
using Xunit;

namespace PulsarHabits.Tests;

/// <summary>C1.12: retenção 7 diários + 4 semanais, criptografia e teste de restauração.</summary>
public sealed class BackupTests
{
    private static string Nome(DateOnly d, string ext = "7z", string hora = "0230") => $"sistema-{d:yyyyMMdd}-{hora}.{ext}";

    [Fact]
    public void Retencao_fica_com_7_diarios_e_4_semanais()
    {
        var hoje = new DateOnly(2026, 12, 31); // quinta
        var nomes = Enumerable.Range(0, 60).Select(i => Nome(hoje.AddDays(-i))).ToList();

        var apagar = Backup.ParaApagar(nomes);
        var ficam = nomes.Except(apagar).ToList();

        Assert.Equal(11, ficam.Count);
        Assert.All(Enumerable.Range(0, 7), i => Assert.Contains(Nome(hoje.AddDays(-i)), ficam)); // 25 a 31/12
        // semanais: o mais novo de cada semana anterior (domingos 20, 13, 06/12 e 29/11)
        Assert.Contains(Nome(new DateOnly(2026, 12, 24)), ficam); // resto da semana de 21–27/12
        Assert.Contains(Nome(new DateOnly(2026, 12, 20)), ficam);
        Assert.Contains(Nome(new DateOnly(2026, 12, 13)), ficam);
        Assert.Contains(Nome(new DateOnly(2026, 12, 6)), ficam);
        Assert.DoesNotContain(Nome(new DateOnly(2026, 11, 29)), ficam);
    }

    [Fact]
    public void Retencao_no_mesmo_dia_fica_o_mais_novo_e_nao_toca_em_outros_arquivos()
    {
        var d = new DateOnly(2026, 12, 6);
        var nomes = new[] { Nome(d, "dump", "0230"), Nome(d, "7z", "1100"), "sistema-20261129-2037.db", "leia-me.txt", "sistema-x.7z.parcial" };
        Assert.Equal([Nome(d, "dump", "0230")], Backup.ParaApagar(nomes));
    }

    [Fact]
    public void Poucos_backups_nao_apaga_nada()
    {
        var hoje = new DateOnly(2026, 12, 6);
        Assert.Empty(Backup.ParaApagar(Enumerable.Range(0, 5).Select(i => Nome(hoje.AddDays(-i)))));
    }

    [Theory]
    [InlineData(true, true, null)]
    [InlineData(false, true, "falta instalar o 7-Zip")]
    [InlineData(true, false, "falta cadastrar a senha do backup no Gerenciador de Credenciais")]
    [InlineData(false, false, "falta instalar o 7-Zip e cadastrar a senha do backup")]
    public void Diz_o_que_falta_para_criptografar(bool sevenZip, bool senha, string? esperado) =>
        Assert.Equal(esperado, Backup.FaltaParaCriptografar(sevenZip, senha));

    // ------------------------------------------------------------ teste de restauração
    private static Dictionary<string, long> T(params (string, long)[] t) => t.ToDictionary(x => x.Item1, x => x.Item2);

    [Fact]
    public void Restauracao_ok_com_poucas_linhas_novas_desde_o_backup()
    {
        var (ok, texto) = TesteRestauracao.Comparar(T(("core.a", 100), ("core.b", 10)), T(("core.a", 95), ("core.b", 10)));
        Assert.True(ok);
        Assert.Equal("2 tabelas, 105 linhas (banco atual: 110)", texto);
    }

    [Fact]
    public void Restauracao_falha_com_tabela_faltando_vazia_ou_muito_diferente()
    {
        var (ok1, t1) = TesteRestauracao.Comparar(T(("core.a", 1), ("treino.x", 1)), T(("core.a", 1)));
        Assert.False(ok1);
        Assert.Contains("faltam no backup: treino.x", t1);

        Assert.False(TesteRestauracao.Comparar(T(("core.a", 50)), T(("core.a", 0))).Ok);
        Assert.False(TesteRestauracao.Comparar(T(("core.a", 100)), T(("core.a", 50))).Ok);
    }

    [Fact]
    public void Teste_roda_uma_vez_a_cada_30_dias()
    {
        var agora = new DateTime(2026, 12, 7, 5, 30, 0, DateTimeKind.Utc);
        Assert.True(TesteRestauracao.Vencido(null, agora));
        Assert.False(TesteRestauracao.Vencido(agora.AddDays(-29), agora));
        Assert.True(TesteRestauracao.Vencido(agora.AddDays(-30), agora));
    }
}
