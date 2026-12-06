namespace PulsarHabits.Dados;

public enum StatusRefeicao { Rascunho = 0, Confirmada = 1, Descartada = 2 }

public sealed class Refeicao
{
    public long Id { get; set; }
    public DateTime RegistradaEm { get; set; }
    public DateOnly DiaLocal { get; set; }
    public string Tipo { get; set; } = "lanche"; // cafe | almoco | lanche | jantar
    public string Origem { get; set; } = "foto"; // foto | texto
    public string? FotoCaminho { get; set; }
    public long? EntradaId { get; set; }
    public StatusRefeicao Status { get; set; }
    public string? Observacoes { get; set; }
    public string? Confianca { get; set; }
    public bool Corrigida { get; set; }
    public List<ItemRefeicao> Itens { get; set; } = [];

    public double KcalMedia => Itens.Sum(i => (i.KcalMin + i.KcalMax) / 2);
    public double KcalMin => Itens.Sum(i => i.KcalMin);
    public double KcalMax => Itens.Sum(i => i.KcalMax);
    public double ProteinaG => Itens.Sum(i => i.ProteinaG);
}

public sealed class ItemRefeicao
{
    public long Id { get; set; }
    public long RefeicaoId { get; set; }
    public string Alimento { get; set; } = "";
    public double GramasMin { get; set; }
    public double GramasMax { get; set; }
    public double KcalMin { get; set; }
    public double KcalMax { get; set; }
    public double ProteinaG { get; set; }
    public double CarboG { get; set; }
    public double GorduraG { get; set; }
    /// <summary>foto | texto | corrigido | repetida (C2.04). "corrigido" ensina a porção habitual ao confirmar.</summary>
    public string Origem { get; set; } = "foto";
}

/// <summary>Plano semanal de treino (C2.10). Cada /plano novo grava uma versão; só a última fica ativa.</summary>
public sealed class PlanoTreino
{
    public long Id { get; set; }
    public int Versao { get; set; }
    public DateTime CriadoEm { get; set; }
    public bool Ativo { get; set; }
    /// <summary>O que o usuário pediu no /plano novo, se pediu.</summary>
    public string? Pedido { get; set; }
    /// <summary>JSON do plano (contrato PlanoGerado, snake_case), já validado por RegrasPlano.</summary>
    public string Json { get; set; } = "";
}

/// <summary>Porção habitual de um alimento, aprendida das correções confirmadas (C2.04).</summary>
public sealed class PorcaoHabitual
{
    /// <summary>Nome normalizado (minúsculas, sem acento).</summary>
    public string Chave { get; set; } = "";
    public string Alimento { get; set; } = "";
    public double Gramas { get; set; }
    public int Vezes { get; set; }
    public DateTime AtualizadaEm { get; set; }
}

/// <summary>Meta diária vigente a partir de uma data (C2.02). A última é a atual; o perfil guarda uma cópia.</summary>
public sealed class MetaDiaria
{
    public long Id { get; set; }
    public DateOnly VigenteDesde { get; set; }
    public string Fase { get; set; } = "deficit";
    public int Kcal { get; set; }
    public int ProteinaG { get; set; }
    public int GastoKcal { get; set; }
    public int TmbKcal { get; set; }
    public int PisoKcal { get; set; }
    /// <summary>A meta ficou no piso (o déficit pedido daria menos).</summary>
    public bool NoPiso { get; set; }
    public DateTime CriadaEm { get; set; }
}

public sealed class Medida
{
    public long Id { get; set; }
    public DateTime RegistradaEm { get; set; }
    public DateOnly DiaLocal { get; set; }
    public double? PesoKg { get; set; }
    public double? CinturaCm { get; set; }
}

public sealed class FotoProgresso
{
    public long Id { get; set; }
    public DateTime RegistradaEm { get; set; }
    public DateOnly DiaLocal { get; set; }
    public string Caminho { get; set; } = "";
    public string? Hash { get; set; }
    /// <summary>frente | lado | costas | outra (identificada pela IA; nulo nas fotos antigas).</summary>
    public string? Pose { get; set; }
    public long? EntradaId { get; set; }
    public string? AnaliseJson { get; set; }
    public string? Resumo { get; set; }
}

