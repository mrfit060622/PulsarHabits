using System.Globalization;
using System.Text;

namespace PulsarHabits.Treino;

public sealed record ExercicioPadrao(string Codigo, string Nome, string Grupo);

/// <summary>
/// Nomes padronizados dos exercícios. O /treinei só grava exercícios escritos exatamente com estes nomes
/// (ignorando maiúsculas, acentos e espaços extras); fora disso, devolve o texto corrigido para confirmar.
/// Exercício novo = uma linha aqui.
/// </summary>
public static class CatalogoExercicios
{
    public static readonly IReadOnlyList<ExercicioPadrao> Todos =
    [
        // peito
        new("supino_reto_barra", "Supino reto barra", "peito"),
        new("supino_reto_halteres", "Supino reto halteres", "peito"),
        new("supino_inclinado_barra", "Supino inclinado barra", "peito"),
        new("supino_inclinado_halteres", "Supino inclinado halteres", "peito"),
        new("supino_declinado_barra", "Supino declinado barra", "peito"),
        new("supino_maquina", "Supino máquina", "peito"),
        new("crucifixo_halteres", "Crucifixo halteres", "peito"),
        new("crucifixo_inclinado_halteres", "Crucifixo inclinado halteres", "peito"),
        new("peck_deck", "Peck deck", "peito"),
        new("crossover_polia", "Crossover polia", "peito"),
        new("flexao", "Flexão", "peito"),
        new("paralelas", "Paralelas", "peito"),

        // costas
        new("barra_fixa", "Barra fixa", "costas"),
        new("barra_fixa_supinada", "Barra fixa supinada", "costas"),
        new("puxada_frente", "Puxada frente", "costas"),
        new("puxada_triangulo", "Puxada triângulo", "costas"),
        new("remada_curvada_barra", "Remada curvada barra", "costas"),
        new("remada_unilateral_halter", "Remada unilateral halter", "costas"),
        new("remada_baixa_polia", "Remada baixa polia", "costas"),
        new("remada_maquina", "Remada máquina", "costas"),
        new("remada_cavalinho", "Remada cavalinho", "costas"),
        new("pulldown_corda", "Pulldown corda", "costas"),
        new("levantamento_terra", "Levantamento terra", "costas"),
        new("hiperextensao_lombar", "Hiperextensão lombar", "costas"),

        // ombros
        new("desenvolvimento_barra", "Desenvolvimento barra", "ombros"),
        new("desenvolvimento_halteres", "Desenvolvimento halteres", "ombros"),
        new("desenvolvimento_maquina", "Desenvolvimento máquina", "ombros"),
        new("desenvolvimento_arnold", "Desenvolvimento Arnold", "ombros"),
        new("elevacao_lateral_halteres", "Elevação lateral halteres", "ombros"),
        new("elevacao_lateral_polia", "Elevação lateral polia", "ombros"),
        new("elevacao_frontal", "Elevação frontal", "ombros"),
        new("crucifixo_inverso", "Crucifixo inverso", "ombros"),
        new("face_pull", "Face pull", "ombros"),
        new("remada_alta", "Remada alta", "ombros"),
        new("encolhimento", "Encolhimento", "ombros"),

        // bíceps
        new("rosca_direta_barra", "Rosca direta barra", "biceps"),
        new("rosca_direta_w", "Rosca direta W", "biceps"),
        new("rosca_alternada_halteres", "Rosca alternada halteres", "biceps"),
        new("rosca_martelo", "Rosca martelo", "biceps"),
        new("rosca_scott_maquina", "Rosca Scott máquina", "biceps"),
        new("rosca_scott_barra", "Rosca Scott barra", "biceps"),
        new("rosca_concentrada", "Rosca concentrada", "biceps"),
        new("rosca_polia", "Rosca polia", "biceps"),
        new("rosca_inclinada_halteres", "Rosca inclinada halteres", "biceps"),

        // tríceps
        new("triceps_corda", "Tríceps corda", "triceps"),
        new("triceps_barra_polia", "Tríceps barra polia", "triceps"),
        new("triceps_testa", "Tríceps testa", "triceps"),
        new("triceps_frances", "Tríceps francês", "triceps"),
        new("triceps_coice", "Tríceps coice", "triceps"),
        new("mergulho_banco", "Mergulho banco", "triceps"),
        new("supino_fechado", "Supino fechado", "triceps"),

        // pernas
        new("agachamento_livre", "Agachamento livre", "pernas"),
        new("agachamento_smith", "Agachamento Smith", "pernas"),
        new("agachamento_bulgaro", "Agachamento búlgaro", "pernas"),
        new("agachamento_goblet", "Agachamento goblet", "pernas"),
        new("hack", "Hack", "pernas"),
        new("leg_press_45", "Leg press 45", "pernas"),
        new("cadeira_extensora", "Cadeira extensora", "pernas"),
        new("mesa_flexora", "Mesa flexora", "pernas"),
        new("cadeira_flexora", "Cadeira flexora", "pernas"),
        new("stiff", "Stiff", "pernas"),
        new("afundo", "Afundo", "pernas"),
        new("passada", "Passada", "pernas"),
        new("cadeira_adutora", "Cadeira adutora", "pernas"),
        new("panturrilha_em_pe", "Panturrilha em pé", "pernas"),
        new("panturrilha_sentado", "Panturrilha sentado", "pernas"),

        // glúteos
        new("elevacao_pelvica", "Elevação pélvica", "gluteos"),
        new("cadeira_abdutora", "Cadeira abdutora", "gluteos"),
        new("gluteo_polia", "Glúteo polia", "gluteos"),

        // core
        new("prancha", "Prancha", "core"),
        new("abdominal_supra", "Abdominal supra", "core"),
        new("abdominal_infra", "Abdominal infra", "core"),
        new("abdominal_polia", "Abdominal polia", "core"),
        new("elevacao_pernas", "Elevação de pernas", "core"),
        new("roda_abdominal", "Roda abdominal", "core"),
        new("russian_twist", "Russian twist", "core"),

        // corpo todo / condicionamento
        new("burpee", "Burpee", "corpo_todo"),
        new("kettlebell_swing", "Kettlebell swing", "corpo_todo"),
        new("pular_corda", "Pular corda", "corpo_todo"),
        new("corrida", "Corrida", "corpo_todo"),
        new("bike", "Bike", "corpo_todo"),
    ];

