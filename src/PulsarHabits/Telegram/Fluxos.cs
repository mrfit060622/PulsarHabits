using Microsoft.EntityFrameworkCore;
using PulsarHabits.Corpo;
using PulsarHabits.IA;
using PulsarHabits.Nutricao;

namespace PulsarHabits.Telegram;

/// <summary>Foto recebida: legenda "corpo" vai para o corpo; outra legenda é a descrição da refeição; sem legenda pergunta.</summary>
public sealed class FluxoFoto(NutricaoService nutricao, CorpoService corpo) : IFluxoFoto
{
    public async Task Executar(ContextoMensagem ctx, CancellationToken ct)
    {
        if (EhLegendaCorpo(ctx.Entrada.Texto))
        {
            await corpo.RegistrarFoto(ctx, ctx.Entrada, ct);
            return;
        }
        if (!string.IsNullOrWhiteSpace(ctx.Entrada.Texto))
        {
            await nutricao.EstimarERascunhar(ctx, ctx.Entrada.MidiaCaminho, ctx.Entrada.Texto, ctx.Entrada.Id, ct);
            return;
        }

        // Álbum (várias fotos mandadas juntas): só a primeira traz legenda e só ela recebe a pergunta.
        var grupo = ctx.Entrada.MidiaGrupo;
        if (grupo is not null)
        {
            var irmas = await Album.Anteriores(ctx.Db, ctx.Entrada, ct);
            var irmasIds = irmas.Select(i => (long?)i.Id).ToList();
            if (irmas.Any(i => EhLegendaCorpo(i.Texto)) || await ctx.Db.FotosProgresso.AnyAsync(f => irmasIds.Contains(f.EntradaId), ct))
            {
                await corpo.RegistrarFoto(ctx, ctx.Entrada, ct);
                return;
            }
            if (irmas.Count > 0 && irmas.All(i => string.IsNullOrWhiteSpace(i.Texto)))
                return; // a resposta à pergunta da primeira foto vale para o álbum todo
        }
        ctx.Responder(grupo is null ? "O que é esta foto?" : "O que são estas fotos?", Saida.Linha(
            new Botao("Refeição", $"foto:refeicao:{ctx.Entrada.Id}"),
            new Botao("Corpo", $"foto:corpo:{ctx.Entrada.Id}")));
    }

    /// <summary>Legenda "corpo" ou "progresso", com ou sem barra ("/corpo") e em qualquer caixa.</summary>
    public static bool EhLegendaCorpo(string? legenda)
    {
        var l = (legenda ?? "").Trim().TrimStart('/').ToLowerInvariant();
        return l.StartsWith("corpo") || l.StartsWith("progresso");
    }
}

/// <summary>Botões da foto: foto:refeicao|corpo:{entradaId}</summary>
public sealed class CallbackFoto(NutricaoService nutricao, CorpoService corpo) : IFluxoCallback
{
    public string Prefixo => "foto";

    public async Task Executar(ContextoMensagem ctx, string dados, CancellationToken ct)
    {
        var partes = dados.Split(':');
        if (partes.Length != 2 || !long.TryParse(partes[1], out var entradaId)) return;
        var foto = await ctx.Db.Entradas.SingleOrDefaultAsync(e => e.Id == entradaId, ct);
        if (foto?.MidiaCaminho is null || !File.Exists(foto.MidiaCaminho))
        {
            ctx.Responder("Não encontrei essa foto. Mande de novo.");
            return;
        }

        if (partes[0] == "refeicao")
        {
            if (await JaUsada(ctx, entradaId, ct)) return;
            await nutricao.EstimarERascunhar(ctx, foto.MidiaCaminho, null, entradaId, ct);
            // outras fotos do mesmo álbum: cada uma pode ser outra coisa; pergunta de novo
            foreach (var irma in await Album.Irmas(ctx.Db, foto, ct))
                if (!await JaUsada(ctx, irma.Id, ct))
                    ctx.Responder("E esta outra foto do álbum?", Saida.Linha(
                        new Botao("Refeição", $"foto:refeicao:{irma.Id}"),
                        new Botao("Corpo", $"foto:corpo:{irma.Id}")));
        }
        else if (partes[0] == "corpo")
        {
            // a foto do botão e as outras do mesmo álbum (frente, lado e costas mandadas juntas)
            var fotos = new List<Dados.MensagemEntrada> { foto };
            fotos.AddRange(await Album.Irmas(ctx.Db, foto, ct));
            foreach (var f in fotos)
            {
                // clique repetido (ou reprocessamento depois de falha no meio) não duplica
                if (f.MidiaCaminho is null || !File.Exists(f.MidiaCaminho) || await JaUsada(ctx, f.Id, ct)) continue;
                await corpo.RegistrarFoto(ctx, f, ct);
                await ctx.Db.SaveChangesAsync(ct); // a próxima foto do álbum precisa ver esta (pose já feita, hash)
            }
        }
    }

