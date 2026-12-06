namespace PulsarHabits.Treino;

public sealed record ResultadoInclusao(ExercicioPadrao? Novo, string Mensagem);

/// <summary>
/// Regra pura do "/exercicios incluir Nome[, grupo]": valida o nome, deduz o grupo pelo nome quando não informado
/// e recusa duplicado. Quem grava é o comando.
/// </summary>
public static class InclusaoExercicio
{
    // Ordem importa: o primeiro grupo cuja palavra aparece no nome vence ("elevação pélvica" é glúteo, não ombro).
    private static readonly (string Grupo, string[] Palavras)[] PistasDeGrupo =
    [
        ("triceps", ["triceps", "mergulho", "frances", "coice"]),
        ("biceps", ["biceps", "rosca"]),
        ("gluteos", ["gluteo", "abdutora", "pelvica"]),
        ("ombros", ["ombro", "desenvolvimento", "elevacao lateral", "elevacao frontal", "face pull", "encolhimento", "deltoide"]),
        ("costas", ["costas", "remada", "puxada", "pulldown", "barra fixa", "terra", "lombar", "pullover"]),
        ("peito", ["peito", "supino", "crucifixo", "peck", "crossover", "flexao", "voador"]),
        ("pernas", ["perna", "agachamento", "leg", "extensora", "flexora", "stiff", "afundo", "passada", "panturrilha", "adutora", "hack", "quadriceps", "posterior"]),
        ("core", ["abdominal", "abdomen", "prancha", "core", "obliquo"]),
    ];

    public static string? DeduzirGrupo(string nome)
    {
        var n = CatalogoExercicios.Normalizar(nome);
        return PistasDeGrupo.FirstOrDefault(p => p.Palavras.Any(n.Contains)).Grupo;
    }

    public static string? GrupoValido(string? texto)
    {
        var g = CatalogoExercicios.Normalizar(texto).Replace(' ', '_');
        if (g == "gluteo") g = "gluteos";
        if (g == "ombro") g = "ombros";
        if (g == "perna") g = "pernas";
        return CatalogoExercicios.Grupos.Contains(g) ? g : null;
    }

    public static ResultadoInclusao Interpretar(string argumentos, Catalogo catalogo)
    {
        var partes = argumentos.Split(',', 2, StringSplitOptions.TrimEntries);
        var nome = string.Join(' ', partes[0].Split(' ', StringSplitOptions.RemoveEmptyEntries));
        var grupos = string.Join(", ", CatalogoExercicios.Grupos);

        if (nome.Length < 3 || nome.Length > 60 || !nome.Any(char.IsLetter))
            return new(null, "Use: /exercicios incluir Tríceps testa invertido (opcional: , triceps)");

        var existente = catalogo.NomeExato(nome);
        if (existente is not null)
            return new(null, $"Já existe: {existente.Nome} ({existente.Grupo}). Use esse nome no /treinei.");

        string? grupo;
        if (partes.Length == 2 && partes[1].Length > 0)
        {
            grupo = GrupoValido(partes[1]);
            if (grupo is null) return new(null, $"Grupo \"{partes[1]}\" não existe. Grupos: {grupos}.");
        }
        else
        {
            grupo = DeduzirGrupo(nome);
            if (grupo is null)
                return new(null, $"Não sei o grupo de \"{nome}\". Envie: /exercicios incluir {nome}, <grupo>\nGrupos: {grupos}.");
        }

        nome = char.ToUpperInvariant(nome[0]) + nome[1..];
        var codigo = CatalogoExercicios.CodigoPara(nome);
        if (catalogo.Codigo(codigo) is not null) codigo = "u_" + codigo;

        var novo = new ExercicioPadrao(codigo, nome, grupo);
        return new(novo, $"Incluído: {novo.Nome} ({novo.Grupo}). Já pode usar: /treinei {novo.Nome} 4x10 20kg");
    }
}
