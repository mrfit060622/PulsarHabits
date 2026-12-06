using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using PulsarHabits.Dados;
using PulsarHabits.IA;
using PulsarHabits.Telegram;

namespace PulsarHabits.Treino;

public sealed class TreinoInterpretado
{
    public List<ExercicioInterpretado> Exercicios { get; set; } = [];
    /// <summary>Um item por bloco de boxe ("3 rounds de técnica e 4 no saco" = 2 blocos). C2.09.</summary>
    public List<BoxeInterpretado>? Boxe { get; set; }
    public int? DuracaoMin { get; set; }
    [System.Text.Json.Serialization.JsonPropertyName("esforco_1a10")] // snake_case automático daria "esforco1a10"
    public int? Esforco1a10 { get; set; }
    public string? Duvidas { get; set; }
}

public sealed class ExercicioInterpretado
{
    public string Exercicio { get; set; } = "";
    /// <summary>Nome do exercício exatamente como o usuário escreveu.</summary>
    public string? NomeEscrito { get; set; }
    /// <summary>Código do catálogo que a IA acha que o usuário quis dizer.</summary>
    public string? Codigo { get; set; }
    public List<string>? Alternativas { get; set; }
    public string Grupo { get; set; } = "";
    public int Series { get; set; } = 1;
    public int? Repeticoes { get; set; }
    public double? CargaKg { get; set; }
}

public sealed class BoxeInterpretado
{
    public int? Rounds { get; set; }
    public double? MinutosPorRound { get; set; }
    public string? Foco { get; set; }
    [System.Text.Json.Serialization.JsonPropertyName("esforco_1a10")]
    public int? Esforco1a10 { get; set; }
}

/// <summary>/treinei supino 3x8 60kg, remada 4x10 50, boxe 6 rounds de 3 min</summary>
public sealed class ComandoTreinei(IAiEngine ia) : IComando
{
    public string Nome => "treinei";
    public string Ajuda => "/treinei <descrição> — registra o treino com o nome padrão (veja /exercicios); carga é o total (ex.: Supino reto barra 3x8 60kg, Rosca martelo 4x10 24kg, boxe 6 rounds)";

    public async Task Executar(ContextoMensagem ctx, string argumentos, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(argumentos))
        {
            ctx.Responder("Ex.: /treinei Supino reto barra 3x8 60kg, Remada baixa polia 4x10 50kg, boxe 6 rounds de 3 min\nNomes padrão: /exercicios");
            return;
        }

        var catalogo = CatalogoExercicios.Com(await ExerciciosIncluidos.Carregar(ctx.Db, ct));
        var t = await Interpretar(ia, catalogo, argumentos, ctx.Entrada.CorrelacaoId, ct);

        var boxe = (t.Boxe ?? []).Where(b => b.Rounds is > 0).ToList();
        if (t.Exercicios.Count == 0 && boxe.Count == 0)
        {
            ctx.Responder("Não entendi o treino. " + t.Duvidas + "\nEx.: /treinei Supino reto barra 3x8 60kg");
            return;
        }

        // Só grava com o nome padrão; senão devolve o comando corrigido para o usuário confirmar.
        var validacao = ValidacaoTreino.Validar(t, catalogo);
        if (!validacao.Ok)
        {
            ctx.Responder(validacao.MensagemCorrecao!);
            return;
        }

        var hoje = Horario.HojeLocal;
        var novas = validacao.Exercicios.Select(v => new SerieTreino
        {
            Exercicio = v.Padrao.Nome,
            Grupo = v.Padrao.Grupo,
            Series = Math.Max(1, v.Original.Series),
            Repeticoes = v.Original.Repeticoes,
            CargaKg = v.Original.CargaKg,
        }).ToList();

        // C2.08: recorde = melhor 1RM estimado de toda a história do exercício (antes de gravar as novas)
        var nomes = novas.Select(s => s.Exercicio).Distinct().ToList();
        var historico = (await ctx.Db.Series.Where(s => nomes.Contains(s.Exercicio))
                .Join(ctx.Db.SessoesTreino, s => s.SessaoId, x => x.Id, (s, x) => new { x.DiaLocal, Serie = s })
                .ToListAsync(ct))
            .Select(x => (x.DiaLocal, x.Serie));
        var recordes = RecordePessoal.Detectar(novas, historico);

