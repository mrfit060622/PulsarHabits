using System.Text.RegularExpressions;

namespace PulsarHabits.Telegram;

/// <summary>
/// O bot envia texto puro (sem parse_mode). Remove marcação que apareceria crua no Telegram
/// e as quebras de linha do Windows (\r\n) geradas por StringBuilder.AppendLine.
/// </summary>
public static partial class TextoTelegram
{
    public static string Limpar(string texto)
    {
        var t = texto.Replace("\r\n", "\n").Replace('\r', '\n');
        t = t.Replace("**", "").Replace("__", "").Replace("`", "");
        t = Titulo().Replace(t, "");      // "## Título" → "Título"
        t = Marcador().Replace(t, "$1• "); // "- item" / "* item" → "• item"
        return t.Trim();
    }

    [GeneratedRegex(@"^#{1,6}\s+", RegexOptions.Multiline)]
    private static partial Regex Titulo();

    [GeneratedRegex(@"^(\s*)[-*]\s+", RegexOptions.Multiline)]
    private static partial Regex Marcador();
}

/// <summary>Teclado fixo do Telegram (fica embaixo da caixa de texto): um toque em vez de lembrar comandos.</summary>
public static class Teclado
{
    public static readonly string[][] Linhas =
    [
        ["📷 Refeição", "⚖️ Peso"],
        ["🏋️ Treino", "📊 Hoje"],
        ["🇬🇧 Inglês"],
    ];

    /// <summary>Texto de um botão do teclado (ou a palavra sozinha) → comando. Null se não for botão.</summary>
    public static string? Comando(string? texto)
    {
        if (texto is null || texto.Any(char.IsDigit)) return null; // "peso 94,5" é registro, não botão
        var letras = new string(Treino.CatalogoExercicios.Normalizar(texto ?? "").Where(char.IsLetter).ToArray());
        return letras switch
        {
            "refeicao" => "/refeicao",
            "peso" => "/peso",
            "treino" => "/treino",
            "hoje" => "/hoje",
            "ingles" => "/ingles",
            _ => null,
        };
    }
}
