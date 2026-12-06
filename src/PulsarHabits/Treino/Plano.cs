using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PulsarHabits.Dados;
using PulsarHabits.IA;
using PulsarHabits.Telegram;

namespace PulsarHabits.Treino;

// ---- contrato com o agente Treino, tarefa "gerar_plano" (C2.10)

public sealed class PlanoGerado
{
    public List<DiaPlano> Dias { get; set; } = [];
    public string? Progressao { get; set; }
    public string? Observacoes { get; set; }
}

public sealed class DiaPlano
{
    /// <summary>seg | ter | qua | qui | sex | sab | dom</summary>
    public string Dia { get; set; } = "";
    public string? Titulo { get; set; }
    public List<ExercicioPlano>? Exercicios { get; set; } = [];
    public BoxePlano? Boxe { get; set; }
}

public sealed class ExercicioPlano
{
    public string Codigo { get; set; } = "";
    public int Series { get; set; }
    public int RepMin { get; set; }
    public int RepMax { get; set; }
    public int? DescansoS { get; set; }
}

public sealed class BoxePlano
{
    public int Rounds { get; set; }
    public double MinutosPorRound { get; set; }
    public string? Foco { get; set; }
}

/// <summary>
/// Regras do plano semanal (C2.10), puras sobre o JSON do agente. O sistema só grava plano que passa em todas:
/// musculação 3–4 dias (o número do perfil, se estiver nessa faixa), boxe pelo menos 1 dia, 1 dia de descanso,
/// cada grupo principal 2+ dias e 10+ séries na semana, exercício só do catálogo, faixa de repetições para a progressão.
/// </summary>
public static class RegrasPlano
{
    public static readonly string[] Dias = ["seg", "ter", "qua", "qui", "sex", "sab", "dom"];
    public static readonly string[] GruposPrincipais = ["peito", "costas", "ombros", "biceps", "triceps", "pernas"];
    public const int SeriesMinimasPorGrupo = 10;
    public const int DiasMinimosPorGrupo = 2;
    public const int MaxSeriesPorDia = 30;
    /// <summary>Faixa mínima (rep_max − rep_min) para a progressão dupla; core fica de fora (prancha, abdominal).</summary>
    public const int FaixaMinima = 2;

    public static DayOfWeek DiaDaSemana(string dia) => (DayOfWeek)((Array.IndexOf(Dias, dia) + 1) % 7);
    public static string Sigla(DayOfWeek d) => Dias[((int)d + 6) % 7];

    public static IEnumerable<ExercicioPlano> Exercicios(DiaPlano d) => d.Exercicios ?? [];
    public static bool TemMusculacao(DiaPlano d) => Exercicios(d).Any();
    public static bool TemBoxe(DiaPlano d) => d.Boxe is { Rounds: > 0 };
    public static bool Descanso(DiaPlano d) => !TemMusculacao(d) && !TemBoxe(d);

    /// <summary>Faixa de dias de musculação aceita: o do perfil, se estiver entre 3 e 4; senão 3 a 4.</summary>
    public static (int Min, int Max) DiasMusculacao(int? diasPerfil) =>
        diasPerfil is >= 3 and <= 4 ? (diasPerfil.Value, diasPerfil.Value) : (3, 4);

    /// <summary>Séries semanais e dias por grupo, pelo grupo do catálogo (não pelo que o agente disse).</summary>
    public static Dictionary<string, (int Series, int Dias)> VolumePorGrupo(PlanoGerado p, Catalogo c)
    {
        var r = new Dictionary<string, (int Series, int Dias)>();
        foreach (var d in p.Dias)
            foreach (var g in Exercicios(d).Select(e => (c.Codigo(e.Codigo)?.Grupo, e.Series))
                         .Where(x => x.Grupo is not null).GroupBy(x => x.Grupo!))
            {
                var atual = r.GetValueOrDefault(g.Key);
                r[g.Key] = (atual.Series + g.Sum(x => x.Series), atual.Dias + 1);
            }
        return r;
    }

