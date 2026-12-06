using PulsarHabits.Alertas;
using PulsarHabits.Corpo;
using PulsarHabits.IA;
using PulsarHabits.Rotinas;
using PulsarHabits.Telegram;
using Xunit;

namespace PulsarHabits.Tests;

public class CalculadoraMetasTests
{
    [Fact]
    public void Deficit_de_20_por_cento_sobre_o_gasto()
    {
        // TMB = 10*95 + 6.25*178 - 5*33 + 5 = 1902.5 ; gasto (4 dias) = 1902.5*1.55 = 2948.9 ; déficit = 2359
        var m = CalculadoraMetas.Calcular(95, 178, 33, 4);
        Assert.Equal(1902, m.Tmb); // Math.Round arredonda 1902,5 para o par
        Assert.Equal(2949, m.Gasto);
        Assert.Equal(2360, m.MetaKcal);
        Assert.Equal(171, m.MetaProteinaG);
        Assert.False(m.NoPiso);
    }

    [Fact]
    public void Nunca_abaixo_da_taxa_basal()
    {
        var m = CalculadoraMetas.Calcular(60, 160, 30, 0); // sedentário: déficit ficaria abaixo da TMB
        Assert.True(m.NoPiso);
        Assert.True(m.MetaKcal >= m.Tmb - 5);
    }

    [Fact]
    public void Rejeita_valores_absurdos() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => CalculadoraMetas.Calcular(95, 17.8, 33, 4));
}

public class PesoTests
{
    private static readonly DateOnly D = new(2026, 12, 15);

    [Fact]
    public void Media_de_7_dias_inclusive()
    {
        var r = new[] { (D.AddDays(-7), 100.0), (D.AddDays(-6), 94.0), (D, 96.0) };
        Assert.Equal(95.0, Peso.Media7Dias(r, D));
    }

    [Fact]
    public void Media_usa_so_a_ultima_pesagem_de_cada_dia()
    {
        // 29/11 real: 95,0 e depois 94,55 no mesmo dia → vale 94,55
        var r = new[] { (D.AddDays(-1), 95.0), (D.AddDays(-1), 94.55), (D, 94.0), (D, 94.0), (D, 94.0) };
        Assert.Equal(94.28, Peso.Media7Dias(r, D)); // (94,55 + 94,0) / 2, não a média das 5 pesagens
    }

    [Fact]
    public void Ritmo_semanal_em_percentual()
    {
        var r = new[] { (D.AddDays(-7), 100.0), (D, 99.0) };
        Assert.Equal(-1.0, Peso.RitmoSemanalPercentual(r, D));
    }

    [Fact]
    public void Ritmo_nulo_sem_semana_anterior() =>
        Assert.Null(Peso.RitmoSemanalPercentual(new[] { (D, 99.0) }, D));
}

public class RegrasTests
{
    private static DadosAvaliacao Dados(
        DateTime agora,
        bool treinou = false,
        bool almoco = false,
        int? metaProt = 170,
        (DateOnly, double, int)[]? proteina = null,
        (DateOnly, double)[]? pesos = null,
        int diasTreino = 5) =>
        new(agora, DiasDeTreino.Padrao(diasTreino), treinou, almoco, metaProt,
            proteina ?? [], pesos ?? []);

    private static readonly DateTime Segunda9h = new(2026, 12, 14, 9, 0, 0);

    [Fact]
    public void Treino_perdido_dispara_depois_das_8h_em_dia_de_treino()
    {
        Assert.NotNull(new RegraTreinoPerdido().Avaliar(Dados(Segunda9h)));
        Assert.Null(new RegraTreinoPerdido().Avaliar(Dados(Segunda9h, treinou: true)));
        Assert.Null(new RegraTreinoPerdido().Avaliar(Dados(Segunda9h.AddHours(-2))));
        Assert.Null(new RegraTreinoPerdido().Avaliar(Dados(new DateTime(2026, 12, 19, 9, 0, 0)))); // sábado, 5 dias/semana
    }

    [Fact]
    public void Refeicao_sem_registro_so_depois_das_14h_e_nunca_domingo()
    {
        var r = new RegraRefeicaoSemRegistro();
        Assert.Null(r.Avaliar(Dados(Segunda9h)));
        Assert.NotNull(r.Avaliar(Dados(Segunda9h.AddHours(6))));
        Assert.Null(r.Avaliar(Dados(Segunda9h.AddHours(6), almoco: true)));
        Assert.Null(r.Avaliar(Dados(new DateTime(2026, 12, 20, 15, 0, 0))));
    }

    [Fact]
    public void Proteina_baixa_exige_3_dias_com_registro_e_abaixo_de_80()
    {
        var hoje = DateOnly.FromDateTime(Segunda9h);
        var baixos = new[] { (hoje.AddDays(-1), 100.0, 3), (hoje.AddDays(-2), 120.0, 3), (hoje.AddDays(-3), 90.0, 2) };
        Assert.NotNull(new RegraProteinaBaixa().Avaliar(Dados(Segunda9h, proteina: baixos)));

        var umDiaOk = new[] { (hoje.AddDays(-1), 150.0, 3), (hoje.AddDays(-2), 120.0, 3), (hoje.AddDays(-3), 90.0, 2) };
        Assert.Null(new RegraProteinaBaixa().Avaliar(Dados(Segunda9h, proteina: umDiaOk)));

        var semRegistro = new[] { (hoje.AddDays(-1), 100.0, 3), (hoje.AddDays(-2), 120.0, 3) };
        Assert.Null(new RegraProteinaBaixa().Avaliar(Dados(Segunda9h, proteina: semRegistro)));
    }

