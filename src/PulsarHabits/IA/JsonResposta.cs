using System.Text.Json;

namespace PulsarHabits.IA;

/// <summary>Extrai o objeto JSON da resposta do agente, tolerando texto ou ``` em volta.</summary>
public static class JsonResposta
{
    public static readonly JsonSerializerOptions Opcoes = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString,
    };

    /// <summary>Usa o objeto que o bridge já conferiu contra o esquema; sem ele, extrai do texto.</summary>
    public static T Ler<T>(RespostaIa r)
    {
        if (r.Json is not { } json) return Ler<T>(r.Texto);
        try
        {
            return json.Deserialize<T>(Opcoes) ?? throw new IaFalhaException("json_invalido", "JSON vazio.");
        }
        catch (JsonException ex)
        {
            throw new IaFalhaException("json_invalido", ex.Message);
        }
    }

    public static T Ler<T>(string texto)
    {
        var inicio = texto.IndexOf('{');
        var fim = texto.LastIndexOf('}');
        if (inicio < 0 || fim <= inicio)
            throw new IaFalhaException("json_invalido", "A resposta não contém um objeto JSON.");
        try
        {
            return JsonSerializer.Deserialize<T>(texto[inicio..(fim + 1)], Opcoes)
                   ?? throw new IaFalhaException("json_invalido", "JSON vazio.");
        }
        catch (JsonException ex)
        {
            throw new IaFalhaException("json_invalido", ex.Message);
        }
    }
}
