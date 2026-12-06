using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PulsarHabits.Dados;
using PulsarHabits.IA;
using PulsarHabits.Telegram;

namespace PulsarHabits.Ingles;

// ---------------------------------------------------------------- contrato do agente "ingles"
public sealed class LicaoGerada
{
    public string Tema { get; set; } = "";
    public List<TermoIngles> Vocabulario { get; set; } = [];
    public string Leitura { get; set; } = "";
    public List<string> Perguntas { get; set; } = [];
    public string Escrita { get; set; } = "";
    public string? Dica { get; set; }
}

public sealed class TermoIngles
{
    public string Termo { get; set; } = "";
    public string Significado { get; set; } = "";
    public string? Exemplo { get; set; }
}

public sealed class CorrecaoIngles
{
    public int Nota { get; set; }
    public List<ItemCorrecao> Correcoes { get; set; } = [];
    public string? TextoCorrigido { get; set; }
    public string? Compreensao { get; set; }
    public string? Comentario { get; set; }
    public List<TermoIngles> Cartoes { get; set; } = [];
}

public sealed class ItemCorrecao
{
    public string Original { get; set; } = "";
    public string Corrigido { get; set; } = "";
    public string? Explicacao { get; set; }
}

// ---------------------------------------------------------------- serviço
public sealed class InglesService(IAiEngine ia)
{
    public const string EstadoResposta = "ingles_resposta:";
    public static readonly TimeOnly HorarioPadrao = new(20, 0);
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    /// <summary>Lição do dia: gera uma vez (IA) e reenvia se pedirem de novo. Deixa a conversa esperando a resposta.</summary>
    public async Task EnviarLicaoDoDia(ContextoMensagem ctx, CancellationToken ct)
    {
        var hoje = Horario.HojeLocal;
        var perfil = await Perfis.Obter(ctx.Db, ct);
        var licao = await ctx.Db.LicoesIngles.FirstOrDefaultAsync(l => l.DiaLocal == hoje, ct);

        if (licao?.ConcluidaEm is not null)
        {
            ctx.Responder(await Status(ctx.Db, ct), await BotaoRevisao(ctx.Db, ct));
            return;
        }

        if (licao is null)
        {
            var recentes = await ctx.Db.LicoesIngles.OrderByDescending(l => l.DiaLocal).Take(14).Select(l => l.Tema).ToListAsync(ct);
            var vistos = await ctx.Db.CartoesIngles.OrderByDescending(c => c.Id).Take(150).Select(c => c.Frente).ToListAsync(ct);
            var r = await ia.Executar(new PedidoIa(
                "ingles",
                "Tarefa \"gerar_licao\". Gere a lição de hoje. Responda em JSON no formato definido.",
                Contexto: new { nivel = NivelIngles.Normalizar(perfil.InglesNivel), temas_recentes = recentes, vocabulario_ja_visto = vistos },
                CorrelacaoId: ctx.Entrada.CorrelacaoId,
                EsquemaJson: Esquemas.LicaoGerada), ct);
            var gerada = JsonResposta.Ler<LicaoGerada>(r);
            if (gerada.Vocabulario.Count == 0 || string.IsNullOrWhiteSpace(gerada.Escrita))
                throw new InvalidOperationException("Lição de inglês veio incompleta da IA."); // entrada volta para nova tentativa

            licao = new LicaoIngles
            {
                DiaLocal = hoje,
                Nivel = NivelIngles.Normalizar(perfil.InglesNivel),
                Tema = gerada.Tema,
                ConteudoJson = JsonSerializer.Serialize(gerada, Json),
                EnviadaEm = DateTime.UtcNow,
            };
            ctx.Db.LicoesIngles.Add(licao);
            await ctx.Db.SaveChangesAsync(ct); // precisa do Id para o estado da conversa
        }

        perfil.EstadoConversa = EstadoResposta + licao.Id;
        ctx.Responder(TextoLicao(licao.DiaLocal, licao.Nivel, JsonSerializer.Deserialize<LicaoGerada>(licao.ConteudoJson, Json)!));
    }