    [Fact]
    public void Perda_rapida_duas_semanas_seguidas_e_de_seguranca()
    {
        var hoje = DateOnly.FromDateTime(Segunda9h);
        var pesos = new[] { (hoje.AddDays(-14), 100.0), (hoje.AddDays(-7), 98.5), (hoje, 97.0) };
        var e = new RegraPerdaRapida().Avaliar(Dados(Segunda9h, pesos: pesos));
        Assert.NotNull(e);
        Assert.True(e!.Seguranca);

        var normal = new[] { (hoje.AddDays(-14), 100.0), (hoje.AddDays(-7), 99.4), (hoje, 98.8) };
        Assert.Null(new RegraPerdaRapida().Avaliar(Dados(Segunda9h, pesos: normal)));
    }
}

public class PoliticaRotinasTests
{
    private static readonly DefinicaoRotina Lembrete = PoliticaRotinas.Padrao.Single(r => r.Nome == "lembrete_treino");

    [Theory]
    [InlineData(5, 30, PoliticaRotinas.Decisao.Esperar)]
    [InlineData(5, 45, PoliticaRotinas.Decisao.Executar)]
    [InlineData(10, 0, PoliticaRotinas.Decisao.Atrasada)]
    [InlineData(13, 0, PoliticaRotinas.Decisao.Pular)]
    public void Lembrete_de_treino(int h, int m, PoliticaRotinas.Decisao esperado) =>
        Assert.Equal(esperado, PoliticaRotinas.Decidir(Lembrete, new DateTime(2026, 12, 14, h, m, 0), false));

    [Fact]
    public void Nao_repete_no_mesmo_dia() =>
        Assert.Equal(PoliticaRotinas.Decisao.Esperar, PoliticaRotinas.Decidir(Lembrete, new DateTime(2026, 12, 14, 6, 0, 0), true));

    [Fact]
    public void Domingo_sem_lembrete() =>
        Assert.Equal(PoliticaRotinas.Decisao.Esperar, PoliticaRotinas.Decidir(Lembrete, new DateTime(2026, 12, 20, 6, 0, 0), false));
}

public class TelegramTests
{
    [Theory]
    [InlineData("/peso 92,4", "peso", "92,4")]
    [InlineData("/hoje@MeuBot", "hoje", "")]
    [InlineData("/TREINEI supino 3x8 60kg", "treinei", "supino 3x8 60kg")]
    [InlineData("/exercícios incluir tríceps testa invertido", "exercicios", "incluir tríceps testa invertido")]
    public void Separa_comando(string texto, string nome, string args)
    {
        var (n, a) = Roteador.SepararComando(texto);
        Assert.Equal(nome, n);
        Assert.Equal(args, a);
    }

    [Theory]
    [InlineData("Treinei rosca martelo 4x10 12kg lado", true)]
    [InlineData("treinei: boxe 6 rounds", true)]
    [InlineData("Comi arroz e frango", true)]
    [InlineData("treinei", false)]          // sem descrição: conversa
    [InlineData("hoje treinei pesado", false)]
    [InlineData("comida boa hoje", false)]
    [InlineData(null, false)]
    public void Registro_sem_barra(string? texto, bool esperado) =>
        Assert.Equal(esperado, Roteador.EhRegistroSemBarra(texto));

    [Theory]
    [InlineData("corpo", true)]
    [InlineData("/corpo", true)]
    [InlineData("  Corpo frente", true)]
    [InlineData("progresso", true)]
    [InlineData("almoço", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Legenda_de_foto_do_corpo(string? legenda, bool esperado) =>
        Assert.Equal(esperado, FluxoFoto.EhLegendaCorpo(legenda));

    [Theory]
    [InlineData("108", 108)]
    [InlineData("108cm", 108)]
    [InlineData("108 cm", 108)]
    [InlineData("94,55", 94.55)]
    [InlineData("94.5kg", 94.5)]
    [InlineData("94,5 KG", 94.5)]
    public void Numero_aceita_virgula_ponto_e_unidade(string texto, double esperado)
    {
        Assert.True(Numero.Ler(texto, out var v));
        Assert.Equal(esperado, v, 3);
    }

    [Fact]
    public void Numero_rejeita_texto() => Assert.False(Numero.Ler("abc", out _));

    [Fact]
    public void Duracao_da_pausa()
    {
        Assert.Equal(TimeSpan.FromDays(3), ComandoPausa.LerDuracao("3d"));
        Assert.Equal(TimeSpan.FromHours(12), ComandoPausa.LerDuracao("12h"));
        Assert.Null(ComandoPausa.LerDuracao("abc"));
    }

    [Fact]
    public void Foto_usa_a_maior_resolucao()
    {
        var u = new TgUpdate
        {
            UpdateId = 10,
            Message = new TgMessage
            {
                Chat = new TgChat { Id = 1 },
                Caption = "almoço",
                Photo = [new TgPhotoSize { FileId = "p", Width = 90, Height = 90 }, new TgPhotoSize { FileId = "g", Width = 1280, Height = 960 }],
            },
        };
        var e = TelegramPoller.Converter(u);
        Assert.Equal("foto", e.Tipo);
        Assert.Equal("g", e.FileId);
        Assert.Equal("almoço", e.Texto);
    }

    [Fact]
    public void Json_da_ia_tolera_texto_em_volta()
    {
        var r = JsonResposta.Ler<Nutricao.EstimativaRefeicao>("Claro!\n```json\n{\"itens\":[{\"alimento\":\"arroz\",\"gramas_min\":100,\"gramas_max\":150,\"kcal_min\":130,\"kcal_max\":195,\"proteina_g\":3}],\"confianca\":\"media\"}\n```");
        Assert.Single(r.Itens);
        Assert.Equal(150, r.Itens[0].GramasMax);
        Assert.Equal("media", r.Confianca);
    }
}
