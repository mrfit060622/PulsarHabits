using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using PulsarHabits.IA;
using Xunit;

namespace PulsarHabits.Tests;

/// <summary>C1.15 / ADR 0004: roteador de texto livre.</summary>
public sealed class RoteadorIaTests
{
    private sealed class IaFalsa(Func<PedidoIa, RespostaIa> f) : IAiEngine
    {
        public List<PedidoIa> Pedidos { get; } = [];
        public Task<RespostaIa> Executar(PedidoIa pedido, CancellationToken ct)
        {
            Pedidos.Add(pedido);
            return Task.FromResult(f(pedido));
        }
    }

    private static RespostaIa Json(string json) => new(json, null, 1, JsonDocument.Parse(json).RootElement);

    [Theory]
    [InlineData("ok", false)]
    [InlineData("valeu, obrigado!", false)]
    [InlineData("bom dia, Alex", false)]
    [InlineData("almocei arroz e feijão", true)]
    public void So_roteia_a_partir_de_4_palavras(string texto, bool roteia)
    {
        Assert.Equal(roteia, RoteadorIa.PrecisaRotear(texto));
    }

    [Fact]
    public void Refeicao_registrada_vira_rascunho()
    {
        Assert.IsType<DestinoTexto.Refeicao>(RoteadorIa.Decidir(new("nutricao", "registro", 0.9), "almocei arroz"));
    }

    [Fact]
    public void Treino_registrado_vira_sugestao_de_comando()
    {
        var d = Assert.IsType<DestinoTexto.Sugestao>(RoteadorIa.Decidir(new("treino", "registro", 0.9), "fiz agachamento"));
        Assert.Contains("não foi registrado", d.Texto);
        Assert.Contains("treinei", d.Texto);
    }

    [Theory]
    [InlineData("me pesei agora e deu 93,8", "/peso 93,8")]
    [InlineData("peso hoje 94.2 kg", "/peso 94,2")]
    [InlineData("medi a cintura hoje: 99 cm", "/cintura 99")]
    [InlineData("me pesei hoje de manhã", "/peso 93,8 (com o seu valor)")]
    public void Corpo_registrado_sugere_o_comando_com_o_valor(string texto, string esperado)
    {
        var d = Assert.IsType<DestinoTexto.Sugestao>(RoteadorIa.Decidir(new("corpo", "registro", 0.8), texto));
        Assert.Contains(esperado, d.Texto);
    }

    [Theory]
    [InlineData("nutricao", "pergunta")]
    [InlineData("treino", "conversa")]
    [InlineData("sistema", "registro")] // registro de domínio sem comando: conversa
    [InlineData("geral", "conversa")]
    public void Pergunta_e_conversa_vao_para_o_geral_com_o_assunto(string dominio, string intencao)
    {
        var d = Assert.IsType<DestinoTexto.Conversa>(RoteadorIa.Decidir(new(dominio, intencao, 0.7), "texto"));
        Assert.Equal(dominio, d.Dominio);
        Assert.Equal(intencao, d.Intencao);
    }

    [Fact]
    public void Confianca_baixa_ou_dominio_desconhecido_vai_para_o_geral_sem_assunto()
    {
        Assert.Equal(new DestinoTexto.Conversa(null, null), RoteadorIa.Decidir(new("nutricao", "registro", 0.59), "x"));
        Assert.Equal(new DestinoTexto.Conversa(null, null), RoteadorIa.Decidir(new("financas", "pergunta", 0.99), "x"));
        Assert.Equal(new DestinoTexto.Conversa(null, null), RoteadorIa.Decidir(null, "x"));
    }

    [Theory]
    [InlineData("nutricao", "nutricao")]
    [InlineData("corpo", "treino")]
    [InlineData("ingles", "ingles")]
    [InlineData("sistema", null)]
    [InlineData(null, null)]
    public void Tom_vem_do_agente_do_dominio(string? dominio, string? agente)
    {
        Assert.Equal(agente, RoteadorIa.AgenteDoTom(dominio));
    }

    [Fact]
    public async Task Classificar_pede_ao_roteador_com_esquema()
    {
        var ia = new IaFalsa(_ => Json("""{"dominio":"treino","intencao":"pergunta","confianca":0.85}"""));
        var r = await new RoteadorIa(ia, NullLogger<RoteadorIa>.Instance).Classificar("posso treinar peito hoje?", "c1", default);

        Assert.Equal(new Roteamento("treino", "pergunta", 0.85), r);
        var p = Assert.Single(ia.Pedidos);
        Assert.Equal("roteador", p.Agente);
        Assert.Contains("posso treinar peito hoje?", p.Prompt);
        Assert.NotNull(p.EsquemaJson);
    }

    [Fact]
    public async Task Falha_do_roteador_vira_nulo()
    {
        var ia = new IaFalsa(_ => throw new IaFalhaException("esquema_invalido", "fora do formato"));
        Assert.Null(await new RoteadorIa(ia, NullLogger<RoteadorIa>.Instance).Classificar("texto qualquer aqui", null, default));
    }

    [Fact]
    public async Task IA_indisponivel_sobe_para_a_mensagem_ficar_pendente()
    {
        var ia = new IaFalsa(_ => throw new IaIndisponivelException("limite", "limite"));
        await Assert.ThrowsAsync<IaIndisponivelException>(() =>
            new RoteadorIa(ia, NullLogger<RoteadorIa>.Instance).Classificar("texto qualquer aqui", null, default));
    }

    private sealed record Caso(string Texto, string Dominio, string Intencao);

    [Fact]
    public void Conjunto_de_aceite_tem_30_frases_validas()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "tests", "roteador.json"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var casos = JsonSerializer.Deserialize<List<Caso>>(
            File.ReadAllText(Path.Combine(dir!.FullName, "tests", "roteador.json")), JsonResposta.Opcoes)!;

        Assert.Equal(30, casos.Count);
        Assert.All(casos, c =>
        {
            Assert.Contains(c.Dominio, RoteadorIa.Dominios);
            Assert.Contains(c.Intencao, (string[])["registro", "pergunta", "conversa"]);
        });
        Assert.All(RoteadorIa.Dominios, d => Assert.Contains(casos, c => c.Dominio == d));
        Assert.Equal(30, casos.Select(c => c.Texto).Distinct().Count());
    }
}