    /// <summary>Lista de problemas; vazia = plano válido.</summary>
    public static List<string> Validar(PlanoGerado p, Catalogo c, int? diasPerfil)
    {
        var erros = new List<string>();
        var dias = p.Dias.Select(d => d.Dia).ToList();
        if (dias.Count != 7 || dias.Distinct().Count() != 7 || dias.Any(d => !Dias.Contains(d)))
            erros.Add("o plano precisa ter os 7 dias (seg a dom), cada um uma vez");

        foreach (var d in p.Dias)
        {
            foreach (var e in Exercicios(d))
            {
                var ex = c.Codigo(e.Codigo);
                if (ex is null) { erros.Add($"{d.Dia}: código '{e.Codigo}' não está no catálogo"); continue; }
                if (e.Series is < 1 or > 6) erros.Add($"{d.Dia}: {ex.Nome} com {e.Series} séries (use 1 a 6)");
                if (e.RepMin < 1 || e.RepMax > 30 || e.RepMin > e.RepMax)
                    erros.Add($"{d.Dia}: {ex.Nome} com repetições {e.RepMin}–{e.RepMax} (use 1 a 30, mínimo ≤ máximo)");
                else if (ex.Grupo != "core" && e.RepMax - e.RepMin < FaixaMinima)
                    erros.Add($"{d.Dia}: {ex.Nome} precisa de faixa de repetições (ex.: 8–12) para a progressão de carga");
            }
            var series = Exercicios(d).Sum(e => e.Series);
            if (series > MaxSeriesPorDia) erros.Add($"{d.Dia}: {series} séries no dia (máximo {MaxSeriesPorDia})");
            if (d.Boxe is { } b && (b.Rounds is < 1 or > 15 || b.MinutosPorRound is < 1 or > 5))
                erros.Add($"{d.Dia}: boxe com {b.Rounds} rounds de {b.MinutosPorRound} min (use 1 a 15 rounds de 1 a 5 min)");
        }

        var (min, max) = DiasMusculacao(diasPerfil);
        var musc = p.Dias.Count(TemMusculacao);
        if (musc < min || musc > max)
            erros.Add(min == max ? $"musculação em {musc} dias; o perfil pede {min}" : $"musculação em {musc} dias; use de {min} a {max}");
        if (!p.Dias.Any(TemBoxe)) erros.Add("falta boxe: pelo menos 1 dia");
        if (!p.Dias.Any(Descanso)) erros.Add("falta 1 dia de descanso");

        var volume = VolumePorGrupo(p, c);
        foreach (var g in GruposPrincipais)
        {
            var (s, n) = volume.GetValueOrDefault(g);
            if (n < DiasMinimosPorGrupo) erros.Add($"{g}: treinado em {n} dia(s); precisa de {DiasMinimosPorGrupo}");
            if (s < SeriesMinimasPorGrupo) erros.Add($"{g}: {s} séries na semana; precisa de {SeriesMinimasPorGrupo}+");
        }
        return erros;
    }
}

public sealed record CargaSugerida(double? CargaKg, int RepeticoesAlvo, string Texto);

/// <summary>
/// Progressão dupla (C2.10): mantém a carga e sobe as repetições até o topo da faixa; bateu o topo,
/// sobe a carga (2,5 kg; 5 kg em pernas e glúteos) e volta ao início da faixa. Regra pura.
/// </summary>
public static class ProgressaoCarga
{
    public static double Incremento(string grupo) => grupo is "pernas" or "gluteos" ? 5 : 2.5;

    public static CargaSugerida Sugerir(MelhorSerie? ultima, int repMin, int repMax, string grupo)
    {
        var ci = CultureInfo.GetCultureInfo("pt-BR");
        if (ultima is null)
            return new(null, repMin, $"primeira vez: carga que deixe 2 repetições de sobra em {repMin}");
        if (ultima.Repeticoes >= repMax)
        {
            var nova = ultima.CargaKg + Incremento(grupo);
            return new(nova, repMin, string.Format(ci, "última {0:0.#} kg x{1} (topo da faixa) → subir para {2:0.#} kg x{3}",
                ultima.CargaKg, ultima.Repeticoes, nova, repMin));
        }
        var alvo = Math.Max(repMin, ultima.Repeticoes + 1);
        return new(ultima.CargaKg, alvo, string.Format(ci, "última {0:0.#} kg x{1} → {0:0.#} kg x{2}", ultima.CargaKg, ultima.Repeticoes, alvo));
    }
}