        // Um treino por dia: vários /treinei no mesmo dia somam na mesma sessão.
        var sessao = await ctx.Db.SessoesTreino.Include(s => s.Series)
            .Where(s => s.DiaLocal == hoje)
            .OrderBy(s => s.RegistradaEm)
            .FirstOrDefaultAsync(ct);
        var textoAnterior = sessao?.TextoOriginal; // para o /desfazer: null = este /treinei cria a sessão do dia
        if (sessao is null)
        {
            sessao = new SessaoTreino
            {
                RegistradaEm = DateTime.UtcNow,
                DiaLocal = hoje,
                TextoOriginal = argumentos,
                EntradaId = ctx.Entrada.Id,
            };
            ctx.Db.SessoesTreino.Add(sessao);
        }
        else
        {
            sessao.TextoOriginal += "; " + argumentos;
        }
        sessao.Series.AddRange(novas);
        sessao.DuracaoMin = SomarOuManter(sessao.DuracaoMin, t.DuracaoMin);
        sessao.Esforco = t.Esforco1a10 ?? sessao.Esforco;
        // C2.09: um bloco por trecho de boxe; foco no vocabulário fixo, esforço do bloco ou do treino
        var blocos = boxe.Select(b => new BoxeBloco
        {
            Sessao = sessao,
            Rounds = b.Rounds!.Value,
            MinutosPorRound = b.MinutosPorRound is > 0 ? b.MinutosPorRound : null,
            Foco = FocoBoxe.Normalizar(b.Foco),
            Esforco = b.Esforco1a10 is >= 1 and <= 10 ? b.Esforco1a10 : t.Esforco1a10 is >= 1 and <= 10 ? t.Esforco1a10 : null,
        }).ToList();
        var roundsNovos = blocos.Sum(b => b.Rounds);
        if (roundsNovos > 0) sessao.BoxeRounds = (sessao.BoxeRounds ?? 0) + roundsNovos;
        sessao.BoxeMinPorRound = blocos.LastOrDefault(b => b.MinutosPorRound is not null)?.MinutosPorRound ?? sessao.BoxeMinPorRound;
        sessao.BoxeFoco = blocos.LastOrDefault(b => b.Foco is not null)?.Foco ?? sessao.BoxeFoco;
        // o que este /treinei somou à sessão, para o /desfazer
        var registro = new RegistroTreinei
        {
            Sessao = sessao,
            RegistradoEm = DateTime.UtcNow,
            Texto = argumentos,
            TextoAnterior = textoAnterior,
            BoxeRounds = roundsNovos,
            EntradaId = ctx.Entrada.Id,
            Series = novas,
            Boxe = blocos,
        };
        ctx.Db.RegistrosTreinei.Add(registro);
        ctx.Db.Recordes.AddRange(recordes.Select(n => new Recorde
        {
            Registro = registro, DiaLocal = hoje, Exercicio = n.Exercicio, CargaKg = n.Hoje.CargaKg,
            Repeticoes = n.Hoje.Repeticoes, UmRmKg = n.Hoje.ForcaEstimada, UmRmAnteriorKg = n.Anterior.ForcaEstimada,
        }));

        var ci = CultureInfo.GetCultureInfo("pt-BR");
        var sb = new StringBuilder("Treino registrado (errou? /desfazer):\n");
        foreach (var s in novas)
            sb.AppendLine(string.Format(ci, "• {0}: {1}x{2}{3}", s.Exercicio, s.Series, s.Repeticoes?.ToString() ?? "?",
                s.CargaKg is { } c ? string.Format(ci, " com {0:0.#} kg", c) : ""));
        foreach (var b in blocos) sb.AppendLine("• Boxe: " + BoxeTexto.Bloco(b));
        if (blocos.Any(b => b.MinutosPorRound is null))
            sb.AppendLine("Tempo de round não informado; da próxima vez: boxe 6 rounds de 3 min.");
        if (!string.IsNullOrWhiteSpace(t.Duvidas)) sb.AppendLine("Dúvida: " + t.Duvidas);
        foreach (var n in recordes) sb.AppendLine(RecordePessoal.Texto(n));

