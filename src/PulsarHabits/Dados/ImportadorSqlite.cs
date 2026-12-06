using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace PulsarHabits.Dados;

/// <summary>
/// Importação única do banco SQLite do MVP para o PostgreSQL (ADR 0001), mantendo os ids.
/// Lê o SQLite direto (colunas com o nome da propriedade, como o EnsureCreated criou) e grava pelo modelo atual.
/// Recusa rodar se o destino já tiver mensagens (evita importar duas vezes).
/// </summary>
public static class ImportadorSqlite
{
    /// <summary>Tabela antiga no SQLite → entidade. A ordem respeita as chaves estrangeiras.</summary>
    private static readonly (string Tabela, Type Tipo)[] Mapa =
    [
        ("perfil", typeof(Perfil)),
        ("mensagem_entrada", typeof(MensagemEntrada)),
        ("mensagem_saida", typeof(MensagemSaida)),
        ("chamada_ia", typeof(ChamadaIa)),
        ("alerta", typeof(Alerta)),
        ("rotina_execucao", typeof(Rotinas.RotinaExecucao)),
        ("refeicao", typeof(Refeicao)),
        ("item_refeicao", typeof(ItemRefeicao)),
        ("medida", typeof(Medida)),
        ("foto_progresso", typeof(FotoProgresso)),
        ("sessao_treino", typeof(SessaoTreino)),
        ("serie", typeof(SerieTreino)),
    ];

    public static async Task<string> Importar(string caminhoSqlite, AppDbContext destino, CancellationToken ct)
    {
        if (!File.Exists(caminhoSqlite)) return $"Arquivo não encontrado: {caminhoSqlite}";
        if (await destino.Entradas.AnyAsync(ct)) return "O PostgreSQL já tem dados; importação cancelada para não duplicar.";

        await using var origem = new SqliteConnection($"Data Source={caminhoSqlite};Mode=ReadOnly");
        await origem.OpenAsync(ct);
        var relatorio = new StringBuilder();
        await using var tx = await destino.Database.BeginTransactionAsync(ct);

        foreach (var (tabela, tipo) in Mapa)
        {
            var linhas = await Ler(origem, tabela, tipo, ct);
            destino.AddRange(linhas);
            await destino.SaveChangesAsync(ct);
            destino.ChangeTracker.Clear();
            relatorio.AppendLine($"{tabela}: {linhas.Count}");
        }

        // configuracao: exercícios incluídos viram treino.exercicio; ultimo_treinei não é mais usado (ver registro_treinei)
        var (config, exercicios) = await LerConfiguracao(origem, ct);
        destino.Configuracoes.AddRange(config);
        destino.ExerciciosIncluidos.AddRange(exercicios);
        await destino.SaveChangesAsync(ct);
        relatorio.AppendLine($"configuracao: {config.Count} · exercicios incluídos: {exercicios.Count}");

        await AjustarSequencias(destino, ct);
        await tx.CommitAsync(ct);
        return relatorio.ToString().Replace("\r\n", "\n").TrimEnd();
    }

    private static async Task<List<object>> Ler(SqliteConnection c, string tabela, Type tipo, CancellationToken ct)
    {
        var props = tipo.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanWrite && Simples(p.PropertyType))
            .ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);
        var lista = new List<object>();
        await using var cmd = c.CreateCommand();
        cmd.CommandText = $"SELECT * FROM \"{tabela}\" ORDER BY 1";
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            var item = Activator.CreateInstance(tipo)!;
            for (var i = 0; i < r.FieldCount; i++)
            {
                if (!props.TryGetValue(r.GetName(i), out var p) || r.IsDBNull(i)) continue;
                p.SetValue(item, Converter(r.GetValue(i), p.PropertyType));
            }
            lista.Add(item);
        }
        return lista;
    }

    private static bool Simples(Type t)
    {
        t = Nullable.GetUnderlyingType(t) ?? t;
        return t.IsPrimitive || t.IsEnum || t == typeof(string) || t == typeof(DateTime) || t == typeof(DateOnly) || t == typeof(decimal);
    }

    internal static object? Converter(object valor, Type alvo)
    {
        var t = Nullable.GetUnderlyingType(alvo) ?? alvo;
        var ci = CultureInfo.InvariantCulture;
        if (t == typeof(DateTime))
            return DateTime.SpecifyKind(DateTime.Parse((string)valor, ci, DateTimeStyles.None), DateTimeKind.Utc);
        if (t == typeof(DateOnly)) return DateOnly.Parse((string)valor, ci);
        if (t == typeof(bool)) return Convert.ToInt64(valor, ci) != 0;
        if (t.IsEnum) return Enum.ToObject(t, Convert.ToInt64(valor, ci));
        return Convert.ChangeType(valor, t, ci);
    }

    private static async Task<(List<ConfiguracaoItem>, List<ExercicioIncluido>)> LerConfiguracao(SqliteConnection c, CancellationToken ct)
    {
        var config = new List<ConfiguracaoItem>();
        var exercicios = new List<ExercicioIncluido>();
        foreach (var item in (await Ler(c, "configuracao", typeof(ConfiguracaoItem), ct)).Cast<ConfiguracaoItem>())
        {
            if (item.Chave == "ultimo_treinei") continue;
            if (item.Chave.StartsWith("exercicio:"))
            {
                using var json = JsonDocument.Parse(item.Valor);
                exercicios.Add(new ExercicioIncluido
                {
                    Codigo = item.Chave["exercicio:".Length..],
                    Nome = json.RootElement.GetProperty("Nome").GetString()!,
                    Grupo = json.RootElement.GetProperty("Grupo").GetString()!,
                    IncluidoEm = DateTime.UtcNow,
                });
                continue;
            }
            config.Add(item);
        }
        return (config, exercicios);
    }

    /// <summary>Depois de inserir com id explícito, a identidade continua do maior id.</summary>
    private static async Task AjustarSequencias(AppDbContext db, CancellationToken ct)
    {
        foreach (var e in db.Model.GetEntityTypes())
        {
            var chave = e.FindPrimaryKey()?.Properties;
            if (chave is not { Count: 1 } || chave[0].ClrType != typeof(long)) continue;
            var tabela = $"\"{e.GetSchema()}\".\"{e.GetTableName()}\"";
            var coluna = chave[0].GetColumnName();
            // Identificadores vêm do modelo do EF (código), não de entrada do usuário; não dá para parametrizar nome de tabela.
#pragma warning disable EF1002
            await db.Database.ExecuteSqlRawAsync(
                $"SELECT setval(pg_get_serial_sequence('{tabela}', '{coluna}'), COALESCE((SELECT MAX(\"{coluna}\") FROM {tabela}), 0) + 1, false)", ct);
#pragma warning restore EF1002
        }
    }
}