/// <summary>Texto do treino do dia a partir do plano e do histórico. Regra pura.</summary>
public static class TreinoDoDia
{
    public static DiaPlano? Do(PlanoGerado p, DayOfWeek dia) => p.Dias.FirstOrDefault(d => d.Dia == RegrasPlano.Sigla(dia));

    /// <summary>"Superior A (Supino reto barra, Remada curvada barra, +4)" para o bom-dia; null se é descanso.</summary>
    public static string? Curto(DiaPlano? d, Catalogo c)
    {
        if (d is null || RegrasPlano.Descanso(d)) return null;
        var nomes = RegrasPlano.Exercicios(d).Select(e => c.Codigo(e.Codigo)?.Nome ?? e.Codigo).ToList();
        var partes = nomes.Take(2).ToList();
        if (nomes.Count > 2) partes.Add($"+{nomes.Count - 2}");
        if (RegrasPlano.TemBoxe(d)) partes.Add($"boxe {d.Boxe!.Rounds} rounds");
        return $"{Titulo(d)} ({string.Join(", ", partes)})";
    }

    private static string Titulo(DiaPlano d) =>
        !string.IsNullOrWhiteSpace(d.Titulo) ? d.Titulo! : RegrasPlano.TemMusculacao(d) ? "Musculação" : "Boxe";

    private static string Boxe(BoxePlano b) =>
        string.Format(CultureInfo.GetCultureInfo("pt-BR"), "boxe {0} rounds de {1:0.#} min", b.Rounds, b.MinutosPorRound)
        + (string.IsNullOrWhiteSpace(b.Foco) ? "" : $" ({b.Foco})");

    public static string Texto(PlanoGerado p, DayOfWeek dia, Catalogo c, IReadOnlyList<ResumoDia> historico)
    {
        var d = Do(p, dia);
        var sigla = RegrasPlano.Sigla(dia);
        if (d is null || RegrasPlano.Descanso(d))
        {
            var proximo = Enumerable.Range(1, 6).Select(i => Do(p, (DayOfWeek)(((int)dia + i) % 7)))
                .FirstOrDefault(x => x is not null && !RegrasPlano.Descanso(x));
            return $"Hoje ({sigla}) é descanso no plano." + (proximo is null ? "" : $" Próximo: {proximo.Dia}, {Titulo(proximo)}.");
        }

        var ci = CultureInfo.GetCultureInfo("pt-BR");
        var sb = new StringBuilder($"Treino de hoje ({sigla}): {Titulo(d)}\n");
        var comando = new List<string>();
        foreach (var e in RegrasPlano.Exercicios(d))
        {
            var ex = c.Codigo(e.Codigo);
            var nome = ex?.Nome ?? e.Codigo;
            var s = ProgressaoCarga.Sugerir(Progressao.UltimaMelhor(nome, historico), e.RepMin, e.RepMax, ex?.Grupo ?? "");
            sb.AppendLine($"• {nome} {e.Series}x{e.RepMin}–{e.RepMax}" + (e.DescansoS is { } ds ? $", descanso {ds}s" : "") + $" · {s.Texto}");
            comando.Add(string.Format(ci, "{0} {1}x{2}", nome, e.Series, s.RepeticoesAlvo) + (s.CargaKg is { } kg ? string.Format(ci, " {0:0.#}kg", kg) : ""));
        }
        if (RegrasPlano.TemBoxe(d))
        {
            sb.AppendLine("• " + char.ToUpper(Boxe(d.Boxe!)[0]) + Boxe(d.Boxe!)[1..]);
            comando.Add(string.Format(ci, "boxe {0} rounds de {1:0.#} min", d.Boxe!.Rounds, d.Boxe.MinutosPorRound));
        }
        sb.AppendLine("Depois, ajuste e envie:");
        sb.Append("/treinei " + string.Join(", ", comando));
        return sb.ToString();
    }

