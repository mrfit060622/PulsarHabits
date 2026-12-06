namespace PulsarHabits.Dados;

public enum StatusEntrada { Pendente = 0, Processada = 1, Erro = 2, Ignorada = 3 }
public enum StatusSaida { Pendente = 0, Enviada = 1, Erro = 2 }

/// <summary>Cada update do Telegram, gravado ANTES de confirmar o offset (entrada durável).</summary>
public sealed class MensagemEntrada
{
    public long Id { get; set; }
    public long UpdateId { get; set; }
    public long ChatId { get; set; }
    public string Tipo { get; set; } = "texto"; // texto | foto | callback | outro
    public string? Texto { get; set; }
    public string? FileId { get; set; }
    public string? MidiaCaminho { get; set; }
    public string? MidiaHash { get; set; }
    /// <summary>media_group_id do Telegram: fotos mandadas juntas (álbum) têm o mesmo.</summary>
    public string? MidiaGrupo { get; set; }
    public string? CallbackId { get; set; }
    public string? CallbackDados { get; set; }
    public string Bruto { get; set; } = "";
    public DateTime RecebidaEm { get; set; }
    public StatusEntrada Status { get; set; }
    public int Tentativas { get; set; }
    public DateTime ProximaTentativaEm { get; set; }
    public string? UltimoErro { get; set; }
    public DateTime? ProcessadaEm { get; set; }
    public string CorrelacaoId { get; set; } = Guid.NewGuid().ToString("N");
}

/// <summary>Outbox: tudo que sai passa por aqui antes do envio.</summary>
public sealed class MensagemSaida
{
    public long Id { get; set; }
    public long ChatId { get; set; }
    public string Texto { get; set; } = "";
    public string? BotoesJson { get; set; }
    /// <summary>Imagem a enviar (sendPhoto); o texto vira a legenda.</summary>
    public string? ImagemCaminho { get; set; }
    public string Origem { get; set; } = "resposta"; // resposta | alerta | rotina | sistema
    public long? EntradaId { get; set; }
    public DateTime CriadaEm { get; set; }
    public StatusSaida Status { get; set; }
    public int Tentativas { get; set; }
    public DateTime ProximaTentativaEm { get; set; }
    public string? UltimoErro { get; set; }
    public DateTime? EnviadaEm { get; set; }
}

public sealed class Perfil
{
    public int Id { get; set; } = 1;
    public double? AlturaCm { get; set; }
    public double? PesoKg { get; set; }
    public int? Idade { get; set; }
    public int? DiasTreinoSemana { get; set; }
    public int? MetaKcal { get; set; }
    public int? MetaProteinaG { get; set; }
    public string Fase { get; set; } = "deficit"; // deficit | manutencao | ganho
    public DateTime? PausadoAte { get; set; }
    /// <summary>academia | casa | ambos (C2.02).</summary>
    public string? LocalTreino { get; set; }
    /// <summary>Conversa em andamento, ex.: "corrigir_refeicao:12". Nulo = nenhuma.</summary>
    public string? EstadoConversa { get; set; }
    /// <summary>Horário do lembrete de inglês (nulo = 20h). ADR 0002.</summary>
    public TimeOnly? InglesHorario { get; set; }
    /// <summary>A2 | B1 | B2 | C1. Ajustado pela média das notas (regra pura em NivelIngles).</summary>
    public string InglesNivel { get; set; } = "B1";
    public DateTime AtualizadoEm { get; set; }
}

public sealed class ConfiguracaoItem
{
    public string Chave { get; set; } = "";
    public string Valor { get; set; } = "";
    public string? Descricao { get; set; }
}

public sealed class ChamadaIa
{
    public long Id { get; set; }
    public string Agente { get; set; } = "";
    public DateTime InicioEm { get; set; }
    public int DuracaoMs { get; set; }
    public bool Sucesso { get; set; }
    public string? TipoErro { get; set; }
    public string? CorrelacaoId { get; set; }
}

public sealed class Alerta
{
    public long Id { get; set; }
    public string Regra { get; set; } = "";
    public int Prioridade { get; set; }
    public string DadosJson { get; set; } = "{}";
    public string Texto { get; set; } = "";
    public DateTime CriadoEm { get; set; }
    public DateOnly DiaLocal { get; set; }
    public bool Seguranca { get; set; }
    public bool Enviado { get; set; }
}
