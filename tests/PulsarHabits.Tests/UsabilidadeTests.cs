using PulsarHabits.Corpo;
using PulsarHabits.Dados;
using PulsarHabits.Nutricao;
using PulsarHabits.Rotinas;
using PulsarHabits.Telegram;
using PulsarHabits.Treino;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace PulsarHabits.Tests;

public class TextoTelegramTests
{
    [Fact]
    public void Remove_markdown_e_quebra_de_linha_do_windows()
    {
        var bruto = "Olá! **Registrar refeição**: use `/comi arroz`\r\n- foto do prato\r\n* /hoje\r\n## Dica\r\nSupino 4x10 30kg, -0,5 kg na semana";
        Assert.Equal("Olá! Registrar refeição: use /comi arroz\n• foto do prato\n• /hoje\nDica\nSupino 4x10 30kg, -0,5 kg na semana",
            TextoTelegram.Limpar(bruto));
    }

    [Fact]
    public void Saida_sempre_grava_texto_limpo()
    {
        using var db = new AppDbContext(new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<AppDbContext>().UseSqlite("DataSource=:memory:").Options);
        var m = Saida.Enfileirar(db, 1, "Linha 1\r\nLinha **2**");
        Assert.Equal("Linha 1\nLinha 2", m.Texto);
    }
}