    public static string TextoLicao(DateOnly dia, string nivel, LicaoGerada l)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Inglês {dia:dd/MM} · nível {nivel} · {l.Tema}");
        sb.AppendLine().AppendLine("1) Vocabulário (5 min)");
        foreach (var v in l.Vocabulario)
            sb.AppendLine($"• {v.Termo}: {v.Significado}" + (string.IsNullOrWhiteSpace(v.Exemplo) ? "" : $"\n  \"{v.Exemplo}\""));
        sb.AppendLine().AppendLine("2) Leitura (10 min)").AppendLine(l.Leitura);
        for (var i = 0; i < l.Perguntas.Count; i++) sb.AppendLine($"Q{i + 1}. {l.Perguntas[i]}");
        sb.AppendLine().AppendLine("3) Escrita (10 min)").AppendLine(l.Escrita);
        if (!string.IsNullOrWhiteSpace(l.Dica)) sb.AppendLine("Dica: " + l.Dica);
        sb.AppendLine().Append("Responda numa mensagem só, em inglês: as respostas Q1–Q3 e o texto. Depois vem a correção e a revisão dos cartões (5 min).");
        return sb.ToString();
    }

    /// <summary>Corrige a resposta, cria os cartões, ajusta o nível e fecha a lição do dia.</summary>
    /// <summary>Mínimo de palavras para um texto ser tratado como resposta da lição (3 respostas + 5 a 8 frases passam de 40).</summary>
    public const int PalavrasMinimasResposta = 15;

    public static bool PareceResposta(string? texto) =>
        (texto ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length >= PalavrasMinimasResposta;

    public async Task Corrigir(ContextoMensagem ctx, long licaoId, string resposta, CancellationToken ct)
    {
        var licao = await ctx.Db.LicoesIngles.SingleAsync(l => l.Id == licaoId, ct);
        if (licao.ConcluidaEm is not null)
        {
            ctx.Responder("Essa lição já foi corrigida. Veja /ingles status ou revise os cartões.", await BotaoRevisao(ctx.Db, ct));
            return;
        }
        var conteudo = JsonSerializer.Deserialize<LicaoGerada>(licao.ConteudoJson, Json)!;
        var r = await ia.Executar(new PedidoIa(
            "ingles",
            "Tarefa \"corrigir\". Corrija a resposta do aluno a esta lição. Responda em JSON no formato definido.\nResposta do aluno:\n" + resposta,
            Contexto: new { nivel = licao.Nivel, leitura = conteudo.Leitura, perguntas = conteudo.Perguntas, escrita = conteudo.Escrita },
            CorrelacaoId: ctx.Entrada.CorrelacaoId,
            EsquemaJson: Esquemas.CorrecaoIngles), ct);
        var c = JsonResposta.Ler<CorrecaoIngles>(r);

        var agora = DateTime.UtcNow;
        licao.RespostaTexto = resposta;
        licao.CorrecaoJson = JsonSerializer.Serialize(c, Json);
        licao.Nota = Math.Clamp(c.Nota, 0, 10);
        licao.ConcluidaEm = agora;
        licao.Minutos = ProgressoIngles.Minutos(licao.EnviadaEm, agora);

        var novos = await CriarCartoes(ctx.Db, licao, conteudo.Vocabulario, c.Cartoes, ct);

        // nível: só com as notas do nível atual (inclui a de hoje)
        var perfil = await Perfis.Obter(ctx.Db, ct);
        var notas = await ctx.Db.LicoesIngles
            .Where(l => l.Nivel == licao.Nivel && l.Nota != null && l.Id != licao.Id)
            .OrderByDescending(l => l.DiaLocal).Select(l => l.Nota!.Value).ToListAsync(ct);
        notas.Insert(0, licao.Nota.Value);
        var nivelNovo = NivelIngles.Ajustar(licao.Nivel, notas);
        var mudouNivel = nivelNovo != NivelIngles.Normalizar(perfil.InglesNivel);
        perfil.InglesNivel = nivelNovo;

        ctx.Responder(TextoCorrecao(c, licao.Minutos, novos, mudouNivel ? nivelNovo : null), await BotaoRevisao(ctx.Db, ct));
    }

    public static string TextoCorrecao(CorrecaoIngles c, int? minutos, int cartoesNovos, string? nivelNovo)
    {
        var sb = new StringBuilder($"Correção · nota {Math.Clamp(c.Nota, 0, 10)}/10");
        if (minutos is { } m) sb.Append($" · {m} min");
        sb.AppendLine();
        if (!string.IsNullOrWhiteSpace(c.Compreensao)) sb.AppendLine().AppendLine("Leitura: " + c.Compreensao);
        if (c.Correcoes.Count > 0)
        {
            sb.AppendLine().AppendLine("Ajustes:");
            foreach (var x in c.Correcoes)
                sb.AppendLine($"• \"{x.Original}\" → \"{x.Corrigido}\"" + (string.IsNullOrWhiteSpace(x.Explicacao) ? "" : $" ({x.Explicacao})"));
        }
        if (!string.IsNullOrWhiteSpace(c.TextoCorrigido)) sb.AppendLine().AppendLine("Versão corrigida:").AppendLine(c.TextoCorrigido);
        if (!string.IsNullOrWhiteSpace(c.Comentario)) sb.AppendLine().AppendLine(c.Comentario);
        sb.AppendLine().Append($"Lição de hoje feita. {cartoesNovos} cartão(ões) novo(s) para revisar a partir de amanhã.");
        if (nivelNovo is not null) sb.Append($"\nNível ajustado para {nivelNovo} pela média das últimas notas.");
        return sb.ToString();
    }

    /// <summary>Vocabulário da lição + erros da correção viram cartões (sem repetir a frente de um cartão que já existe).</summary>
    internal static async Task<int> CriarCartoes(AppDbContext db, LicaoIngles licao, IEnumerable<TermoIngles> vocabulario,
        IEnumerable<TermoIngles> erros, CancellationToken ct)
    {
        var existentes = (await db.CartoesIngles.Select(c => c.Frente).ToListAsync(ct))
            .Select(Chave).ToHashSet();
        var n = 0;
        foreach (var (t, origem) in vocabulario.Select(v => (v, "vocabulario")).Concat(erros.Take(3).Select(e => (e, "erro"))))
        {
            if (string.IsNullOrWhiteSpace(t.Termo) || string.IsNullOrWhiteSpace(t.Significado) || !existentes.Add(Chave(t.Termo))) continue;
            db.CartoesIngles.Add(new CartaoIngles
            {
                Frente = t.Termo.Trim(),
                Verso = t.Significado.Trim(),
                Exemplo = t.Exemplo?.Trim(),
                Caixa = 1,
                ProximaRevisao = Leitner.PrimeiraRevisao(licao.DiaLocal),
                CriadoEm = DateTime.UtcNow,
                LicaoId = licao.Id,
                Origem = origem,
            });
            n++;
        }
        return n;
    }

    internal static string Chave(string frente) => Treino.CatalogoExercicios.Normalizar(frente).Trim('.', '!', '?');

    public static IQueryable<CartaoIngles> Vencidos(AppDbContext db)
    {
        var hoje = Horario.HojeLocal;
        return db.CartoesIngles.Where(c => c.ProximaRevisao <= hoje);
    }

    public static async Task<IReadOnlyList<IReadOnlyList<Botao>>?> BotaoRevisao(AppDbContext db, CancellationToken ct)
    {
        var n = await Vencidos(db).CountAsync(ct);
        return n == 0 ? null : Saida.Linha(new Botao($"Revisar {Math.Min(n, Leitner.MaximoPorDia)} cartão(ões)", "ing:rev"));
    }

    /// <summary>Próximo cartão vencido (ou fim da revisão). Limite de 20 revisões por dia.</summary>
    public static async Task ProximoCartao(ContextoMensagem ctx, CancellationToken ct)
    {
        var inicioDia = Horario.InicioDoDiaUtc(Horario.HojeLocal);
        var feitasHoje = await ctx.Db.RevisoesCartao.CountAsync(r => r.Em >= inicioDia, ct);
        var cartao = feitasHoje >= Leitner.MaximoPorDia
            ? null
            : await Vencidos(ctx.Db).OrderBy(c => c.ProximaRevisao).ThenBy(c => c.Caixa).ThenBy(c => c.Id).FirstOrDefaultAsync(ct);
        if (cartao is null)
        {
            ctx.Responder(feitasHoje == 0 ? "Nenhum cartão para revisar hoje." : $"Revisão concluída: {feitasHoje} cartão(ões) hoje.");
            return;
        }
        ctx.Responder($"Cartão (caixa {cartao.Caixa}/5):\n{cartao.Frente}\n\nLembra o significado? Pense e toque em Mostrar.",
            Saida.Linha(new Botao("Mostrar", $"ing:ver:{cartao.Id}")));
    }

    public static async Task<string> Status(AppDbContext db, CancellationToken ct)
    {
        var hoje = Horario.HojeLocal;
        var perfil = await Perfis.Obter(db, ct);
        var feitas = await db.LicoesIngles.Where(l => l.ConcluidaEm != null && l.DiaLocal >= hoje.AddDays(-120))
            .Select(l => new { l.DiaLocal, l.Minutos, l.Nota }).ToListAsync(ct);
        var dias = feitas.Select(f => f.DiaLocal).ToList();
        var semana = feitas.Where(f => f.DiaLocal > hoje.AddDays(-7)).ToList();
        var vencidos = await Vencidos(db).CountAsync(ct);
        var total = await db.CartoesIngles.CountAsync(ct);
        var feitaHoje = dias.Contains(hoje);

        var sb = new StringBuilder($"Inglês · nível {NivelIngles.Normalizar(perfil.InglesNivel)} · lembrete às {(perfil.InglesHorario ?? HorarioPadrao):HH\\:mm}\n");
        sb.AppendLine(feitaHoje ? "Hoje: lição feita." : "Hoje: lição pendente (/ingles).");
        sb.AppendLine($"Sequência: {ProgressoIngles.Sequencia(dias, hoje)} dia(s) · semana: {ProgressoIngles.NaSemana(dias, hoje)} de {ProgressoIngles.MetaSemanal} lições"
            + (semana.Sum(s => s.Minutos ?? 0) is > 0 and var min ? $" ({min} min medidos)" : "") + ".");
        var notas = feitas.OrderByDescending(f => f.DiaLocal).Where(f => f.Nota != null).Take(5).Select(f => f.Nota!.Value).ToList();
        if (notas.Count > 0) sb.AppendLine($"Últimas notas: {string.Join(", ", notas)}.");
        sb.Append($"Cartões: {total} no total, {vencidos} para revisar hoje.");
        return sb.ToString();
    }
}

