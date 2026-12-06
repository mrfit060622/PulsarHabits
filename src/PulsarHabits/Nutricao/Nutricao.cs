using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using PulsarHabits.Dados;
using PulsarHabits.IA;
using PulsarHabits.Telegram;

namespace PulsarHabits.Nutricao;

// ---------------------------------------------------------------- contrato do agente
public sealed class EstimativaRefeicao
{
    public List<ItemEstimado> Itens { get; set; } = [];
    public string? Observacoes { get; set; }
    public string? Confianca { get; set; }
}

public sealed class ItemEstimado
{
    public string Alimento { get; set; } = "";
    public double GramasMin { get; set; }
    public double GramasMax { get; set; }
    public double KcalMin { get; set; }
    public double KcalMax { get; set; }
    public double ProteinaG { get; set; }
    public double CarboG { get; set; }
    public double GorduraG { get; set; }
}

// ---------------------------------------------------------------- serviço
public sealed class NutricaoService(IAiEngine ia)
{
    public static string TipoPorHorario(DateTime local) => local.Hour switch
    {
        < 10 => "cafe",
        < 15 => "almoco",
        < 18 => "lanche",
        _ => "jantar",
    };

    /// <summary>Cria uma refeição em rascunho a partir de foto e/ou texto e responde com Confirmar/Corrigir.</summary>
    public async Task EstimarERascunhar(ContextoMensagem ctx, string? fotoCaminho, string? texto, long? entradaOrigem, CancellationToken ct)
    {
        var perfil = await Perfis.Obter(ctx.Db, ct);
        var prompt = new StringBuilder("Estime esta refeição. Responda em JSON no formato definido.");
        if (!string.IsNullOrWhiteSpace(texto)) prompt.Append("\nDescrição do usuário: ").Append(texto);

        var r = await ia.Executar(new PedidoIa(
            "nutricao",
            prompt.ToString(),
            Contexto: new
            {
                meta_kcal = perfil.MetaKcal,
                meta_proteina_g = perfil.MetaProteinaG,
                porcoes_habituais = await PorcoesServico.ParaContexto(ctx.Db, ct),
            },
            Arquivos: fotoCaminho is null ? null : new[] { fotoCaminho },
            MaxTurnos: fotoCaminho is null ? 1 : 4,
            CorrelacaoId: ctx.Entrada.CorrelacaoId,
            EsquemaJson: Esquemas.EstimativaRefeicao), ct);

        var est = JsonResposta.Ler<EstimativaRefeicao>(r);
        var agoraLocal = Horario.AgoraLocal;
        var refeicao = new Refeicao
        {
            RegistradaEm = DateTime.UtcNow,
            DiaLocal = DateOnly.FromDateTime(agoraLocal),
            Tipo = TipoPorHorario(agoraLocal),
            Origem = fotoCaminho is null ? "texto" : "foto",
            FotoCaminho = fotoCaminho,
            EntradaId = entradaOrigem,
            Status = StatusRefeicao.Rascunho,
            Observacoes = est.Observacoes,
            Confianca = est.Confianca,
            Itens = est.Itens.Select(i => Converter(i, fotoCaminho is null ? "texto" : "foto")).ToList(),
        };
        ctx.Db.Refeicoes.Add(refeicao);
        await ctx.Db.SaveChangesAsync(ct); // precisa do Id para os botões

        if (refeicao.Itens.Count == 0)
        {
            refeicao.Status = StatusRefeicao.Descartada;
            // foto sem comida costuma ser foto do corpo mandada sem legenda
            ctx.Responder($"Não identifiquei comida. {est.Observacoes}",
                fotoCaminho is not null && entradaOrigem is { } foto
                    ? Saida.Linha(new Botao("É foto do corpo", $"foto:corpo:{foto}"))
                    : null);
            return;
        }
        ctx.Responder(Resumo(refeicao), BotoesRefeicao(refeicao.Id));
    }