public class TecladoTests
{
    [Theory]
    [InlineData("📷 Refeição", "/refeicao")]
    [InlineData("⚖️ Peso", "/peso")]
    [InlineData("🏋️ Treino", "/treino")]
    [InlineData("📊 Hoje", "/hoje")]
    [InlineData("peso", "/peso")]
    [InlineData("  HOJE ", "/hoje")]
    [InlineData("peso 94,5", null)]           // registro, não botão
    [InlineData("hoje treinei pesado", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Botao_vira_comando(string? texto, string? esperado) =>
        Assert.Equal(esperado, Teclado.Comando(texto));

    [Fact]
    public void Todo_botao_do_teclado_tem_comando() =>
        Assert.All(Teclado.Linhas.SelectMany(l => l), b => Assert.NotNull(Teclado.Comando(b)));

    [Theory]
    [InlineData("peso 94,3", true)]
    [InlineData("Peso: 94.3", true)]
    [InlineData("cintura 107", true)]
    [InlineData("peso está subindo?", false)]  // pergunta vai para a conversa
    public void Peso_e_cintura_sem_barra_so_com_numero(string texto, bool esperado) =>
        Assert.Equal(esperado, Roteador.EhRegistroSemBarra(texto));
}

public class BotoesPesoTests
{
    [Fact]
    public void Nove_valores_em_volta_do_ultimo_em_tres_linhas()
    {
        var linhas = BotoesPeso.Botoes(94.6);

        Assert.Equal(3, linhas.Count);
        Assert.All(linhas, l => Assert.Equal(3, l.Count));
        var todos = linhas.SelectMany(l => l).ToList();
        Assert.Equal(["93,8", "94,0", "94,2", "94,4", "94,6", "94,8", "95,0", "95,2", "95,4"], todos.Select(b => b.Text));
        Assert.Equal("peso:94.6", todos[4].CallbackData); // ponto: independe da cultura
    }

    [Fact]
    public void Sem_peso_anterior_explica_o_comando()
    {
        Assert.StartsWith("Use: /peso", BotoesPeso.Pergunta(null));
        Assert.Contains("94,6 kg", BotoesPeso.Pergunta(94.6));
    }
}

public class RepetirRefeicaoTests
{
    private static Refeicao R(long id, int dia, string tipo, params string[] alimentos) => new()
    {
        Id = id,
        DiaLocal = new DateOnly(2026, 12, dia),
        RegistradaEm = new DateTime(2026, 12, dia, 15, 0, 0),
        Tipo = tipo,
        Status = StatusRefeicao.Confirmada,
        Confianca = "media",
        Itens = alimentos.Select(a => new ItemRefeicao
        {
            Alimento = a, GramasMin = 100, GramasMax = 150, KcalMin = 200, KcalMax = 300, ProteinaG = 20,
        }).ToList(),
    };

    [Fact]
    public void Opcoes_mais_recentes_sem_repetir_a_mesma_combinacao()
    {
        var opcoes = RepetirRefeicao.Opcoes([
            R(1, 1, "almoco", "arroz", "feijão", "frango"),
            R(2, 2, "almoco", "Frango", "Arroz", "feijao"),  // mesma combinação, mais recente
            R(3, 2, "cafe", "ovos", "pão"),
            R(4, 3, "jantar"),                                // sem itens: fora
        ]);

        Assert.Equal([3L, 2L], opcoes.Select(o => o.Id).OrderByDescending(x => x));
    }

    [Fact]
    public void No_maximo_cinco_opcoes() =>
        Assert.Equal(5, RepetirRefeicao.Opcoes(Enumerable.Range(1, 9).Select(i => R(i, i, "almoco", "item " + i))).Count);

    [Fact]
    public void Rotulo_curto_com_tipo_dia_e_calorias()
    {
        Assert.Equal("Almoço 01/12: arroz, feijão · 500 kcal", RepetirRefeicao.Rotulo(R(1, 1, "almoco", "arroz", "feijão")));

        var longo = RepetirRefeicao.Rotulo(R(1, 1, "almoco", "arroz branco", "feijão carioca", "frango grelhado", "salada de folhas", "farofa"));
        Assert.True(longo.Length <= 60, longo);
        Assert.Contains("…", longo);
        Assert.EndsWith("kcal", longo);
    }

    [Fact]
    public void Copia_vira_rascunho_de_hoje_com_o_tipo_do_horario()
    {
        var origem = R(7, 1, "almoco", "arroz", "frango");
        var copia = RepetirRefeicao.Copiar(origem, new DateTime(2026, 12, 2, 20, 0, 0), DateTime.UtcNow, 99);

        Assert.Equal(StatusRefeicao.Rascunho, copia.Status);   // só conta depois do Confirmar
        Assert.Equal(new DateOnly(2026, 12, 2), copia.DiaLocal);
        Assert.Equal("jantar", copia.Tipo);
        Assert.Equal("repetida", copia.Origem);
        Assert.Equal(origem.KcalMedia, copia.KcalMedia);
        Assert.NotSame(origem.Itens[0], copia.Itens[0]);       // itens novos, não os da refeição original
    }
}

public class BomDiaTests
{
    [Fact]
    public void Dia_de_treino_sem_peso_fala_dos_dois()
    {
        var t = BomDia.Texto(DayOfWeek.Monday, true, diaDeTreino: true, treinou: false, pesou: false)!;
        Assert.StartsWith("Bom dia.", t);
        Assert.Contains("Treino às 6h", t);
        Assert.Contains("Peso em jejum", t);
    }

    [Fact]
    public void Ja_pesou_e_nao_e_dia_de_treino_nao_manda_nada() =>
        Assert.Null(BomDia.Texto(DayOfWeek.Saturday, true, diaDeTreino: false, treinou: false, pesou: true));

    [Fact]
    public void Sabado_destaca_a_pesagem_e_atrasado_pergunta_se_treinou()
    {
        Assert.Contains("Sábado é o dia de pesagem", BomDia.Texto(DayOfWeek.Saturday, true, false, false, false));
        var atrasado = BomDia.Texto(DayOfWeek.Tuesday, false, true, false, true)!;
        Assert.StartsWith("Treinou hoje?", atrasado);
    }

    [Theory]
    [InlineData(DayOfWeek.Friday, true)]
    [InlineData(DayOfWeek.Monday, false)]
    [InlineData(DayOfWeek.Saturday, false)]
    public void Resumo_da_noite_so_lembra_o_sabado_na_sexta(DayOfWeek dia, bool lembra) =>
        Assert.Equal(lembra, BomDia.LinhaAmanha(dia) is not null);
}

public class RepetirTreinoTests
{
    [Fact]
    public void Dia_vira_comando_treinei_pronto_para_copiar()
    {
        var dia = new ResumoDia(new DateOnly(2026, 11, 30),
        [
            new GrupoDia("biceps", 2, 8, 0, [new ItemDia("Rosca Scott máquina", 4, 10, 30), new ItemDia("Rosca martelo", 4, 10, 22.5)]),
            new GrupoDia("core", 1, 3, 0, [new ItemDia("Prancha", 3, null, null)]),
        ], BoxeRounds: 6);

        Assert.Equal("treinei Rosca Scott máquina 4x10 30kg, Rosca martelo 4x10 22,5kg, Prancha 3 séries, boxe 6 rounds",
            ResumoTreino.ComandoParaRepetir(dia));
    }
}
