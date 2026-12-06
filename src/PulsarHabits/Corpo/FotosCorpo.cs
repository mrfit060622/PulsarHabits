using PulsarHabits.Dados;

namespace PulsarHabits.Corpo;

/// <summary>
/// Conjunto de fotos do corpo: frente, lado e costas no mesmo dia. Cada pose é comparada com a mesma pose
/// do conjunto anterior (o dia mais recente antes de hoje que tem foto). Regra pura.
/// </summary>
public static class FotosCorpo
{
    public static readonly string[] Poses = ["frente", "lado", "costas"];
    public const int MaximoAnteriores = 3;

    /// <summary>"Frente", "perfil", "lateral", "back"... → frente | lado | costas | outra.</summary>
    public static string NormalizarPose(string? pose)
    {
        var p = (pose ?? "").Trim().ToLowerInvariant();
        if (p.StartsWith("frent") || p.StartsWith("front")) return "frente";
        if (p.StartsWith("lad") || p.StartsWith("lat") || p.StartsWith("perfil") || p.StartsWith("side")) return "lado";
        if (p.StartsWith("cost") || p.StartsWith("back") || p.StartsWith("trás") || p.StartsWith("tras")) return "costas";
        return "outra";
    }

    /// <summary>
    /// Fotos "antes": as do dia mais recente anterior a hoje. Foto do mesmo dia não serve de "antes"
    /// (senão o lado seria comparado com a frente). Uma por pose (a mais recente); fotos antigas sem pose entram até 3.
    /// </summary>
    public static IReadOnlyList<FotoProgresso> Anteriores(IEnumerable<FotoProgresso> fotos, DateOnly hoje)
    {
        var antes = fotos.Where(f => f.DiaLocal < hoje).ToList();
        if (antes.Count == 0) return [];
        var dia = antes.Max(f => f.DiaLocal);
        var doDia = antes.Where(f => f.DiaLocal == dia).OrderByDescending(f => f.RegistradaEm).ToList();
        var comPose = doDia.Where(f => f.Pose is not null).GroupBy(f => f.Pose).Select(g => g.First());
        var semPose = doDia.Where(f => f.Pose is null);
        return comPose.Concat(semPose).Take(MaximoAnteriores).OrderBy(f => f.RegistradaEm).ToList();
    }

    /// <summary>Poses do conjunto que ainda faltam hoje.</summary>
    public static IReadOnlyList<string> Faltam(IEnumerable<string?> posesDeHoje)
    {
        var feitas = posesDeHoje.Select(NormalizarPose).ToHashSet();
        return Poses.Where(p => !feitas.Contains(p)).ToList();
    }

    /// <summary>Linha final: o que falta do conjunto, ou o pedido de peso e cintura quando completou.</summary>
    public static string LinhaConjunto(IReadOnlyList<string?> posesDeHoje)
    {
        var faltam = Faltam(posesDeHoje);
        var feitas = Poses.Length - faltam.Count;
        return faltam.Count == 0
            ? "Conjunto de hoje completo: frente, lado e costas. Registre também /peso e /cintura."
            : $"Foto {feitas} de 3 de hoje. Falta: {string.Join(", ", faltam)}.";
    }
}
