using PulsarHabits.Treino;
using Xunit;

namespace PulsarHabits.Tests;

public class ValidacaoTreinoTests
{
    private static ExercicioInterpretado E(string escrito, string? codigo, int series = 4, int? reps = 10, double? kg = 30,
        string grupo = "biceps", params string[] alternativas) =>
        new() { Exercicio = escrito, NomeEscrito = escrito, Codigo = codigo, Grupo = grupo,
                Series = series, Repeticoes = reps, CargaKg = kg, Alternativas = alternativas.ToList() };

    [Theory]
    [InlineData("Rosca Scott máquina")]
    [InlineData("rosca scott maquina")]      // sem acento
    [InlineData("  ROSCA   scott MÁQUINA ")] // caixa e espaços
    public void Nome_padrao_e_aceito_e_gravado_com_nome_e_grupo_do_catalogo(string escrito)
    {
        var r = ValidacaoTreino.Validar(new TreinoInterpretado { Exercicios = [E(escrito, "rosca_scott_maquina", grupo: "braco")] });

        Assert.True(r.Ok);
        var v = Assert.Single(r.Exercicios);
        Assert.Equal("Rosca Scott máquina", v.Padrao.Nome);
        Assert.Equal("biceps", v.Padrao.Grupo); // grupo vem do catálogo, não da IA
    }

    [Fact]
    public void Nome_fora_do_padrao_nao_grava_e_devolve_o_comando_corrigido()
    {
        var r = ValidacaoTreino.Validar(new TreinoInterpretado
        {
            Exercicios = [E("rosca scott na máquina", "rosca_scott_maquina"), E("Rosca martelo", "rosca_martelo", kg: 24)],
        });

        Assert.False(r.Ok);
        Assert.Contains("\"rosca scott na máquina\" → Rosca Scott máquina", r.MensagemCorrecao);
        Assert.DoesNotContain("\"Rosca martelo\"", r.MensagemCorrecao); // o que já estava certo não é apontado
        Assert.EndsWith("/treinei Rosca Scott máquina 4x10 30kg, Rosca martelo 4x10 24kg", r.MensagemCorrecao);
    }

    [Fact]
    public void A_ia_nao_consegue_aprovar_nome_errado_mesmo_sugerindo_o_codigo_certo()
    {
        // Exercicio "normalizado" pela IA não conta: vale só o que o usuário escreveu.
        var e = E("rosca alternada", "rosca_alternada_halteres");
        e.Exercicio = "Rosca alternada halteres";
        Assert.False(ValidacaoTreino.Validar(new TreinoInterpretado { Exercicios = [e] }).Ok);
    }

    [Fact]
    public void Mostra_alternativas_quando_ha_duvida()
    {
        var r = ValidacaoTreino.Validar(new TreinoInterpretado
        {
            Exercicios = [E("rosca", "rosca_direta_barra", alternativas: ["rosca_alternada_halteres", "rosca_martelo", "codigo_inventado"])],
        });

        Assert.Contains("\"rosca\" → Rosca direta barra (ou: Rosca alternada halteres, Rosca martelo)", r.MensagemCorrecao);
    }

    [Fact]
    public void Exercicio_fora_do_catalogo_lista_as_opcoes_do_grupo()
    {
        var r = ValidacaoTreino.Validar(new TreinoInterpretado { Exercicios = [E("rosca zottman", null)] });

        Assert.False(r.Ok);
        Assert.Contains("\"rosca zottman\" → não está no catálogo", r.MensagemCorrecao);
        Assert.Contains("Rosca martelo", r.MensagemCorrecao);
        Assert.Contains("inclua com: /exercicios incluir rosca zottman", r.MensagemCorrecao);
    }

    [Fact]
    public void Codigo_inventado_pela_ia_e_tratado_como_fora_do_catalogo() =>
        Assert.Contains("não está no catálogo",
            ValidacaoTreino.Validar(new TreinoInterpretado { Exercicios = [E("rosca x", "rosca_inexistente")] }).MensagemCorrecao);

    [Fact]
    public void Comando_sugerido_mantem_boxe_e_formata_carga_e_series_sem_repeticao()
    {
        var r = ValidacaoTreino.Validar(new TreinoInterpretado
        {
            Exercicios = [E("supino", "supino_reto_barra", 3, 8, 22.5, "peito"), E("prancha", "prancha", 3, null, null, "core")],
            Boxe = [new BoxeInterpretado { Rounds = 6, MinutosPorRound = 3 }, new BoxeInterpretado { Rounds = 3, Foco = "saco de pancada" }],
        });

        Assert.EndsWith("/treinei Supino reto barra 3x8 22,5kg, Prancha 3 séries, boxe 6 rounds de 3 min, boxe 3 rounds saco", r.MensagemCorrecao);
    }

