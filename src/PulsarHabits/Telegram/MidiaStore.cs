using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using PulsarHabits.Configuracao;

namespace PulsarHabits.Telegram;

/// <summary>Baixa arquivos do Telegram para a pasta de mídia, com hash SHA-256.</summary>
public sealed class MidiaStore(TelegramApi api, IOptions<Opcoes> opcoes)
{
    public async Task<(string Caminho, string Hash)> Baixar(string fileId, long entradaId, CancellationToken ct)
    {
        var info = await api.ObterArquivo(fileId, ct);
        if (string.IsNullOrEmpty(info.FilePath))
            throw new InvalidOperationException("Telegram não devolveu o caminho do arquivo.");

        var agora = DateTime.Now;
        var pasta = Path.Combine(opcoes.Value.PastaMidia, agora.ToString("yyyy"), agora.ToString("MM"));
        Directory.CreateDirectory(pasta);
        var extensao = Path.GetExtension(info.FilePath);
        var destino = Path.Combine(pasta, $"{entradaId}{(string.IsNullOrEmpty(extensao) ? ".jpg" : extensao)}");

        await using (var arquivo = File.Create(destino))
            await api.BaixarArquivo(info.FilePath, arquivo, ct);

        await using var leitura = File.OpenRead(destino);
        var hash = Convert.ToHexString(await SHA256.HashDataAsync(leitura, ct));
        return (destino, hash);
    }
}
