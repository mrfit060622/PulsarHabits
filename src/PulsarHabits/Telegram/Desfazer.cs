using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PulsarHabits.Dados;
using PulsarHabits.Nutricao;

namespace PulsarHabits.Telegram;

/// <summary>Um registro que o /desfazer pode apagar. Chave identifica o registro no botão de confirmação.</summary>
public sealed record Desfazivel(string Tipo, long Chave, DateTime EmUtc, string Descricao);

/// <summary>Regras do /desfazer: o registro mais recente dos últimos 3 dias, apagado só depois de confirmar.</summary>
public static class Desfazer
{
    public static readonly TimeSpan Janela = TimeSpan.FromDays(3);
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");

    public static Desfazivel? MaisRecente(IEnumerable<Desfazivel> candidatos) => candidatos.MaxBy(c => c.EmUtc);

    private static string Quando(DateTime utc) => Horario.ParaLocal(utc).ToString("dd/MM HH:mm", Br);

    public static async Task<List<Desfazivel>> Candidatos(AppDbContext db, DateTime agoraUtc, CancellationToken ct)
    {
        var desde = agoraUtc - Janela;
        var lista = new List<Desfazivel>();

        var refeicao = await db.Refeicoes.Include(r => r.Itens)
            .Where(r => r.Status == StatusRefeicao.Confirmada && r.RegistradaEm >= desde)
            .OrderByDescending(r => r.RegistradaEm).FirstOrDefaultAsync(ct);
        if (refeicao is not null)
            lista.Add(new Desfazivel("refeicao", refeicao.Id, refeicao.RegistradaEm, string.Format(Br,
                "Refeição ({0}) de {1}: {2} · ≈ {3:0} kcal", NutricaoService.NomeTipo(refeicao.Tipo), Quando(refeicao.RegistradaEm),
                string.Join(", ", refeicao.Itens.Select(i => i.Alimento)), refeicao.KcalMedia)));

        var medida = await db.Medidas.Where(m => m.RegistradaEm >= desde)
            .OrderByDescending(m => m.RegistradaEm).FirstOrDefaultAsync(ct);
        if (medida is not null)
            lista.Add(new Desfazivel("medida", medida.Id, medida.RegistradaEm, medida.PesoKg is { } kg
                ? string.Format(Br, "Peso {0:0.0#} kg de {1}", kg, Quando(medida.RegistradaEm))
                : string.Format(Br, "Cintura {0:0.#} cm de {1}", medida.CinturaCm, Quando(medida.RegistradaEm))));

        var foto = await db.FotosProgresso.Where(f => f.RegistradaEm >= desde)
            .OrderByDescending(f => f.RegistradaEm).FirstOrDefaultAsync(ct);
        if (foto is not null)
            lista.Add(new Desfazivel("foto", foto.Id, foto.RegistradaEm, $"Foto do corpo de {Quando(foto.RegistradaEm)} (o arquivo fica guardado)"));

        var treino = await db.RegistrosTreinei.Where(t => t.RegistradoEm >= desde)
            .OrderByDescending(t => t.RegistradoEm).FirstOrDefaultAsync(ct);
        if (treino is not null)
            lista.Add(new Desfazivel("treino", treino.Id, treino.RegistradoEm, $"Treino de {Quando(treino.RegistradoEm)}: {treino.Texto}"));

        return lista;
    }

    /// <summary>Apaga o registro escolhido. Devolve a mensagem para o usuário.</summary>
    public static async Task<string> Aplicar(AppDbContext db, string tipo, long chave, CancellationToken ct)
    {
        const string Sumiu = "Esse registro já não existe (talvez já tenha sido desfeito).";
        switch (tipo)
        {
            case "refeicao":
                var r = await db.Refeicoes.FirstOrDefaultAsync(x => x.Id == chave && x.Status == StatusRefeicao.Confirmada, ct);
                if (r is null) return Sumiu;
                r.Status = StatusRefeicao.Descartada; // fica no histórico, sai das contas
                return "Refeição desfeita: não conta mais no dia.";

            case "medida":
                var m = await db.Medidas.FirstOrDefaultAsync(x => x.Id == chave, ct);
                if (m is null) return Sumiu;
                db.Medidas.Remove(m);
                return m.PesoKg is not null ? "Peso desfeito." : "Cintura desfeita.";

            case "foto":
                var f = await db.FotosProgresso.FirstOrDefaultAsync(x => x.Id == chave, ct);
                if (f is null) return Sumiu;
                db.FotosProgresso.Remove(f);
                return "Foto do corpo desfeita: a próxima será comparada com a anterior a ela.";

            case "treino":
                var u = await db.RegistrosTreinei.Include(x => x.Series).Include(x => x.Boxe).Include(x => x.Sessao)
                    .FirstOrDefaultAsync(x => x.Id == chave, ct);
                if (u?.Sessao is null) return Sumiu;
                // um /treinei mais novo no mesmo dia: desfazer este por baixo bagunçaria o texto da sessão
                if (await db.RegistrosTreinei.AnyAsync(x => x.SessaoId == u.SessaoId && x.Id > u.Id, ct))
                    return "Há um /treinei mais novo nesse dia; desfaça aquele primeiro.";
                var sessao = u.Sessao;
                if (u.TextoAnterior is null)
                {
                    db.SessoesTreino.Remove(sessao); // o /treinei desfeito tinha criado a sessão do dia (cascata leva séries e registro)
                    return "Treino desfeito.";
                }
                db.Series.RemoveRange(u.Series);
                db.BoxeBlocos.RemoveRange(u.Boxe);
                db.RegistrosTreinei.Remove(u);
                sessao.BoxeRounds = sessao.BoxeRounds is { } br && br - u.BoxeRounds > 0 ? br - u.BoxeRounds : null;
                sessao.TextoOriginal = u.TextoAnterior;
                return "Último /treinei desfeito; o que foi registrado antes no dia continua.";
        }
        return "Não sei desfazer esse tipo de registro.";
    }
}

/// <summary>/desfazer — mostra o último registro e pede confirmação.</summary>
public sealed class ComandoDesfazer : IComando
{
    public string Nome => "desfazer";
    public string Ajuda => "/desfazer — apaga o último registro (refeição, peso, cintura, foto do corpo ou treino), com confirmação";

    public async Task Executar(ContextoMensagem ctx, string argumentos, CancellationToken ct)
    {
        var ultimo = Desfazer.MaisRecente(await Desfazer.Candidatos(ctx.Db, DateTime.UtcNow, ct));
        if (ultimo is null)
        {
            ctx.Responder("Nada para desfazer nos últimos 3 dias.");
            return;
        }
        ctx.Responder("Apagar o último registro?\n" + ultimo.Descricao, Saida.Linha(
            new Botao("Sim, apagar", $"desf:{ultimo.Tipo}:{ultimo.Chave}"),
            new Botao("Não", "desf:nao")));
    }
}

/// <summary>Botões do /desfazer: desf:{tipo}:{chave} | desf:nao</summary>
public sealed class CallbackDesfazer : IFluxoCallback
{
    public string Prefixo => "desf";

    public async Task Executar(ContextoMensagem ctx, string dados, CancellationToken ct)
    {
        var partes = dados.Split(':');
        if (partes[0] == "nao")
        {
            ctx.Responder("Ok, nada foi apagado.");
            return;
        }
        if (partes.Length != 2 || !long.TryParse(partes[1], out var chave)) return;
        ctx.Responder(await Desfazer.Aplicar(ctx.Db, partes[0], chave, ct));
    }
}
