namespace PulsarHabits.Dados;

/// <summary>Lição diária de inglês (uma por dia). Conteúdo e correção gerados pela IA, guardados em JSON.</summary>
public sealed class LicaoIngles
{
    public long Id { get; set; }
    public DateOnly DiaLocal { get; set; }
    public string Nivel { get; set; } = "B1";
    public string Tema { get; set; } = "";
    public string ConteudoJson { get; set; } = "";
    public DateTime EnviadaEm { get; set; }
    public string? RespostaTexto { get; set; }
    public string? CorrecaoJson { get; set; }
    /// <summary>Nota 0–10 da escrita, dada pela IA.</summary>
    public int? Nota { get; set; }
    /// <summary>Preenchido quando a escrita foi corrigida: a lição do dia conta como feita.</summary>
    public DateTime? ConcluidaEm { get; set; }
    /// <summary>Do envio da lição até a correção; nulo se passou de 90 min (respondeu outra hora).</summary>
    public int? Minutos { get; set; }
}

/// <summary>Cartão de vocabulário com repetição espaçada (Leitner).</summary>
public sealed class CartaoIngles
{
    public long Id { get; set; }
    public string Frente { get; set; } = "";
    public string Verso { get; set; } = "";
    public string? Exemplo { get; set; }
    /// <summary>1 a 5. Acertou sobe uma caixa; errou volta para a 1.</summary>
    public int Caixa { get; set; } = 1;
    public DateOnly ProximaRevisao { get; set; }
    public DateTime CriadoEm { get; set; }
    public long? LicaoId { get; set; }
    /// <summary>"vocabulario" (da lição) ou "erro" (da correção da escrita).</summary>
    public string Origem { get; set; } = "vocabulario";
}

public sealed class RevisaoCartao
{
    public long Id { get; set; }
    public long CartaoId { get; set; }
    public DateTime Em { get; set; }
    public bool Acertou { get; set; }
    public int CaixaAntes { get; set; }
    public int CaixaDepois { get; set; }
}