    public static readonly IReadOnlyList<string> Grupos =
        ["peito", "costas", "ombros", "biceps", "triceps", "pernas", "gluteos", "core", "corpo_todo"];

    /// <summary>Catálogo fixo + exercícios incluídos pelo usuário (/exercicios incluir).</summary>
    public static Catalogo Com(IEnumerable<ExercicioPadrao>? incluidos = null) => new([.. Todos, .. incluidos ?? []]);

    public static string Normalizar(string? texto)
    {
        var decomposto = (texto ?? "").Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var c in decomposto)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>"Tríceps testa invertido" → "triceps_testa_invertido".</summary>
    public static string CodigoPara(string nome) =>
        new string(Normalizar(nome).Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray()).Trim('_');
}

public sealed class Catalogo
{
    private readonly Dictionary<string, ExercicioPadrao> _porCodigo;
    private readonly Dictionary<string, ExercicioPadrao> _porNome;

    public Catalogo(IEnumerable<ExercicioPadrao> exercicios)
    {
        Todos = exercicios.ToList();
        _porCodigo = new();
        _porNome = new();
        foreach (var e in Todos)
        {
            _porCodigo.TryAdd(e.Codigo, e);
            _porNome.TryAdd(CatalogoExercicios.Normalizar(e.Nome), e);
        }
    }

    public IReadOnlyList<ExercicioPadrao> Todos { get; }

    public ExercicioPadrao? Codigo(string? codigo) =>
        codigo is not null && _porCodigo.TryGetValue(codigo.Trim().ToLowerInvariant(), out var e) ? e : null;

    /// <summary>Exercício cujo nome padrão é exatamente o texto (sem diferenciar maiúsculas, acentos e espaços).</summary>
    public ExercicioPadrao? NomeExato(string? texto) =>
        _porNome.TryGetValue(CatalogoExercicios.Normalizar(texto), out var e) ? e : null;

    public IEnumerable<ExercicioPadrao> DoGrupo(string? grupo) =>
        Todos.Where(e => e.Grupo == CatalogoExercicios.Normalizar(grupo));

    /// <summary>Lista "codigo: Nome (grupo)" para o contexto do agente.</summary>
    public IEnumerable<string> ParaContexto() => Todos.Select(e => $"{e.Codigo}: {e.Nome} ({e.Grupo})");
}