    /// <summary>Uma linha por dia, para o /plano.</summary>
    public static string Semana(PlanoTreino registro, PlanoGerado p, Catalogo c)
    {
        var sb = new StringBuilder($"Plano v{registro.Versao} (desde {Horario.ParaLocal(registro.CriadoEm):dd/MM}):\n");
        foreach (var sigla in RegrasPlano.Dias)
        {
            var d = p.Dias.FirstOrDefault(x => x.Dia == sigla);
            if (d is null || RegrasPlano.Descanso(d)) { sb.AppendLine($"{sigla} — descanso"); continue; }
            var partes = new List<string>();
            if (RegrasPlano.TemMusculacao(d))
                partes.Add($"{RegrasPlano.Exercicios(d).Count()} exercícios, {RegrasPlano.Exercicios(d).Sum(e => e.Series)} séries");
            if (RegrasPlano.TemBoxe(d)) partes.Add(Boxe(d.Boxe!));
            sb.AppendLine($"{sigla} — {Titulo(d)}: {string.Join(" + ", partes)}");
        }
        var volume = RegrasPlano.VolumePorGrupo(p, c);
        sb.AppendLine("Séries na semana: " + string.Join(" · ", volume.OrderByDescending(v => v.Value.Series).Select(v => $"{v.Key} {v.Value.Series}")));
        sb.AppendLine("Progressão: mesma carga até o topo da faixa de repetições; bateu, sobe 2,5 kg (5 kg em pernas). O /treino mostra a carga de hoje.");
        if (!string.IsNullOrWhiteSpace(p.Observacoes)) sb.AppendLine(p.Observacoes!.Trim());
        sb.Append("Novo plano: /plano novo [pedido, ex.: mais ombro, sem agachamento]");
        return sb.ToString();
    }
}

/// <summary>Plano gravado e versionado em treino.plano: o ativo é o último gerado.</summary>
public static class PlanoServico
{
    public static async Task<(PlanoTreino Registro, PlanoGerado Plano)?> Ativo(AppDbContext db, CancellationToken ct)
    {
        var r = await db.Planos.Where(p => p.Ativo).OrderByDescending(p => p.Versao).FirstOrDefaultAsync(ct);
        return r is null ? null : (r, Ler(r.Json));
    }

    public static PlanoGerado Ler(string json) => JsonSerializer.Deserialize<PlanoGerado>(json, JsonResposta.Opcoes)!;

    /// <summary>Dias de treino (musculação ou boxe) do plano ativo; null sem plano.</summary>
    public static async Task<IReadOnlySet<DayOfWeek>?> DiasDeTreino(AppDbContext db, CancellationToken ct) =>
        await Ativo(db, ct) is { } a
            ? a.Plano.Dias.Where(d => !RegrasPlano.Descanso(d) && RegrasPlano.Dias.Contains(d.Dia))
                .Select(d => RegrasPlano.DiaDaSemana(d.Dia)).ToHashSet()
            : null;

    public static async Task<PlanoTreino> Gravar(AppDbContext db, PlanoGerado plano, string? pedido, CancellationToken ct)
    {
        var anteriores = await db.Planos.Where(p => p.Ativo).ToListAsync(ct);
        foreach (var a in anteriores) a.Ativo = false;
        var versao = (await db.Planos.MaxAsync(p => (int?)p.Versao, ct) ?? 0) + 1;
        var r = new PlanoTreino
        {
            Versao = versao, CriadoEm = DateTime.UtcNow, Ativo = true, Pedido = pedido,
            Json = JsonSerializer.Serialize(plano, JsonResposta.Opcoes),
        };
        db.Planos.Add(r);
        return r;
    }

