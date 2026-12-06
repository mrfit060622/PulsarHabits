using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using PulsarHabits.Dados;
using PulsarHabits.Telegram;

namespace PulsarHabits.Treino;

/// <summary>Foco do boxe (C2.09): vocabulário fixo, para dar para somar por foco. Regra pura.</summary>
public static class FocoBoxe
{
    public static readonly IReadOnlyList<(string Codigo, string Nome)> Todos =
    [
        ("tecnica", "Técnica"), ("saco", "Saco"), ("manopla", "Manopla"), ("sparring", "Sparring"), ("sombra", "Sombra"),
    ];

    private static readonly (string Termo, string Codigo)[] Sinonimos =
    [
        ("tecnica", "tecnica"), ("fundamento", "tecnica"), ("drill", "tecnica"), ("aula", "tecnica"),
        ("saco", "saco"), ("pancada", "saco"), ("bag", "saco"),
        ("manopla", "manopla"), ("aparador", "manopla"), ("pad", "manopla"), ("luva de foco", "manopla"),
        ("sparring", "sparring"), ("luta", "sparring"), ("combate", "sparring"),
        ("sombra", "sombra"), ("shadow", "sombra"),
    ];

    /// <summary>Código do foco, ou null se o texto não disser nenhum conhecido.</summary>
    public static string? Normalizar(string? texto)
    {
        var t = CatalogoExercicios.Normalizar(texto);
        if (t.Length == 0) return null;
        if (Todos.Any(f => f.Codigo == t)) return t;
        return Sinonimos.Where(s => t.Contains(s.Termo)).Select(s => s.Codigo).FirstOrDefault();
    }

    public static string Nome(string? codigo) =>
        Todos.FirstOrDefault(f => f.Codigo == codigo).Nome?.ToLowerInvariant() ?? "sem foco";
}

/// <summary>Texto de um bloco: "6 rounds de 3 min, saco, esforço 8".</summary>
public static class BoxeTexto
{
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    public static string Bloco(BoxeBloco b)
    {
        var s = string.Format(Br, "{0} rounds", b.Rounds);
        if (b.MinutosPorRound is { } m) s += string.Format(Br, " de {0:0.#} min", m);
        if (b.Foco is not null) s += ", " + FocoBoxe.Nome(b.Foco);
        if (b.Esforco is { } e) s += $", esforço {e}";
        return s;
    }

    /// <summary>O que falta perguntar: o texto e os botões (callback "boxe:{registro}:f:saco" / "boxe:{registro}:e:8").</summary>
    public static (string? Texto, IReadOnlyList<IReadOnlyList<Botao>>? Botoes) Perguntas(long registroId, IReadOnlyList<BoxeBloco> blocos)
    {
        var semFoco = blocos.Any(b => b.Foco is null);
        var semEsforco = blocos.Any(b => b.Esforco is null);
        if (!semFoco && !semEsforco) return (null, null);
        var linhas = new List<IReadOnlyList<Botao>>();
        if (semFoco)
        {
            var focos = FocoBoxe.Todos.Select(f => new Botao(f.Nome, $"boxe:{registroId}:f:{f.Codigo}")).ToList();
            linhas.Add(focos.Take(3).ToList());
            linhas.Add(focos.Skip(3).ToList());
        }
        if (semEsforco)
            linhas.Add(Enumerable.Range(4, 7).Select(n => new Botao(n.ToString(), $"boxe:{registroId}:e:{n}")).ToList());
        var texto = (semFoco, semEsforco) switch
        {
            (true, true) => "Boxe: qual foi o foco? E o esforço de 1 a 10?",
            (true, false) => "Boxe: qual foi o foco?",
            _ => "Boxe: esforço de 1 a 10?",
        };
        return (texto, linhas);
    }
}

public sealed record DadosResumoBoxe(DateOnly Hoje, IReadOnlyList<(DateOnly Dia, BoxeBloco Bloco)> Blocos);