public sealed class SessaoTreino
{
    public long Id { get; set; }
    public DateTime RegistradaEm { get; set; }
    public DateOnly DiaLocal { get; set; }
    public string TextoOriginal { get; set; } = "";
    public int? DuracaoMin { get; set; }
    public int? Esforco { get; set; }
    public int? BoxeRounds { get; set; }
    public double? BoxeMinPorRound { get; set; }
    public string? BoxeFoco { get; set; }
    public long? EntradaId { get; set; }
    public List<SerieTreino> Series { get; set; } = [];
    /// <summary>Blocos de boxe do dia (C2.09). BoxeRounds acima continua como total do dia.</summary>
    public List<BoxeBloco> Boxe { get; set; } = [];
}

/// <summary>Um bloco de boxe (C2.09): "6 rounds de 3 min no saco, esforço 8". Tabela treino.boxe_sessao.</summary>
public sealed class BoxeBloco
{
    public long Id { get; set; }
    public long SessaoId { get; set; }
    public SessaoTreino? Sessao { get; set; }
    /// <summary>O /treinei que gravou o bloco (para os botões e o /desfazer); nulo nos blocos migrados.</summary>
    public long? RegistroId { get; set; }
    public int Rounds { get; set; }
    public double? MinutosPorRound { get; set; }
    /// <summary>tecnica | saco | manopla | sparring | sombra; nulo = não informado.</summary>
    public string? Foco { get; set; }
    /// <summary>1 a 10.</summary>
    public int? Esforco { get; set; }
}

/// <summary>Recorde pessoal batido num /treinei (C2.08). Tabela treino.recorde; some junto com o /treinei desfeito.</summary>
public sealed class Recorde
{
    public long Id { get; set; }
    public long RegistroId { get; set; }
    public RegistroTreinei? Registro { get; set; }
    public DateOnly DiaLocal { get; set; }
    public string Exercicio { get; set; } = "";
    public double CargaKg { get; set; }
    public int Repeticoes { get; set; }
    /// <summary>1RM estimado (Epley).</summary>
    public double UmRmKg { get; set; }
    public double UmRmAnteriorKg { get; set; }
}

public sealed class SerieTreino
{
    public long Id { get; set; }
    public long SessaoId { get; set; }
    public string Exercicio { get; set; } = "";
    public string Grupo { get; set; } = "";
    public int Series { get; set; }
    public int? Repeticoes { get; set; }
    public double? CargaKg { get; set; }
    /// <summary>O /treinei que gravou esta série (nulo nos dados anteriores a 02/12).</summary>
    public long? RegistroId { get; set; }
}

/// <summary>Um /treinei: o que ele somou à sessão do dia, para o /desfazer voltar exatamente ao estado anterior.</summary>
public sealed class RegistroTreinei
{
    public long Id { get; set; }
    public long SessaoId { get; set; }
    public SessaoTreino? Sessao { get; set; }
    public DateTime RegistradoEm { get; set; }
    public string Texto { get; set; } = "";
    /// <summary>Texto da sessão antes deste /treinei; nulo = este /treinei criou a sessão do dia.</summary>
    public string? TextoAnterior { get; set; }
    public int BoxeRounds { get; set; }
    public long? EntradaId { get; set; }
    public List<SerieTreino> Series { get; set; } = [];
    public List<BoxeBloco> Boxe { get; set; } = [];
}

/// <summary>Exercício incluído pelo usuário com /exercicios incluir (o catálogo fixo fica no código).</summary>
public sealed class ExercicioIncluido
{
    public string Codigo { get; set; } = "";
    public string Nome { get; set; } = "";
    public string Grupo { get; set; } = "";
    public DateTime IncluidoEm { get; set; }
}