    // refeição descartada não conta: "não identifiquei comida" → "É foto do corpo"
    private static async Task<bool> JaUsada(ContextoMensagem ctx, long entradaId, CancellationToken ct) =>
        await ctx.Db.Refeicoes.AnyAsync(r => r.EntradaId == entradaId && r.Status != Dados.StatusRefeicao.Descartada, ct)
        || await ctx.Db.FotosProgresso.AnyAsync(f => f.EntradaId == entradaId, ct);
}

/// <summary>Fotos do mesmo álbum do Telegram (mesmo media_group_id).</summary>
public static class Album
{
    /// <summary>Fotos do álbum que chegaram antes desta.</summary>
    public static Task<List<Dados.MensagemEntrada>> Anteriores(Dados.AppDbContext db, Dados.MensagemEntrada foto, CancellationToken ct) =>
        db.Entradas.Where(e => e.MidiaGrupo != null && e.MidiaGrupo == foto.MidiaGrupo && e.Tipo == "foto" && e.Id < foto.Id)
            .OrderBy(e => e.Id).ToListAsync(ct);

    /// <summary>As outras fotos do álbum, antes e depois desta.</summary>
    public static async Task<List<Dados.MensagemEntrada>> Irmas(Dados.AppDbContext db, Dados.MensagemEntrada foto, CancellationToken ct) =>
        foto.MidiaGrupo is null
            ? []
            : await db.Entradas.Where(e => e.MidiaGrupo == foto.MidiaGrupo && e.Tipo == "foto" && e.Id != foto.Id)
                .OrderBy(e => e.Id).ToListAsync(ct);
}

/// <summary>
/// Texto livre: primeiro vê se há conversa em andamento (ex.: correção de refeição); senão, o roteador (ADR 0004)
/// decide entre rascunho de refeição, comando sugerido ou conversa com o agente geral.
/// </summary>
public sealed class FluxoTextoLivre(NutricaoService nutricao, Ingles.InglesService ingles, IAiEngine ia, RoteadorIa roteador) : IFluxoTextoLivre
{
    public async Task Executar(ContextoMensagem ctx, CancellationToken ct)
    {
        var perfil = await Perfis.Obter(ctx.Db, ct);
        var texto = ctx.Entrada.Texto ?? "";

        if (perfil.EstadoConversa?.StartsWith("corrigir_refeicao:") == true
            && long.TryParse(perfil.EstadoConversa.Split(':')[1], out var refeicaoId))
        {
            perfil.EstadoConversa = null;
            await nutricao.Corrigir(ctx, refeicaoId, texto, ct);
            return;
        }

        // /perfil em conversa (C2.02)
        if (Corpo.PerfilConversa.Ler(perfil.EstadoConversa) is { } rascunho)
        {
            await Corpo.PerfilFluxo.Responder(ctx, perfil, rascunho, texto, ct);
            return;
        }

        // resposta da lição de inglês (texto livre enquanto a lição espera resposta).
        // Mensagem curta ("Ok", "valeu") não é a resposta: vai para a conversa e a lição continua esperando.
        if (perfil.EstadoConversa?.StartsWith(Ingles.InglesService.EstadoResposta) == true
            && Ingles.InglesService.PareceResposta(texto)
            && long.TryParse(perfil.EstadoConversa[Ingles.InglesService.EstadoResposta.Length..], out var licaoId))
        {
            perfil.EstadoConversa = null;
            await ingles.Corrigir(ctx, licaoId, texto, ct);
            return;
        }

        var destino = RoteadorIa.PrecisaRotear(texto)
            ? RoteadorIa.Decidir(await roteador.Classificar(texto, ctx.Entrada.CorrelacaoId, ct), texto)
            : new DestinoTexto.Conversa(null, null);
        switch (destino)
        {
            case DestinoTexto.Refeicao:
                await nutricao.EstimarERascunhar(ctx, null, texto, ctx.Entrada.Id, ct);
                break;
            case DestinoTexto.Sugestao s:
                ctx.Responder(s.Texto);
                break;
            case DestinoTexto.Conversa c:
                var r = await ia.Executar(new PedidoIa("geral", texto,
                    Contexto: c.Dominio is null ? null : new { assunto = c.Dominio, intencao = c.Intencao },
                    CorrelacaoId: ctx.Entrada.CorrelacaoId, AgenteTom: RoteadorIa.AgenteDoTom(c.Dominio)), ct);
                ctx.Responder(r.Texto);
                break;
        }
    }
}
