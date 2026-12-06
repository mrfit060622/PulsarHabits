using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using PulsarHabits.Dados;

namespace PulsarHabits.Telegram;

public sealed class ComandoStart : IComando
{
    public string Nome => "start";
    public string Ajuda => "/start — boas-vindas";

    public Task Executar(ContextoMensagem ctx, string argumentos, CancellationToken ct)
    {
        ctx.Responder("PulsarHabits no ar. Use os botões abaixo da caixa de texto: Refeição, Peso, Treino e Hoje. Para o resto, /ajuda.");
        return Task.CompletedTask;
    }
}

public sealed class ComandoAjuda(IServiceProvider sp) : IComando
{
    public string Nome => "ajuda";
    public string Ajuda => "/ajuda — lista de comandos";

    public Task Executar(ContextoMensagem ctx, string argumentos, CancellationToken ct)
    {
        // resolvido na hora para não criar dependência circular (o próprio /ajuda é um IComando)
        var comandos = sp.GetServices<IComando>().OrderBy(c => c.Nome);
        var sb = new StringBuilder("Comandos:\n");
        foreach (var c in comandos) sb.AppendLine(c.Ajuda);
        sb.AppendLine("\nBotões fixos: 📷 Refeição (foto, texto ou repetir) · ⚖️ Peso (um toque) · 🏋️ Treino (último + repetir) · 📊 Hoje.");
        sb.AppendLine("Foto sem legenda: escolha Refeição ou Corpo. Legenda \"corpo\" vai direto para o corpo.");
        sb.AppendLine("Sem barra também vale: \"treinei ...\" e \"comi ...\".");
        ctx.Responder(sb.ToString());
        return Task.CompletedTask;
    }
}

/// <summary>/pausa 3d | /pausa 12h | /pausa off — suspende mensagens proativas.</summary>
public sealed class ComandoPausa : IComando
{
    public string Nome => "pausa";
    public string Ajuda => "/pausa 3d | 12h | off — pausa cobranças e lembretes";

    public async Task Executar(ContextoMensagem ctx, string argumentos, CancellationToken ct)
    {
        var perfil = await Perfis.Obter(ctx.Db, ct);
        var arg = argumentos.Trim().ToLowerInvariant();
        if (arg is "off" or "fim" or "0")
        {
            perfil.PausadoAte = null;
            ctx.Responder("Pausa encerrada. Lembretes e cobranças voltaram.");
            return;
        }
        var duracao = LerDuracao(arg);
        if (duracao is null)
        {
            ctx.Responder("Use /pausa 3d, /pausa 12h ou /pausa off.");
            return;
        }
        perfil.PausadoAte = DateTime.UtcNow + duracao.Value;
        ctx.Responder($"Pausado até {Horario.ParaLocal(perfil.PausadoAte.Value):dd/MM HH:mm}. Alertas de segurança continuam.");
    }

    internal static TimeSpan? LerDuracao(string arg)
    {
        if (arg.Length < 2) return null;
        if (!int.TryParse(arg[..^1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) || n <= 0) return null;
        return arg[^1] switch
        {
            'd' => TimeSpan.FromDays(n),
            'h' => TimeSpan.FromHours(n),
            _ => null,
        };
    }
}

public static class Perfis
{
    public static async Task<Perfil> Obter(AppDbContext db, CancellationToken ct)
    {
        var p = await db.Perfis.FirstOrDefaultAsync(x => x.Id == 1, ct);
        if (p is null)
        {
            p = new Perfil { Id = 1, AtualizadoEm = DateTime.UtcNow };
            db.Perfis.Add(p);
        }
        return p;
    }
}

public static class Horario
{
    private static TimeZoneInfo? _fuso;

    public static TimeZoneInfo Fuso => _fuso ??= ObterFuso();

    private static TimeZoneInfo ObterFuso()
    {
        // .NET 8 no Windows aceita IDs IANA (via ICU); fallback para o ID Windows.
        try { return TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.FindSystemTimeZoneById("E. South America Standard Time"); }
    }

    public static DateTime ParaLocal(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Fuso);

    public static DateTime AgoraLocal => ParaLocal(DateTime.UtcNow);

    public static DateOnly HojeLocal => DateOnly.FromDateTime(AgoraLocal);

    /// <summary>Início do dia local, em UTC (para filtrar registros do dia).</summary>
    public static DateTime InicioDoDiaUtc(DateOnly dia) =>
        TimeZoneInfo.ConvertTimeToUtc(dia.ToDateTime(TimeOnly.MinValue), Fuso);
}