        var anteriores = await HistoricoTreino.DiasAnteriores(ctx.Db, hoje, ct);
        var resumo = ResumoTreino.Resumir(hoje, [sessao]);
        sb.AppendLine().Append(ResumoTreino.Texto(resumo, ResumoTreino.Comparar(resumo, anteriores)));
        if (Progressao.Texto(Progressao.Calcular(resumo, anteriores)) is { } progresso)
            sb.AppendLine().AppendLine().Append(progresso);

        // foco ou esforço faltando: pergunta por botões (precisa do Id do registro)
        IReadOnlyList<IReadOnlyList<Botao>>? botoes = null;
        if (blocos.Count > 0)
        {
            await ctx.Db.SaveChangesAsync(ct);
            var (pergunta, b) = BoxeTexto.Perguntas(registro.Id, blocos);
            if (pergunta is not null) { sb.AppendLine().AppendLine().Append(pergunta); botoes = b; }
        }
        ctx.Responder(sb.ToString().TrimEnd(), botoes);
    }

    /// <summary>Texto livre → treino interpretado pelo agente. Usado pelo /treinei e pelo aceite (--aceite-treinei).</summary>
    public static async Task<TreinoInterpretado> Interpretar(IAiEngine ia, Catalogo catalogo, string texto, string? correlacao, CancellationToken ct)
    {
        var r = await ia.Executar(new PedidoIa(
            "treino",
            "Tarefa \"registrar_treino\". Texto do usuário: " + texto + "\nResponda em JSON no formato definido.",
            Contexto: new { catalogo_exercicios = catalogo.ParaContexto() },
            CorrelacaoId: correlacao,
            EsquemaJson: Esquemas.TreinoInterpretado), ct);
        return JsonResposta.Ler<TreinoInterpretado>(r);
    }

    private static int? SomarOuManter(int? atual, int? novo) => novo is null ? atual : (atual ?? 0) + novo;
}

internal static class HistoricoTreino
{
    /// <summary>Resumo por dia dos treinos dos últimos 60 dias, antes de <paramref name="hoje"/>.</summary>
    public static async Task<List<ResumoDia>> DiasAnteriores(AppDbContext db, DateOnly hoje, CancellationToken ct)
    {
        var sessoes = await db.SessoesTreino.Include(s => s.Series)
            .Where(s => s.DiaLocal < hoje && s.DiaLocal >= hoje.AddDays(-60))
            .ToListAsync(ct);
        return sessoes.GroupBy(s => s.DiaLocal).Select(g => ResumoTreino.Resumir(g.Key, g)).ToList();
    }
}

/// <summary>/treino — últimas sessões e séries da semana por grupo.</summary>
public sealed class ComandoTreino : IComando
{
    public string Nome => "treino";
    public string Ajuda => "/treino — treino de hoje do plano com a carga sugerida, últimos treinos e séries da semana por grupo";

    public async Task Executar(ContextoMensagem ctx, string argumentos, CancellationToken ct)
    {
        var hoje = Horario.HojeLocal;
        var desde = hoje.AddDays(-6);
        var sessoes = await ctx.Db.SessoesTreino.Include(s => s.Series)
            .Where(s => s.DiaLocal >= hoje.AddDays(-30))
            .OrderByDescending(s => s.RegistradaEm)
            .ToListAsync(ct);

        // C2.10: treino de hoje do plano, com a carga sugerida pela última vez de cada exercício
        string? doPlano = null;
        if (await PlanoServico.Ativo(ctx.Db, ct) is { } plano)
        {
            var catalogo = CatalogoExercicios.Com(await ExerciciosIncluidos.Carregar(ctx.Db, ct));
            var historico = await HistoricoTreino.DiasAnteriores(ctx.Db, hoje, ct);
            doPlano = TreinoDoDia.Texto(plano.Plano, hoje.DayOfWeek, catalogo, historico);
        }

        if (sessoes.Count == 0)
        {
            ctx.Responder((doPlano is null ? "" : doPlano + "\n\n") + "Nenhum treino registrado ainda. Use /treinei."
                          + (doPlano is null ? " Plano semanal: /plano novo." : ""));
            return;
        }

        // Um bloco por dia: total do dia e comparação com o treino anterior dos mesmos grupos.
        var dias = sessoes.GroupBy(s => s.DiaLocal)
            .Select(g => ResumoTreino.Resumir(g.Key, g))
            .OrderByDescending(d => d.Dia)
            .ToList();
        var sb = new StringBuilder(doPlano is null ? "" : doPlano + "\n\n");
        sb.Append("Últimos treinos:\n");
        foreach (var d in dias.Take(3))
        {
            sb.AppendLine(ResumoTreino.Texto(d, ResumoTreino.Comparar(d, dias)));
            // progressão só no mais recente, para a mensagem não ficar longa
            if (d == dias[0] && Progressao.Texto(Progressao.Calcular(d, dias)) is { } progresso) sb.AppendLine(progresso);
            sb.AppendLine();
        }

        sb.AppendLine("Para repetir o último, copie, ajuste as cargas e envie:");
        sb.AppendLine(ResumoTreino.ComandoParaRepetir(dias[0])).AppendLine();

        var porGrupo = sessoes.Where(s => s.DiaLocal >= desde)
            .SelectMany(s => s.Series)
            .GroupBy(s => string.IsNullOrWhiteSpace(s.Grupo) ? "outros" : s.Grupo)
            .Select(g => $"{g.Key}: {g.Sum(x => x.Series)}")
            .ToList();
        sb.AppendLine("Séries nos últimos 7 dias por grupo (referência para hipertrofia: 10+ por grupo):");
        sb.AppendLine(porGrupo.Count == 0 ? "nenhuma" : string.Join(" · ", porGrupo));
        ctx.Responder(sb.ToString().TrimEnd());
    }
}