    /// <summary>Pede o plano ao agente; se vier fora das regras, devolve os problemas e pede uma correção. Até 2 chamadas.</summary>
    public static async Task<(PlanoGerado? Plano, List<string> Problemas)> Gerar(
        IAiEngine ia, AppDbContext db, Catalogo catalogo, string? pedido, string? correlacao, CancellationToken ct)
    {
        var perfil = await Perfis.Obter(db, ct);
        var atual = await Ativo(db, ct);
        var (min, max) = RegrasPlano.DiasMusculacao(perfil.DiasTreinoSemana);
        var contexto = new Dictionary<string, object?>
        {
            ["perfil"] = new { dias_musculacao = min == max ? $"{min}" : $"{min} a {max}", local = perfil.LocalTreino ?? "academia",
                idade = perfil.Idade, peso_kg = perfil.PesoKg, fase = perfil.Fase },
            ["regras"] = new
            {
                grupos_principais = RegrasPlano.GruposPrincipais,
                dias_por_grupo_min = RegrasPlano.DiasMinimosPorGrupo,
                series_semanais_por_grupo_min = RegrasPlano.SeriesMinimasPorGrupo,
                series_por_dia_max = RegrasPlano.MaxSeriesPorDia,
                boxe_dias_min = 1, descanso_dias_min = 1,
            },
            ["catalogo_exercicios"] = catalogo.ParaContexto(),
            ["plano_atual"] = atual is { } a ? a.Registro.Json : null,
        };
        var prompt = "Tarefa \"gerar_plano\". Pedido do usuário: " + (string.IsNullOrWhiteSpace(pedido) ? "nenhum" : pedido)
                     + "\nResponda em JSON no formato definido.";

        List<string> problemas = [];
        for (var tentativa = 1; tentativa <= 2; tentativa++)
        {
            var r = await ia.Executar(new PedidoIa("treino", prompt, contexto, CorrelacaoId: correlacao,
                EsquemaJson: Esquemas.PlanoGerado, TimeoutSegundos: 300), ct);
            var plano = JsonResposta.Ler<PlanoGerado>(r);
            problemas = RegrasPlano.Validar(plano, catalogo, perfil.DiasTreinoSemana);
            if (problemas.Count == 0) return (plano, []);
            contexto["plano_recusado"] = JsonSerializer.Serialize(plano, JsonResposta.Opcoes);
            contexto["problemas"] = problemas;
            prompt = "Tarefa \"gerar_plano\". O sistema recusou o plano em `plano_recusado` pelos `problemas` do CONTEXTO. "
                     + "Corrija só o necessário e devolva o plano completo. Pedido do usuário: "
                     + (string.IsNullOrWhiteSpace(pedido) ? "nenhum" : pedido) + "\nResponda em JSON no formato definido.";
        }
        return (null, problemas);
    }
}

/// <summary>/plano — plano semanal ativo; /plano novo [pedido] gera e grava uma nova versão.</summary>
public sealed class ComandoPlano(IAiEngine ia) : IComando
{
    public string Nome => "plano";
    public string Ajuda => "/plano [novo <pedido>] — plano semanal de treino (boxe + musculação); o treino do dia está em /treino";

    public async Task Executar(ContextoMensagem ctx, string argumentos, CancellationToken ct)
    {
        var arg = argumentos.Trim();
        var catalogo = CatalogoExercicios.Com(await ExerciciosIncluidos.Carregar(ctx.Db, ct));
        if (arg.Equals("novo", StringComparison.OrdinalIgnoreCase) || arg.StartsWith("novo ", StringComparison.OrdinalIgnoreCase))
        {
            var perfil = await Perfis.Obter(ctx.Db, ct);
            if (perfil.DiasTreinoSemana is null)
            {
                ctx.Responder("Antes do plano preciso do seu perfil (dias de musculação e local). Use /perfil.");
                return;
            }
            var pedido = arg.Length > 4 ? arg[5..].Trim() : null;
            var (plano, problemas) = await PlanoServico.Gerar(ia, ctx.Db, catalogo, pedido, ctx.Entrada.CorrelacaoId, ct);
            if (plano is null)
            {
                ctx.Responder("Não gravei: o plano gerado saiu fora das regras duas vezes.\n• " + string.Join("\n• ", problemas.Take(6))
                              + "\nTente de novo com /plano novo. O plano anterior continua valendo.");
                return;
            }
            var registro = await PlanoServico.Gravar(ctx.Db, plano, pedido, ct);
            ctx.Responder("Plano novo gravado.\n" + TreinoDoDia.Semana(registro, plano, catalogo));
            return;
        }

        if (await PlanoServico.Ativo(ctx.Db, ct) is not { } a)
        {
            ctx.Responder("Ainda não há plano de treino. Gere com /plano novo (pode pedir algo, ex.: /plano novo boxe no sábado).");
            return;
        }
        ctx.Responder(TreinoDoDia.Semana(a.Registro, a.Plano, catalogo));
    }
}
