using System.Diagnostics;
using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PulsarHabits.Alertas;
using PulsarHabits.Configuracao;
using PulsarHabits.Dados;
using PulsarHabits.Rotinas;

namespace PulsarHabits.Telegram;

/// <summary>Leitura e gravação de core.configuracao (chave/valor).</summary>
public static class ConfigDb
{
    public static async Task<string?> Ler(AppDbContext db, string chave, CancellationToken ct) =>
        (await db.Configuracoes.FirstOrDefaultAsync(c => c.Chave == chave, ct))?.Valor;

    /// <summary>Valor nulo apaga a chave.</summary>
    public static async Task Gravar(AppDbContext db, string chave, string? valor, string descricao, CancellationToken ct)
    {
        var item = await db.Configuracoes.FirstOrDefaultAsync(c => c.Chave == chave, ct);
        if (valor is null)
        {
            if (item is not null) db.Configuracoes.Remove(item);
            return;
        }
        if (item is null)
        {
            item = new ConfiguracaoItem { Chave = chave, Descricao = descricao };
            db.Configuracoes.Add(item);
        }
        item.Valor = valor;
    }

    public static DateTime? LerData(string? valor) =>
        valor is not null && DateTime.TryParse(valor, CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d) ? d : null;
}

/// <summary>
/// /silencio (C1.14): nenhuma mensagem proativa, nem o resumo das 21h, até o fim do silêncio.
/// Diferente da /pausa, que é de dias e deixa o resumo sair. Alerta de segurança e respostas continuam.
/// </summary>
public static class Silencio
{
    public const string Chave = "silencio_ate";
    public static readonly TimeOnly FimPadrao = new(5, 0);

    /// <summary>Sem duração: até as 5h seguintes (a noite toda; o bom-dia das 5h40 volta normal).</summary>
    public static DateTime AteLocal(DateTime agoraLocal)
    {
        var hoje5 = agoraLocal.Date + FimPadrao.ToTimeSpan();
        return agoraLocal < hoje5 ? hoje5 : hoje5.AddDays(1);
    }

    public static bool Ativo(DateTime? ateUtc, DateTime agoraUtc) => ateUtc is { } a && a > agoraUtc;

    public static async Task<DateTime?> Ate(AppDbContext db, CancellationToken ct) =>
        ConfigDb.LerData(await ConfigDb.Ler(db, Chave, ct));

    public static async Task<bool> Ativo(AppDbContext db, DateTime agoraUtc, CancellationToken ct) =>
        Ativo(await Ate(db, ct), agoraUtc);
}

public sealed class ComandoSilencio : IComando
{
    public string Nome => "silencio";
    public string Ajuda => "/silencio [3h | off] — nada proativo (nem o resumo) até as 5h ou pelo tempo dado";

    public async Task Executar(ContextoMensagem ctx, string argumentos, CancellationToken ct)
    {
        var arg = argumentos.Trim().ToLowerInvariant();
        if (arg is "off" or "fim" or "0")
        {
            await ConfigDb.Gravar(ctx.Db, Silencio.Chave, null, "", ct);
            ctx.Responder("Silêncio encerrado. Lembretes e o resumo voltaram.");
            return;
        }
        DateTime ateUtc;
        if (arg == "")
            ateUtc = TimeZoneInfo.ConvertTimeToUtc(Silencio.AteLocal(Horario.AgoraLocal), Horario.Fuso);
        else if (ComandoPausa.LerDuracao(arg) is { } d)
            ateUtc = DateTime.UtcNow + d;
        else
        {
            ctx.Responder("Use /silencio (até as 5h), /silencio 3h ou /silencio off.");
            return;
        }
        await ConfigDb.Gravar(ctx.Db, Silencio.Chave, ateUtc.ToString("O", CultureInfo.InvariantCulture),
            "Fim do /silencio (UTC): nada proativo até lá, nem o resumo.", ct);
        ctx.Responder($"Silêncio até {Horario.ParaLocal(ateUtc):dd/MM HH:mm}: sem lembretes, cobranças nem resumo. " +
                      "Respostas e alertas de segurança continuam. /silencio off para voltar antes.");
    }
}

/// <summary>/tom (C1.14): tom das respostas da IA por agente. Sem ajuste, vale o padrão de agentes/CLAUDE.md.</summary>
public static class Tons
{
    public static readonly string[] Agentes = ["geral", "nutricao", "treino", "ingles"];
    public static string Chave(string agente) => "tom_" + agente;