    [Fact]
    public void So_boxe_nao_precisa_de_catalogo() =>
        Assert.True(ValidacaoTreino.Validar(new TreinoInterpretado { Boxe = [new BoxeInterpretado { Rounds = 6 }] }).Ok);

    [Fact]
    public void Catalogo_sem_nomes_ou_codigos_repetidos()
    {
        var nomes = CatalogoExercicios.Todos.Select(e => CatalogoExercicios.Normalizar(e.Nome)).ToList();
        Assert.Equal(nomes.Count, nomes.Distinct().Count());
        Assert.Equal(CatalogoExercicios.Todos.Count, CatalogoExercicios.Todos.Select(e => e.Codigo).Distinct().Count());
    }

    [Fact]
    public void Exercicios_lista_por_grupo()
    {
        Assert.Contains("biceps: Rosca direta barra", ComandoExercicios.Texto("bíceps"));
        Assert.DoesNotContain("peito:", ComandoExercicios.Texto("biceps"));
        Assert.Contains("Grupo não encontrado", ComandoExercicios.Texto("pescoço"));
    }

    [Fact]
    public void Exercicio_incluido_passa_a_ser_aceito()
    {
        var catalogo = CatalogoExercicios.Com([new ExercicioPadrao("triceps_testa_invertido", "Tríceps testa invertido", "triceps")]);
        var r = ValidacaoTreino.Validar(new TreinoInterpretado { Exercicios = [E("triceps testa invertido", null, grupo: "triceps")] }, catalogo);

        Assert.True(r.Ok);
        Assert.Equal("triceps", Assert.Single(r.Exercicios).Padrao.Grupo);
    }
}

public class InclusaoExercicioTests
{
    private static readonly Catalogo Fixo = CatalogoExercicios.Com();

    [Theory]
    [InlineData("tríceps testa invertido", "Tríceps testa invertido", "triceps", "triceps_testa_invertido")]
    [InlineData("rosca zottman", "Rosca zottman", "biceps", "rosca_zottman")]
    [InlineData("elevação pélvica unilateral", "Elevação pélvica unilateral", "gluteos", "elevacao_pelvica_unilateral")]
    [InlineData("voador inverso, ombros", "Voador inverso", "ombros", "voador_inverso")] // grupo informado vence a dedução (peito)
    [InlineData("pullover, peito", "Pullover", "peito", "pullover")]
    [InlineData("sled push, corpo todo", "Sled push", "corpo_todo", "sled_push")]
    public void Inclui_com_grupo_deduzido_ou_informado(string args, string nome, string grupo, string codigo)
    {
        var r = InclusaoExercicio.Interpretar(args, Fixo);

        Assert.NotNull(r.Novo);
        Assert.Equal(new ExercicioPadrao(codigo, nome, grupo), r.Novo);
        Assert.StartsWith("Incluído:", r.Mensagem);
    }

    [Fact]
    public void Recusa_duplicado_mesmo_com_acento_ou_caixa_diferente()
    {
        var r = InclusaoExercicio.Interpretar("TRICEPS TESTA", Fixo);
        Assert.Null(r.Novo);
        Assert.Contains("Já existe: Tríceps testa (triceps)", r.Mensagem);
    }

    [Fact]
    public void Sem_pista_de_grupo_pede_o_grupo()
    {
        var r = InclusaoExercicio.Interpretar("sled push", Fixo);
        Assert.Null(r.Novo);
        Assert.Contains("/exercicios incluir sled push, <grupo>", r.Mensagem);
    }

    [Fact]
    public void Grupo_inexistente_e_recusado() =>
        Assert.Contains("não existe", InclusaoExercicio.Interpretar("rosca x, pescoço", Fixo).Mensagem);

    [Theory]
    [InlineData("")]
    [InlineData("ab")]
    [InlineData("123")]
    public void Nome_invalido_mostra_o_uso(string args) =>
        Assert.StartsWith("Use:", InclusaoExercicio.Interpretar(args, Fixo).Mensagem);

    [Fact]
    public void Codigo_que_colide_com_o_catalogo_ganha_prefixo()
    {
        // "Supino reto barra W" é nome novo, mas imagine um código igual a um existente:
        var cat = CatalogoExercicios.Com([new ExercicioPadrao("rosca_zottman", "Outro nome", "biceps")]);
        Assert.Equal("u_rosca_zottman", InclusaoExercicio.Interpretar("rosca zottman", cat).Novo!.Codigo);
    }
}