// ---------------------------------------------------------------- comandos e botões
/// <summary>/ingles [revisar | status | horario HH:MM | nivel B2]</summary>
public sealed class ComandoIngles(InglesService ingles) : IComando
{
    public string Nome => "ingles";
    public string Ajuda => "/ingles — lição do dia (30 min) · /ingles revisar · /ingles status · /ingles horario 20:00 · /ingles nivel B1";

    public async Task Executar(ContextoMensagem ctx, string argumentos, CancellationToken ct)
    {
        var partes = argumentos.Trim().Split(' ', 2, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var sub = partes.Length == 0 ? "" : Treino.CatalogoExercicios.Normalizar(partes[0]);
        var valor = partes.Length > 1 ? partes[1] : "";
        var perfil = await Perfis.Obter(ctx.Db, ct);

        switch (sub)
        {
            case "":
                await ingles.EnviarLicaoDoDia(ctx, ct);
                break;
            case "revisar":
                await InglesService.ProximoCartao(ctx, ct);
                break;
            case "status":
                ctx.Responder(await InglesService.Status(ctx.Db, ct), await InglesService.BotaoRevisao(ctx.Db, ct));
                break;
            case "horario":
                if (!TimeOnly.TryParseExact(valor.Replace('h', ':').TrimEnd(':'), ["H:mm", "HH:mm", "H"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var h))
                {
                    ctx.Responder("Use: /ingles horario 20:00");
                    return;
                }
                perfil.InglesHorario = h;
                ctx.Responder($"Lembrete de inglês às {h:HH\\:mm}, todos os dias (só se a lição ainda não foi feita).");
                break;
            case "nivel":
                if (!NivelIngles.Niveis.Contains(valor.Trim().ToUpperInvariant()))
                {
                    ctx.Responder("Use: /ingles nivel A2 | B1 | B2 | C1");
                    return;
                }
                perfil.InglesNivel = NivelIngles.Normalizar(valor);
                ctx.Responder($"Nível {perfil.InglesNivel}. Vale a partir da próxima lição; depois o sistema ajusta pela média das notas.");
                break;
            default:
                ctx.Responder(Ajuda);
                break;
        }
    }
}

/// <summary>Botões: ing:licao | ing:rev | ing:ver:{id} | ing:ok:{id} | ing:err:{id}</summary>
public sealed class CallbackIngles(InglesService ingles) : IFluxoCallback
{
    public string Prefixo => "ing";

    public async Task Executar(ContextoMensagem ctx, string dados, CancellationToken ct)
    {
        var partes = dados.Split(':');
        switch (partes[0])
        {
            case "licao":
                await ingles.EnviarLicaoDoDia(ctx, ct);
                return;
            case "rev":
                await InglesService.ProximoCartao(ctx, ct);
                return;
        }
        if (partes.Length != 2 || !long.TryParse(partes[1], out var id)) return;
        var cartao = await ctx.Db.CartoesIngles.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (cartao is null) return;

        if (partes[0] == "ver")
        {
            ctx.Responder($"{cartao.Frente} = {cartao.Verso}" + (string.IsNullOrWhiteSpace(cartao.Exemplo) ? "" : $"\n\"{cartao.Exemplo}\""),
                Saida.Linha(new Botao("Lembrei", $"ing:ok:{id}"), new Botao("Não lembrei", $"ing:err:{id}")));
            return;
        }
        if (partes[0] is not ("ok" or "err")) return;

        var hoje = Horario.HojeLocal;
        if (cartao.ProximaRevisao > hoje) { await InglesService.ProximoCartao(ctx, ct); return; } // clique repetido
        var (caixa, proxima) = Leitner.Responder(cartao.Caixa, partes[0] == "ok", hoje);
        ctx.Db.RevisoesCartao.Add(new RevisaoCartao
        {
            CartaoId = id, Em = DateTime.UtcNow, Acertou = partes[0] == "ok", CaixaAntes = cartao.Caixa, CaixaDepois = caixa,
        });
        cartao.Caixa = caixa;
        cartao.ProximaRevisao = proxima;
        await ctx.Db.SaveChangesAsync(ct); // a próxima consulta já não pode trazer este cartão
        await InglesService.ProximoCartao(ctx, ct);
    }
}