    /// <summary>Recalcula a refeição a partir da correção em texto; substitui os itens.</summary>
    public async Task Corrigir(ContextoMensagem ctx, long refeicaoId, string correcao, CancellationToken ct)
    {
        var refeicao = await ctx.Db.Refeicoes.Include(x => x.Itens).SingleAsync(x => x.Id == refeicaoId, ct);
        var atuais = refeicao.Itens.Select(i => new { i.Alimento, gramas = $"{i.GramasMin:0}-{i.GramasMax:0}", kcal = $"{i.KcalMin:0}-{i.KcalMax:0}" });

        var r = await ia.Executar(new PedidoIa(
            "nutricao",
            "Corrija a estimativa anterior com esta informação do usuário (ela tem prioridade sobre a foto): "
                + correcao + "\nDevolva a refeição inteira corrigida, em JSON no formato definido.",
            Contexto: new { estimativa_anterior = atuais },
            Arquivos: refeicao.FotoCaminho is null || !File.Exists(refeicao.FotoCaminho) ? null : new[] { refeicao.FotoCaminho },
            MaxTurnos: refeicao.FotoCaminho is null ? 1 : 4,
            CorrelacaoId: ctx.Entrada.CorrelacaoId,
            EsquemaJson: Esquemas.EstimativaRefeicao), ct);

        var est = JsonResposta.Ler<EstimativaRefeicao>(r);
        var antigos = refeicao.Itens.ToList();
        var novos = est.Itens.Select(i => Converter(i, refeicao.Origem)).ToList();
        Porcoes.MarcarCorrigidos(antigos, novos, refeicao.Origem);
        ctx.Db.ItensRefeicao.RemoveRange(antigos);
        refeicao.Itens = novos;
        refeicao.Observacoes = est.Observacoes;
        refeicao.Confianca = est.Confianca;
        refeicao.Corrigida = true;
        refeicao.Status = StatusRefeicao.Rascunho;
        ctx.Responder("Corrigido.\n" + Resumo(refeicao), BotoesRefeicao(refeicao.Id));
    }

    private static ItemRefeicao Converter(ItemEstimado i, string origem) => new()
    {
        Origem = origem,
        Alimento = i.Alimento,
        GramasMin = i.GramasMin,
        GramasMax = Math.Max(i.GramasMin, i.GramasMax),
        KcalMin = i.KcalMin,
        KcalMax = Math.Max(i.KcalMin, i.KcalMax),
        ProteinaG = i.ProteinaG,
        CarboG = i.CarboG,
        GorduraG = i.GorduraG,
    };

    public static IReadOnlyList<IReadOnlyList<Botao>> BotoesRefeicao(long id) => Saida.Linha(
        new Botao("Confirmar", $"ref:ok:{id}"),
        new Botao("Corrigir", $"ref:fix:{id}"),
        new Botao("Descartar", $"ref:del:{id}"));

    public static string Resumo(Refeicao r)
    {
        var ci = CultureInfo.GetCultureInfo("pt-BR");
        var sb = new StringBuilder();
        sb.AppendLine($"Refeição ({NomeTipo(r.Tipo)}):");
        foreach (var i in r.Itens)
            sb.AppendLine(string.Format(ci, "• {0}: {1:0}–{2:0} g, {3:0}–{4:0} kcal, {5:0} g prot",
                i.Alimento, i.GramasMin, i.GramasMax, i.KcalMin, i.KcalMax, i.ProteinaG));
        sb.AppendLine(string.Format(ci, "Total: {0:0}–{1:0} kcal (≈{2:0}), {3:0} g de proteína", r.KcalMin, r.KcalMax, r.KcalMedia, r.ProteinaG));
        if (!string.IsNullOrWhiteSpace(r.Confianca)) sb.AppendLine($"Confiança: {r.Confianca}");
        if (!string.IsNullOrWhiteSpace(r.Observacoes)) sb.AppendLine(r.Observacoes);
        return sb.ToString().TrimEnd();
    }

    public static string NomeTipo(string tipo) => tipo switch
    {
        "cafe" => "café da manhã",
        "almoco" => "almoço",
        "jantar" => "jantar",
        _ => "lanche",
    };

    /// <summary>Totais das refeições confirmadas do dia.</summary>
    public static async Task<(double Kcal, double Proteina, int Refeicoes)> TotaisDoDia(AppDbContext db, DateOnly dia, CancellationToken ct)
    {
        var refeicoes = await db.Refeicoes.Include(r => r.Itens)
            .Where(r => r.DiaLocal == dia && r.Status == StatusRefeicao.Confirmada)
            .ToListAsync(ct);
        return (refeicoes.Sum(r => r.KcalMedia), refeicoes.Sum(r => r.ProteinaG), refeicoes.Count);
    }
}

// ---------------------------------------------------------------- comandos e callbacks
/// <summary>/comi arroz, feijão e 150 g de frango</summary>
public sealed class ComandoComi(NutricaoService nutricao) : IComando
{
    public string Nome => "comi";
    public string Ajuda => "/comi <descrição> — registra refeição por texto";