    public static string? Instrucao(string? tom) => tom switch
    {
        "leve" => "TOM PEDIDO PELO USUÁRIO: leve. Seja acolhedor e encorajador, sem bronca; continue honesto com os números e dizendo o que fazer.",
        "duro" => "TOM PEDIDO PELO USUÁRIO: duro. Cobre sem rodeio: aponte a falha com o dado e diga o que fazer agora. Firme, sem ofender e sem exagero.",
        _ => null,
    };

    /// <summary>Acrescenta a instrução de tom ao fim do prompt (nada muda sem ajuste).</summary>
    public static string Aplicar(string prompt, string? tom) =>
        Instrucao(tom) is { } i ? prompt + "\n\n" + i : prompt;

    /// <summary>"nutricao duro" → (["nutricao"], "duro"); "todos padrao" → (todos, null). Null = inválido.</summary>
    public static (string[] Agentes, string? Tom)? Ler(string argumentos)
    {
        var partes = argumentos.Trim().ToLowerInvariant()
            .Replace("ç", "c").Replace("ê", "e").Replace("ã", "a")
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (partes.Length != 2) return null;
        var agentes = partes[0] == "todos" ? Agentes : Agentes.Contains(partes[0]) ? [partes[0]] : null;
        if (agentes is null) return null;
        return partes[1] switch
        {
            "leve" or "duro" => (agentes, partes[1]),
            "padrao" or "normal" => (agentes, null),
            _ => null,
        };
    }

    public static async Task<string?> Ler(AppDbContext db, string agente, CancellationToken ct) =>
        await ConfigDb.Ler(db, Chave(agente), ct);
}

public sealed class ComandoTom : IComando
{
    public string Nome => "tom";
    public string Ajuda => "/tom <geral|nutricao|treino|ingles|todos> leve|duro|padrao — tom das respostas da IA";

    public async Task Executar(ContextoMensagem ctx, string argumentos, CancellationToken ct)
    {
        if (argumentos.Trim() == "")
        {
            ctx.Responder("Tom das respostas da IA:\n" + await Resumo(ctx.Db, ct) +
                          "\nMudar: /tom nutricao duro, /tom todos leve, /tom treino padrao.");
            return;
        }
        if (Tons.Ler(argumentos) is not { } pedido)
        {
            ctx.Responder("Use /tom <geral|nutricao|treino|ingles|todos> leve|duro|padrao. Ex.: /tom nutricao duro.");
            return;
        }
        foreach (var a in pedido.Agentes)
            await ConfigDb.Gravar(ctx.Db, Tons.Chave(a), pedido.Tom, $"/tom do agente {a}: leve | duro.", ct);
        ctx.Responder($"Tom {(pedido.Tom ?? "padrão")} para {string.Join(", ", pedido.Agentes)}. " +
                      "Vale para as respostas da IA; lembretes fixos não mudam.");
    }

    internal static async Task<string> Resumo(AppDbContext db, CancellationToken ct)
    {
        var sb = new StringBuilder();
        foreach (var a in Tons.Agentes) sb.AppendLine($"• {a}: {await Tons.Ler(db, a, ct) ?? "padrão"}");
        return sb.ToString().TrimEnd();
    }
}

/// <summary>Dados do /status, montados a partir do banco e do /health do bridge.</summary>
public sealed record DadosStatus(
    DateTime NoArDesdeLocal,
    bool? BridgeOk,
    DateTime? UltimaIaOkLocal,
    (DateTime Local, string Tipo)? UltimoErroIa,
    int EntradasPendentes,
    int EntradasComErroHoje,
    int SaidasNaFila,
    DateTime? UltimoBackupLocal,
    DateTime? UltimoTesteRestauracaoLocal,
    int ProativasHoje,
    int LimiteProativas,
    DateTime? PausaAteLocal,
    DateTime? SilencioAteLocal);