/// <summary>/boxe: últimas 4 semanas. Regra pura.</summary>
public static class ResumoBoxe
{
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    public static string Texto(DadosResumoBoxe d)
    {
        var lista = d.Blocos.Where(b => b.Dia > d.Hoje.AddDays(-28) && b.Dia <= d.Hoje).ToList();
        if (lista.Count == 0)
            return "Nenhum boxe nas últimas 4 semanas. Registre com /treinei boxe 6 rounds de 3 min, saco, esforço 7.";

        int Rounds(IEnumerable<(DateOnly Dia, BoxeBloco Bloco)> x) => x.Sum(b => b.Bloco.Rounds);
        var semana = lista.Where(b => b.Dia > d.Hoje.AddDays(-7)).ToList();
        var anterior = lista.Where(b => b.Dia <= d.Hoje.AddDays(-7) && b.Dia > d.Hoje.AddDays(-14)).ToList();
        var minutos = lista.Where(b => b.Bloco.MinutosPorRound is not null).Sum(b => b.Bloco.Rounds * b.Bloco.MinutosPorRound!.Value);
        var semTempo = lista.Any(b => b.Bloco.MinutosPorRound is null);

        var sb = new StringBuilder();
        sb.AppendLine(string.Format(Br, "Boxe nas últimas 4 semanas: {0} dia(s), {1} rounds, {2:0} min{3}.",
            lista.Select(b => b.Dia).Distinct().Count(), Rounds(lista), minutos, semTempo ? " (há rounds sem tempo)" : ""));
        sb.AppendLine($"Últimos 7 dias: {semana.Select(b => b.Dia).Distinct().Count()} dia(s), {Rounds(semana)} rounds (7 dias antes: {Rounds(anterior)}).");
        sb.AppendLine("Rounds por foco: " + string.Join(" · ",
            lista.GroupBy(b => b.Bloco.Foco).OrderByDescending(g => Rounds(g)).Select(g => $"{FocoBoxe.Nome(g.Key)} {Rounds(g)}")) + ".");
        var esforcos = lista.Where(b => b.Bloco.Esforco is not null).Select(b => b.Bloco.Esforco!.Value).ToList();
        if (esforcos.Count > 0) sb.AppendLine(string.Format(Br, "Esforço médio: {0:0.#}.", esforcos.Average()));
        var ultimo = lista.MaxBy(b => (b.Dia, b.Bloco.Id));
        sb.Append($"Último: {ultimo.Dia:dd/MM}, {BoxeTexto.Bloco(ultimo.Bloco)}.");
        return sb.ToString();
    }
}

/// <summary>/boxe — resumo das últimas 4 semanas.</summary>
public sealed class ComandoBoxe : IComando
{
    public string Nome => "boxe";
    public string Ajuda => "/boxe — rounds, minutos, foco e esforço do boxe nas últimas 4 semanas (registre com /treinei boxe ...)";

    public async Task Executar(ContextoMensagem ctx, string argumentos, CancellationToken ct)
    {
        var hoje = Horario.HojeLocal;
        var desde = hoje.AddDays(-28);
        var blocos = await ctx.Db.BoxeBlocos.Include(b => b.Sessao)
            .Where(b => b.Sessao!.DiaLocal > desde)
            .ToListAsync(ct);
        ctx.Responder(ResumoBoxe.Texto(new DadosResumoBoxe(hoje, blocos.Select(b => (b.Sessao!.DiaLocal, b)).ToList())));
    }
}

/// <summary>Botões de foco e esforço que o /treinei manda quando o texto não disse.</summary>
public sealed class CallbackBoxe : IFluxoCallback
{
    public string Prefixo => "boxe";

    public async Task Executar(ContextoMensagem ctx, string dados, CancellationToken ct)
    {
        var p = dados.Split(':');
        if (p.Length != 3 || !long.TryParse(p[0], out var registro)) return;
        var blocos = await ctx.Db.BoxeBlocos.Where(b => b.RegistroId == registro).ToListAsync(ct);
        if (blocos.Count == 0)
        {
            ctx.Responder("Esse registro de boxe não existe mais (foi desfeito?).");
            return;
        }
        switch (p[1])
        {
            case "f" when FocoBoxe.Todos.Any(f => f.Codigo == p[2]):
                foreach (var b in blocos.Where(b => b.Foco is null)) b.Foco = p[2];
                ctx.Responder($"Foco do boxe gravado: {FocoBoxe.Nome(p[2])}.");
                break;
            case "e" when int.TryParse(p[2], out var e) && e is >= 1 and <= 10:
                foreach (var b in blocos.Where(b => b.Esforco is null)) b.Esforco = e;
                ctx.Responder($"Esforço do boxe gravado: {e}.");
                break;
        }
    }
}
