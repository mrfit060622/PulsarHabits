using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using PulsarHabits.Dados;
using PulsarHabits.Telegram;
using PulsarHabits.Treino;

namespace PulsarHabits.Nutricao;

/// <summary>
/// Porção habitual (C2.04): o que você corrige e confirma vira referência para as próximas estimativas do mesmo alimento.
/// Regras puras; quem lê e grava é <see cref="PorcoesServico"/>.
/// </summary>
public static class Porcoes
{
    /// <summary>Mudança mínima no ponto médio dos gramas para contar como correção de porção.</summary>
    public const double MudancaMinima = 0.10;
    public const int MaxNoContexto = 30;

    public static string Chave(string alimento) => CatalogoExercicios.Normalizar(alimento);

    public static double Meio(ItemRefeicao i) => (i.GramasMin + i.GramasMax) / 2;

    /// <summary>
    /// Origem de cada item depois de uma correção: "corrigido" quando o mesmo alimento (mesma chave) mudou 10% ou mais nos gramas;
    /// senão mantém a origem anterior (ou a da refeição, para item novo).
    /// </summary>
    public static void MarcarCorrigidos(IReadOnlyList<ItemRefeicao> antigos, IEnumerable<ItemRefeicao> novos, string origemRefeicao)
    {
        foreach (var n in novos)
        {
            var antigo = antigos.FirstOrDefault(a => Chave(a.Alimento) == Chave(n.Alimento));
            if (antigo is null) { n.Origem = origemRefeicao; continue; }
            var antes = Meio(antigo);
            var mudou = antes <= 0 ? Meio(n) > 0 : Math.Abs(Meio(n) - antes) / antes >= MudancaMinima;
            n.Origem = mudou || antigo.Origem == "corrigido" ? "corrigido" : antigo.Origem;
        }
    }

    /// <summary>Nova porção: média ponderada com o histórico (até 3 vezes de peso), arredondada a 5 g.</summary>
    public static double Atualizar(double? atual, int vezes, double nova)
    {
        if (atual is not { } a || vezes <= 0) return Arredondar(nova);
        var peso = Math.Min(vezes, 3);
        return Arredondar((a * peso + nova) / (peso + 1));
    }

    private static double Arredondar(double g) => Math.Max(5, Math.Round(g / 5) * 5);
}

public static class PorcoesServico
{
    /// <summary>Grava as porções dos itens corrigidos de uma refeição confirmada. Devolve os alimentos aprendidos.</summary>
    public static async Task<List<string>> Aprender(AppDbContext db, Refeicao refeicao, CancellationToken ct)
    {
        var aprendidos = new List<string>();
        foreach (var item in refeicao.Itens.Where(i => i.Origem == "corrigido" && Porcoes.Meio(i) > 0))
        {
            var chave = Porcoes.Chave(item.Alimento);
            var p = await db.PorcoesHabituais.FindAsync([chave], ct);
            if (p is null)
            {
                p = new PorcaoHabitual { Chave = chave };
                db.PorcoesHabituais.Add(p);
            }
            p.Gramas = Porcoes.Atualizar(p.Vezes == 0 ? null : p.Gramas, p.Vezes, Porcoes.Meio(item));
            p.Alimento = item.Alimento;
            p.Vezes++;
            p.AtualizadaEm = DateTime.UtcNow;
            aprendidos.Add($"{item.Alimento} ≈ {p.Gramas:0} g");
        }
        return aprendidos;
    }

    /// <summary>Para o contexto do agente: as mais recentes.</summary>
    public static async Task<List<object>> ParaContexto(AppDbContext db, CancellationToken ct) =>
        (await db.PorcoesHabituais.OrderByDescending(p => p.AtualizadaEm).Take(Porcoes.MaxNoContexto)
            .Select(p => new { p.Alimento, p.Gramas }).ToListAsync(ct))
        .Select(p => (object)new { alimento = p.Alimento, gramas = p.Gramas }).ToList();
}

/// <summary>/porcoes — lista as porções aprendidas; /porcoes remover arroz.</summary>
public sealed class ComandoPorcoes : IComando
{
    public string Nome => "porcoes";
    public string Ajuda => "/porcoes [remover <alimento>] — porções que aprendi com as suas correções";

    public async Task Executar(ContextoMensagem ctx, string argumentos, CancellationToken ct)
    {
        var arg = argumentos.Trim();
        if (arg.StartsWith("remover ", StringComparison.OrdinalIgnoreCase))
        {
            var chave = Porcoes.Chave(arg["remover ".Length..]);
            var alvo = await ctx.Db.PorcoesHabituais.FindAsync([chave], ct)
                       ?? (await ctx.Db.PorcoesHabituais.ToListAsync(ct)).FirstOrDefault(p => p.Chave.Contains(chave));
            if (alvo is null) { ctx.Responder("Não achei essa porção. Veja a lista em /porcoes."); return; }
            ctx.Db.PorcoesHabituais.Remove(alvo);
            ctx.Responder($"Removida: {alvo.Alimento}.");
            return;
        }
        var lista = await ctx.Db.PorcoesHabituais.OrderBy(p => p.Chave).ToListAsync(ct);
        if (lista.Count == 0)
        {
            ctx.Responder("Ainda não aprendi nenhuma porção. Quando você corrigir uma refeição (\"o arroz era 150 g\") e confirmar, eu guardo.");
            return;
        }
        var sb = new StringBuilder("Porções que uso nas estimativas:\n");
        foreach (var p in lista)
            sb.AppendLine(string.Format(CultureInfo.GetCultureInfo("pt-BR"), "• {0}: {1:0} g ({2}x)", p.Alimento, p.Gramas, p.Vezes));
        sb.Append("Para tirar uma: /porcoes remover <alimento>.");
        ctx.Responder(sb.ToString());
    }
}