public static class StatusSistema
{
    public static string Texto(DadosStatus d, DateTime agoraLocal)
    {
        var sb = new StringBuilder("Status do sistema\n");
        sb.AppendLine($"• Worker no ar desde {d.NoArDesdeLocal:dd/MM HH:mm}; banco ok");
        sb.AppendLine("• Bridge: " + (d.BridgeOk switch { true => "ok", false => "FORA (respostas da IA ficam pendentes)", null => "sem resposta" }));
        var ia = d.UltimaIaOkLocal is { } ok ? $"última resposta ok {Quando(ok, agoraLocal)}" : "nenhuma resposta ok registrada";
        if (d.UltimoErroIa is { } e && (d.UltimaIaOkLocal is null || e.Local > d.UltimaIaOkLocal))
            ia += $"; depois disso, erro {e.Tipo} {Quando(e.Local, agoraLocal)}";
        sb.AppendLine("• IA: " + ia);
        sb.AppendLine($"• Mensagens: {d.EntradasPendentes} sua(s) pendente(s), {d.SaidasNaFila} na fila de envio" +
                      (d.EntradasComErroHoje > 0 ? $", {d.EntradasComErroHoje} com erro hoje" : ""));
        sb.AppendLine("• Backup: " + (d.UltimoBackupLocal is { } b ? Quando(b, agoraLocal) : "nunca") +
                      (d.UltimoBackupLocal is { } b2 && agoraLocal - b2 > TimeSpan.FromHours(30) ? " (ATRASADO)" : "") +
                      "; teste de restauração: " + (d.UltimoTesteRestauracaoLocal is { } t ? $"{t:dd/MM}" : "nunca"));
        sb.AppendLine($"• Proativas hoje: {d.ProativasHoje} de {d.LimiteProativas}");
        if (d.PausaAteLocal is { } p && p > agoraLocal) sb.AppendLine($"• Pausa até {p:dd/MM HH:mm}");
        if (d.SilencioAteLocal is { } s && s > agoraLocal) sb.AppendLine($"• Silêncio até {s:dd/MM HH:mm}");
        return sb.ToString().TrimEnd();
    }

    internal static string Quando(DateTime local, DateTime agoraLocal) =>
        local.Date == agoraLocal.Date ? $"hoje {local:HH:mm}"
        : local.Date == agoraLocal.Date.AddDays(-1) ? $"ontem {local:HH:mm}"
        : $"{local:dd/MM HH:mm}";
}

public sealed class ComandoStatus(IHttpClientFactory http, IOptions<Opcoes> opcoes) : IComando
{
    public string Nome => "status";
    public string Ajuda => "/status — saúde do sistema: bridge, IA, filas, backup, pausa";

    public async Task Executar(ContextoMensagem ctx, string argumentos, CancellationToken ct)
    {
        var db = ctx.Db;
        var agora = Horario.AgoraLocal;
        var hoje = DateOnly.FromDateTime(agora);
        var inicioDia = Horario.InicioDoDiaUtc(hoje);
        var perfil = await Perfis.Obter(db, ct);

        var ultimaOk = await db.ChamadasIa.Where(c => c.Sucesso).MaxAsync(c => (DateTime?)c.InicioEm, ct);
        var ultimoErro = await db.ChamadasIa.Where(c => !c.Sucesso).OrderByDescending(c => c.InicioEm)
            .Select(c => new { c.InicioEm, c.TipoErro }).FirstOrDefaultAsync(ct);
        var backup = await db.Set<RotinaExecucao>().Where(r => r.Nome == "backup").MaxAsync(r => (DateTime?)r.ExecutadaEm, ct);
        var teste = await TesteRestauracao.Ultimo(db, ct);
        var silencio = await Silencio.Ate(db, ct);

        var dados = new DadosStatus(
            Process.GetCurrentProcess().StartTime,
            await BridgeOk(ct),
            ultimaOk is { } u ? Horario.ParaLocal(u) : null,
            ultimoErro is null ? null : (Horario.ParaLocal(ultimoErro.InicioEm), ultimoErro.TipoErro ?? "?"),
            await db.Entradas.CountAsync(e => e.Status == StatusEntrada.Pendente, ct),
            await db.Entradas.CountAsync(e => e.Status == StatusEntrada.Erro && e.RecebidaEm >= inicioDia, ct),
            await db.Saidas.CountAsync(s => s.Status == StatusSaida.Pendente, ct),
            backup is { } bk ? Horario.ParaLocal(bk) : null,
            teste is { } t ? Horario.ParaLocal(t) : null,
            await db.Saidas.CountAsync(s => MotorRegras.OrigensProativas.Contains(s.Origem) && s.CriadaEm >= inicioDia, ct),
            new PoliticaEnvio().LimiteDiario,
            perfil.PausadoAte is { } p ? Horario.ParaLocal(p) : null,
            silencio is { } s ? Horario.ParaLocal(s) : null);
        ctx.Responder(StatusSistema.Texto(dados, agora));
    }

    private async Task<bool?> BridgeOk(CancellationToken ct)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(5));
            using var resp = await http.CreateClient(nameof(ComandoStatus))
                .GetAsync(opcoes.Value.BridgeUrl.TrimEnd('/') + "/health", cts.Token);
            return resp.IsSuccessStatusCode;
        }
        catch (HttpRequestException) { return false; }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return null; }
    }
}
