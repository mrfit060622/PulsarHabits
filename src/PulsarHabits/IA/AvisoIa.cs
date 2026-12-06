using System.Globalization;
using Microsoft.EntityFrameworkCore;
using PulsarHabits.Dados;

namespace PulsarHabits.IA;

/// <summary>
/// Aviso de "IA indisponível": vai uma vez por queda, não uma vez por mensagem.
/// Depois do aviso, só avisa de novo quando houver uma chamada com sucesso (a IA voltou) e ela cair outra vez.
/// </summary>
public static class AvisoIa
{
    public const string Chave = "ia_ultimo_aviso_indisponivel";

    public static bool DeveAvisar(DateTime? ultimoAviso, DateTime? ultimoSucesso) =>
        ultimoAviso is null || (ultimoSucesso is { } s && s > ultimoAviso);

    public static string Texto(string tipo) => tipo switch
    {
        "limite" => "Recebi. O limite de uso da assinatura do Claude foi atingido; respondo o que ficar pendente assim que liberar.",
        "login" => "Recebi, mas o login do Claude Code no PC expirou. Abra um terminal no PC e rode claude para entrar de novo; depois respondo o que ficou pendente.",
        "auth" => "Recebi, mas o bridge recusou o token do worker. Reinicie as tarefas \"PulsarHabits - Bridge\" e \"PulsarHabits - Worker\"; depois respondo o que ficou pendente.",
        _ => "Recebi. A IA está indisponível agora; respondo o que ficar pendente assim que ela voltar.",
    };

    /// <summary>Devolve o texto do aviso se for a hora de avisar (e marca o aviso), ou null.</summary>
    public static async Task<string?> Avaliar(AppDbContext db, string tipo, DateTime agora, CancellationToken ct)
    {
        var item = await db.Configuracoes.FirstOrDefaultAsync(c => c.Chave == Chave, ct);
        DateTime? ultimoAviso = item is not null && DateTime.TryParse(item.Valor, CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d) ? d : null;
        var ultimoSucesso = await db.ChamadasIa.Where(c => c.Sucesso).MaxAsync(c => (DateTime?)c.InicioEm, ct);
        if (!DeveAvisar(ultimoAviso, ultimoSucesso)) return null;

        if (item is null)
        {
            item = new ConfiguracaoItem { Chave = Chave, Descricao = "Último aviso de IA indisponível (UTC); evita repetir a cada mensagem." };
            db.Configuracoes.Add(item);
        }
        item.Valor = agora.ToString("O", CultureInfo.InvariantCulture);
        return Texto(tipo);
    }
}
