using System.Globalization;
using System.Text;

namespace PulsarHabits.Treino;

public sealed record ExercicioValidado(ExercicioPadrao Padrao, ExercicioInterpretado Original);

/// <summary>Ok = tudo no nome padrão (pode gravar). Senão, MensagemCorrecao traz o comando corrigido para o usuário confirmar.</summary>
public sealed record ResultadoValidacao(bool Ok, IReadOnlyList<ExercicioValidado> Exercicios, string? MensagemCorrecao);

/// <summary>
/// Regra pura: o exercício só é gravado se o usuário escreveu exatamente o nome padrão do catálogo.
/// A IA apenas sugere qual exercício do catálogo ele quis dizer; quem decide é esta classe.
/// </summary>
public static class ValidacaoTreino
{
    public static ResultadoValidacao Validar(TreinoInterpretado t, Catalogo? catalogo = null)
    {
        catalogo ??= CatalogoExercicios.Com();
        var validados = new List<ExercicioValidado>();
        var linhas = new List<string>();
        var comando = new List<string>();

        foreach (var e in t.Exercicios)
        {
            var escrito = string.IsNullOrWhiteSpace(e.NomeEscrito) ? e.Exercicio : e.NomeEscrito!;
            var exato = catalogo.NomeExato(e.NomeEscrito);
            if (exato is not null)
            {
                validados.Add(new ExercicioValidado(exato, e));
                comando.Add(Trecho(exato.Nome, e));
                continue;
            }

            var sugestao = catalogo.Codigo(e.Codigo);
            if (sugestao is not null)
            {
                var outras = (e.Alternativas ?? [])
                    .Select(catalogo.Codigo).OfType<ExercicioPadrao>()
                    .Where(a => a.Codigo != sugestao.Codigo).Distinct().Take(3)
                    .Select(a => a.Nome).ToList();
                linhas.Add($"• \"{escrito}\" → {sugestao.Nome}" + (outras.Count > 0 ? $" (ou: {string.Join(", ", outras)})" : ""));
                comando.Add(Trecho(sugestao.Nome, e));
            }
            else
            {
                var opcoes = catalogo.DoGrupo(e.Grupo).Select(x => x.Nome).ToList();
                linhas.Add($"• \"{escrito}\" → não está no catálogo." +
                    (opcoes.Count > 0 ? $" Opções em {e.Grupo}: {string.Join(", ", opcoes)}." : "") +
                    $" Se faltar, inclua com: /exercicios incluir {escrito}");
                comando.Add(Trecho(escrito, e));
            }
        }

        if (linhas.Count == 0) return new ResultadoValidacao(true, validados, null);

        foreach (var b in (t.Boxe ?? []).Where(b => b.Rounds is > 0))
            comando.Add(string.Format(CultureInfo.GetCultureInfo("pt-BR"), "boxe {0} rounds{1}{2}", b.Rounds,
                b.MinutosPorRound is { } m ? string.Format(CultureInfo.GetCultureInfo("pt-BR"), " de {0:0.#} min", m) : "",
                FocoBoxe.Normalizar(b.Foco) is { } f ? " " + FocoBoxe.Nome(f) : ""));

        var sb = new StringBuilder("Não registrei: use o nome padrão dos exercícios.\n");
        foreach (var l in linhas) sb.AppendLine(l);
        sb.AppendLine("\nConfira e envie:");
        sb.Append("/treinei " + string.Join(", ", comando));
        return new ResultadoValidacao(false, validados, sb.ToString());
    }

    /// <summary>"Rosca martelo 4x10 24kg" a partir do que foi interpretado.</summary>
    public static string Trecho(string nome, ExercicioInterpretado e)
    {
        var ci = CultureInfo.GetCultureInfo("pt-BR");
        var series = Math.Max(1, e.Series);
        var s = nome + (e.Repeticoes is { } r ? $" {series}x{r}" : $" {series} séries");
        if (e.CargaKg is { } kg) s += string.Format(ci, " {0:0.#}kg", kg);
        return s;
    }
}