    public Task Executar(ContextoMensagem ctx, string argumentos, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(argumentos))
        {
            ctx.Responder("Ex.: /comi arroz, feijão, 150 g de frango e salada");
            return Task.CompletedTask;
        }
        return nutricao.EstimarERascunhar(ctx, null, argumentos, ctx.Entrada.Id, ct);
    }
}

/// <summary>/refeicao (botão 📷 Refeição) — como registrar e botões para repetir uma refeição recente.</summary>
public sealed class ComandoRefeicao : IComando
{
    public string Nome => "refeicao";
    public string Ajuda => "/refeicao — registrar refeição: foto, texto ou repetir uma recente";

    public async Task Executar(ContextoMensagem ctx, string argumentos, CancellationToken ct)
    {
        var desde = Horario.HojeLocal.AddDays(-30);
        var recentes = await ctx.Db.Refeicoes.Include(r => r.Itens)
            .Where(r => r.Status == StatusRefeicao.Confirmada && r.DiaLocal >= desde)
            .OrderByDescending(r => r.RegistradaEm)
            .Take(60)
            .ToListAsync(ct);
        var opcoes = RepetirRefeicao.Opcoes(recentes);

        var texto = "Mande a foto do prato (inteiro no quadro, talher como referência) ou escreva: comi arroz, feijão e 150 g de frango.";
        if (opcoes.Count == 0)
        {
            ctx.Responder(texto);
            return;
        }
        ctx.Responder(texto + "\n\nOu repita uma refeição recente:",
            opcoes.Select(r => (IReadOnlyList<Botao>)[new Botao(RepetirRefeicao.Rotulo(r), $"rep:{r.Id}")]).ToList());
    }
}

/// <summary>Repetir refeição: sem IA, copia os itens de uma refeição confirmada como rascunho de hoje.</summary>
public static class RepetirRefeicao
{
    public const int Maximo = 5;
    private const int TamanhoRotulo = 60;

    /// <summary>As mais recentes primeiro, sem repetir a mesma combinação de alimentos.</summary>
    public static List<Refeicao> Opcoes(IEnumerable<Refeicao> confirmadas) =>
        confirmadas.Where(r => r.Itens.Count > 0)
            .OrderByDescending(r => r.RegistradaEm)
            .DistinctBy(Assinatura)
            .Take(Maximo)
            .ToList();

    public static string Assinatura(Refeicao r) =>
        string.Join("|", r.Itens.Select(i => Treino.CatalogoExercicios.Normalizar(i.Alimento)).Order());

    /// <summary>"Almoço 01/12: arroz, feijão, frango · 650 kcal", cortado para caber no botão.</summary>
    public static string Rotulo(Refeicao r)
    {
        var tipo = NutricaoService.NomeTipo(r.Tipo);
        var prefixo = $"{char.ToUpper(tipo[0])}{tipo[1..]} {r.DiaLocal:dd/MM}: ";
        var sufixo = string.Format(CultureInfo.GetCultureInfo("pt-BR"), " · {0:0} kcal", r.KcalMedia);
        var itens = string.Join(", ", r.Itens.Select(i => i.Alimento));
        var espaco = TamanhoRotulo - prefixo.Length - sufixo.Length;
        if (itens.Length > espaco) itens = itens[..Math.Max(0, espaco - 1)].TrimEnd(' ', ',') + "…";
        return prefixo + itens + sufixo;
    }

    public static Refeicao Copiar(Refeicao origem, DateTime agoraLocal, DateTime agoraUtc, long? entradaId) => new()
    {
        RegistradaEm = agoraUtc,
        DiaLocal = DateOnly.FromDateTime(agoraLocal),
        Tipo = NutricaoService.TipoPorHorario(agoraLocal),
        Origem = "repetida",
        EntradaId = entradaId,
        Status = StatusRefeicao.Rascunho,
        Confianca = origem.Confianca,
        Observacoes = $"Repetida de {origem.DiaLocal:dd/MM}.",
        Itens = origem.Itens.Select(i => new ItemRefeicao
        {
            Alimento = i.Alimento,
            GramasMin = i.GramasMin,
            GramasMax = i.GramasMax,
            KcalMin = i.KcalMin,
            KcalMax = i.KcalMax,
            ProteinaG = i.ProteinaG,
            CarboG = i.CarboG,
            GorduraG = i.GorduraG,
            Origem = "repetida",
        }).ToList(),
    };
}

