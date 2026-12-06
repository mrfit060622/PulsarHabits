namespace PulsarHabits.Corpo;

public sealed record Metas(int Gasto, int Tmb, int MetaKcal, int MetaProteinaG, bool NoPiso, int Piso = 0);

/// <summary>Regras puras de metas: sem banco, sem IA, testadas.</summary>
public static class CalculadoraMetas
{
    /// <summary>
    /// TMB por Mifflin-St Jeor (homem) × fator de atividade pelos dias de treino.
    /// Déficit de 20% na fase de déficit, nunca abaixo do piso: a TMB, ou o piso configurado (/perfil piso, C2.02).
    /// Proteína: 1,8 g/kg (meio da faixa 1,6–2,2).
    /// </summary>
    public static Metas Calcular(double pesoKg, double alturaCm, int idade, int diasTreino, string fase = "deficit", int? pisoKcal = null)
    {
        if (pisoKcal is < PisoMinimo or > PisoMaximo) throw new ArgumentOutOfRangeException(nameof(pisoKcal));
        if (pesoKg is < 30 or > 300) throw new ArgumentOutOfRangeException(nameof(pesoKg));
        if (alturaCm is < 120 or > 230) throw new ArgumentOutOfRangeException(nameof(alturaCm));
        if (idade is < 14 or > 100) throw new ArgumentOutOfRangeException(nameof(idade));

        var tmb = 10 * pesoKg + 6.25 * alturaCm - 5 * idade + 5;
        var fator = diasTreino switch
        {
            <= 1 => 1.2,
            <= 3 => 1.375,
            <= 5 => 1.55,
            _ => 1.725,
        };
        var gasto = tmb * fator;
        var alvo = fase switch
        {
            "deficit" => gasto * 0.8,
            "ganho" => gasto * 1.1,
            _ => gasto,
        };
        double piso = pisoKcal ?? tmb;
        var noPiso = alvo < piso;
        var meta = Math.Max(alvo, piso);
        return new Metas(
            Gasto: (int)Math.Round(gasto),
            Tmb: (int)Math.Round(tmb),
            MetaKcal: (int)(Math.Round(meta / 10) * 10),
            MetaProteinaG: (int)Math.Round(pesoKg * 1.8),
            NoPiso: noPiso,
            Piso: (int)Math.Round(piso));
    }

    /// <summary>Faixa aceita para o piso configurado. Abaixo de 1200 kcal não se sugere dieta sem acompanhamento.</summary>
    public const int PisoMinimo = 1200;
    public const int PisoMaximo = 4000;
}

public static class Peso
{
    /// <summary>
    /// Média dos 7 dias que terminam em <paramref name="ate"/> (inclusive), com <b>uma pesagem por dia</b>:
    /// a última do dia (decisão do usuário em 02/12), para que pesar várias vezes no mesmo dia não pese mais na média.
    /// <paramref name="registros"/> deve vir em ordem cronológica. Nulo se não houver registro.
    /// </summary>
    public static double? Media7Dias(IEnumerable<(DateOnly Dia, double PesoKg)> registros, DateOnly ate)
    {
        var desde = ate.AddDays(-6);
        var janela = registros.Where(r => r.Dia >= desde && r.Dia <= ate)
            .GroupBy(r => r.Dia)
            .Select(g => g.Last().PesoKg)
            .ToList();
        return janela.Count == 0 ? null : Math.Round(janela.Average(), 2);
    }

    /// <summary>Variação semanal em % entre a média de 7 dias atual e a de 7 dias antes. Negativo = perdendo.</summary>
    public static double? RitmoSemanalPercentual(IEnumerable<(DateOnly Dia, double PesoKg)> registros, DateOnly ate)
    {
        var lista = registros.ToList();
        var atual = Media7Dias(lista, ate);
        var anterior = Media7Dias(lista, ate.AddDays(-7));
        if (atual is null || anterior is null || anterior == 0) return null;
        return Math.Round((atual.Value - anterior.Value) / anterior.Value * 100, 2);
    }
}
