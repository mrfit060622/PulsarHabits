using Xunit;

namespace PulsarHabits.Tests;

/// <summary>Teste que depende de semântica de caminho do Windows (letra de drive). O app roda só no Windows; no CI Linux, fica como ignorado.</summary>
public sealed class FactWindowsAttribute : FactAttribute
{
    public FactWindowsAttribute()
    {
        if (!OperatingSystem.IsWindows()) Skip = "Só no Windows (letra de drive).";
    }
}