/// <summary>Botão de repetir: rep:{refeicaoId} → rascunho com Confirmar/Corrigir/Descartar.</summary>
public sealed class CallbackRepetir : IFluxoCallback
{
    public string Prefixo => "rep";

    public async Task Executar(ContextoMensagem ctx, string dados, CancellationToken ct)
    {
        if (!long.TryParse(dados, out var id)) return;
        var origem = await ctx.Db.Refeicoes.Include(r => r.Itens).SingleOrDefaultAsync(r => r.Id == id, ct);
        if (origem is null || origem.Itens.Count == 0)
        {
            ctx.Responder("Não encontrei essa refeição. Mande a foto ou use /comi.");
            return;
        }
        var nova = RepetirRefeicao.Copiar(origem, Horario.AgoraLocal, DateTime.UtcNow, ctx.Entrada.Id);
        ctx.Db.Refeicoes.Add(nova);
        await ctx.Db.SaveChangesAsync(ct); // precisa do Id para os botões
        ctx.Responder(NutricaoService.Resumo(nova), NutricaoService.BotoesRefeicao(nova.Id));
    }
}

/// <summary>Botões da refeição: ref:ok|fix|del:{id}</summary>
public sealed class CallbackRefeicao : IFluxoCallback
{
    public string Prefixo => "ref";

    public async Task Executar(ContextoMensagem ctx, string dados, CancellationToken ct)
    {
        var partes = dados.Split(':');
        if (partes.Length != 2 || !long.TryParse(partes[1], out var id)) return;
        var refeicao = await ctx.Db.Refeicoes.Include(r => r.Itens).SingleOrDefaultAsync(r => r.Id == id, ct);
        if (refeicao is null) return;

        switch (partes[0])
        {
            case "ok":
                if (refeicao.Status == StatusRefeicao.Confirmada) return; // clique repetido
                refeicao.Status = StatusRefeicao.Confirmada;
                var aprendidos = await PorcoesServico.Aprender(ctx.Db, refeicao, ct);
                await ctx.Db.SaveChangesAsync(ct);
                var perfil = await Perfis.Obter(ctx.Db, ct);
                var (kcal, prot, n) = await NutricaoService.TotaisDoDia(ctx.Db, refeicao.DiaLocal, ct);
                ctx.Responder(ComandoHoje.Texto(kcal, prot, n, perfil) +
                              (aprendidos.Count > 0 ? "\nPorção guardada para as próximas: " + string.Join(", ", aprendidos) + " (/porcoes)." : ""));
                break;
            case "fix":
                var p = await Perfis.Obter(ctx.Db, ct);
                p.EstadoConversa = $"corrigir_refeicao:{id}";
                ctx.Responder("Mande a correção em texto. Ex.: \"o arroz era 150 g e não tinha feijão\".");
                break;
            case "del":
                refeicao.Status = StatusRefeicao.Descartada;
                ctx.Responder("Refeição descartada.");
                break;
        }
    }
}

/// <summary>/hoje — totais do dia contra a meta.</summary>
public sealed class ComandoHoje : IComando
{
    public string Nome => "hoje";
    public string Ajuda => "/hoje — calorias e proteína do dia contra a meta";

    public async Task Executar(ContextoMensagem ctx, string argumentos, CancellationToken ct)
    {
        var perfil = await Perfis.Obter(ctx.Db, ct);
        var (kcal, prot, n) = await NutricaoService.TotaisDoDia(ctx.Db, Horario.HojeLocal, ct);
        ctx.Responder(Texto(kcal, prot, n, perfil));
    }

    public static string Texto(double kcal, double prot, int refeicoes, Perfil p)
    {
        var ci = CultureInfo.GetCultureInfo("pt-BR");
        var sb = new StringBuilder($"Hoje: {refeicoes} refeição(ões) confirmada(s).\n");
        sb.Append(string.Format(ci, "Calorias: {0:0}", kcal));
        sb.AppendLine(p.MetaKcal is { } mk ? string.Format(ci, " de {0} ({1:0}%)", mk, kcal / mk * 100) : " (sem meta: use /perfil)");
        sb.Append(string.Format(ci, "Proteína: {0:0} g", prot));
        sb.AppendLine(p.MetaProteinaG is { } mp ? string.Format(ci, " de {0} g ({1:0}%)", mp, prot / mp * 100) : "");
        return sb.ToString().TrimEnd();
    }
}