/// <summary>Exercícios incluídos pelo usuário (tabela treino.exercicio).</summary>
internal static class ExerciciosIncluidos
{
    public static async Task<List<ExercicioPadrao>> Carregar(AppDbContext db, CancellationToken ct) =>
        (await db.ExerciciosIncluidos.OrderBy(e => e.Nome).ToListAsync(ct))
            .Select(e => new ExercicioPadrao(e.Codigo, e.Nome, e.Grupo))
            .ToList();

    public static void Incluir(AppDbContext db, ExercicioPadrao e) =>
        db.ExerciciosIncluidos.Add(new ExercicioIncluido { Codigo = e.Codigo, Nome = e.Nome, Grupo = e.Grupo, IncluidoEm = DateTime.UtcNow });
}

/// <summary>/exercicios [grupo] — nomes padrão aceitos pelo /treinei. /exercicios incluir Nome[, grupo] — inclui um novo.</summary>
public sealed class ComandoExercicios : IComando
{
    public string Nome => "exercicios";
    public string Ajuda => "/exercicios [grupo] — nomes padrão dos exercícios · /exercicios incluir <nome>[, grupo] — inclui um novo";

    public async Task Executar(ContextoMensagem ctx, string argumentos, CancellationToken ct)
    {
        var catalogo = CatalogoExercicios.Com(await ExerciciosIncluidos.Carregar(ctx.Db, ct));
        var partes = argumentos.Trim().Split(' ', 2, StringSplitOptions.TrimEntries);
        if (CatalogoExercicios.Normalizar(partes[0]) == "incluir")
        {
            var r = InclusaoExercicio.Interpretar(partes.Length > 1 ? partes[1] : "", catalogo);
            if (r.Novo is not null) ExerciciosIncluidos.Incluir(ctx.Db, r.Novo);
            ctx.Responder(r.Mensagem);
            return;
        }
        ctx.Responder(Texto(argumentos, catalogo));
    }

    public static string Texto(string? grupo, Catalogo? catalogo = null)
    {
        catalogo ??= CatalogoExercicios.Com();
        var filtro = InclusaoExercicio.GrupoValido(grupo);
        if (!string.IsNullOrWhiteSpace(grupo) && filtro is null)
            return "Grupo não encontrado. Grupos: " + string.Join(", ", CatalogoExercicios.Grupos) + ".";
        var grupos = catalogo.Todos.GroupBy(e => e.Grupo)
            .Where(g => filtro is null || g.Key == filtro)
            .OrderBy(g => CatalogoExercicios.Grupos.ToList().IndexOf(g.Key)).ToList();
        var sb = new StringBuilder("Nomes padrão para o /treinei (maiúsculas e acentos não importam):\n");
        foreach (var g in grupos)
            sb.AppendLine($"\n{g.Key}: {string.Join(", ", g.Select(e => e.Nome))}");
        sb.Append("\nFaltou algum? /exercicios incluir <nome>");
        return sb.ToString().TrimEnd();
    }
}
