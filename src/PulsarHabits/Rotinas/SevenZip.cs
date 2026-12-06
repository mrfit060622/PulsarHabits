using System.Diagnostics;

namespace PulsarHabits.Rotinas;

/// <summary>
/// Chama o 7z.exe com AES-256 (-mhe=on também esconde os nomes dos arquivos).
/// A senha vai pela entrada padrão (o "-p" sem valor faz o 7-Zip perguntar): nunca na linha de comando nem no log.
/// </summary>
public static class SevenZip
{
    public static async Task Executar(string exe, string senha, IEnumerable<string> argumentos, string? pasta, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(exe)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = pasta ?? Environment.CurrentDirectory,
        };
        foreach (var a in argumentos) psi.ArgumentList.Add(a);
        psi.ArgumentList.Add("-p");   // sem valor: lê da entrada padrão
        psi.ArgumentList.Add("-y");
        psi.ArgumentList.Add("-bso0"); // sem saída normal
        psi.ArgumentList.Add("-bsp0"); // sem progresso

        using var p = Process.Start(psi)!;
        // "Enter password" e, ao criar, "Verify password": a mesma senha duas vezes.
        await p.StandardInput.WriteLineAsync(senha.AsMemory(), ct);
        await p.StandardInput.WriteLineAsync(senha.AsMemory(), ct);
        p.StandardInput.Close();
        var saida = p.StandardOutput.ReadToEndAsync(ct);
        var erro = await p.StandardError.ReadToEndAsync(ct);
        await saida;
        await p.WaitForExitAsync(ct);
        if (p.ExitCode != 0)
            throw new InvalidOperationException($"7-Zip terminou com código {p.ExitCode}: {erro.Trim()}");
    }

    /// <summary>Cria um .7z criptografado com os arquivos/pastas (relativos a <paramref name="pasta"/>).</summary>
    public static Task Criar(string exe, string senha, string arquivo, IEnumerable<string> itens, string pasta, CancellationToken ct) =>
        Executar(exe, senha, new[] { "a", "-t7z", "-mhe=on", "-mx=5", arquivo }.Concat(itens), pasta, ct);

    /// <summary>Acrescenta ao .7z só o que mudou (o arquivo da mídia do mês cresce a cada noite).</summary>
    public static Task Atualizar(string exe, string senha, string arquivo, IEnumerable<string> itens, string pasta, CancellationToken ct) =>
        Executar(exe, senha, new[] { "u", "-t7z", "-mhe=on", "-mx=1", arquivo }.Concat(itens), pasta, ct);

    public static Task Extrair(string exe, string senha, string arquivo, string destino, CancellationToken ct) =>
        Executar(exe, senha, ["x", arquivo, "-o" + destino], null, ct);
}
