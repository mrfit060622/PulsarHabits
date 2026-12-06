namespace PulsarHabits.Configuracao;

/// <summary>
/// Configuração vinda de variáveis de ambiente (prefixo PH_) ou appsettings.
/// Segredos (token) só por variável de ambiente.
/// </summary>
public sealed class Opcoes
{
    /// <summary>PH_TELEGRAM_TOKEN</summary>
    public string TelegramToken { get; set; } = "";

    /// <summary>PH_CHAT_ID — único chat autorizado.</summary>
    public long ChatId { get; set; }

    /// <summary>PH_BRIDGE_URL</summary>
    public string BridgeUrl { get; set; } = "http://127.0.0.1:8765";

    /// <summary>PH_BRIDGE_TOKEN (opcional, enquanto o bridge estiver só em localhost)</summary>
    public string BridgeToken { get; set; } = "";

    /// <summary>PH_DATA_DIR — banco, mídia e logs. Padrão: %LOCALAPPDATA%\PulsarHabits</summary>
    public string DataDir { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PulsarHabits");

    /// <summary>PH_BACKUP_DIR — pasta sincronizada com a nuvem (Google Drive/OneDrive). Vazio = sem backup.</summary>
    public string BackupDir { get; set; } = "";

    /// <summary>Fuso para tudo que é mostrado ao usuário e para as rotinas.</summary>
    public string FusoHorario { get; set; } = "America/Sao_Paulo";

    /// <summary>Banco SQLite do MVP (até 02/12). Só para a importação: --importar-sqlite.</summary>
    public string CaminhoBancoSqlite => Path.Combine(DataDir, "sistema.db");

    /// <summary>PostgreSQL local (ADR 0001). A senha vem do config.json: POSTGRES_APP_PASSWORD.</summary>
    public string PostgresHost { get; set; } = "127.0.0.1";
    public int PostgresPorta { get; set; } = 5432;
    public string PostgresBanco { get; set; } = "pulsar_habits";
    public string PostgresUsuario { get; set; } = "pulsar_app";
    public string PostgresSenha { get; set; } = "";
    /// <summary>Pasta bin do PostgreSQL (pg_dump para o backup).</summary>
    public string PostgresBin { get; set; } = @"C:\Program Files\PostgreSQL\18\bin";

    public string ConexaoPostgres => new Npgsql.NpgsqlConnectionStringBuilder
    {
        Host = PostgresHost,
        Port = PostgresPorta,
        Database = PostgresBanco,
        Username = PostgresUsuario,
        Password = PostgresSenha,
    }.ConnectionString;
    /// <summary>PH_SEVENZIP — 7z.exe para o backup criptografado (C1.12).</summary>
    public string SevenZipExe { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "7-Zip", "7z.exe");
    /// <summary>Nome da credencial genérica com a senha do backup no Gerenciador de Credenciais.</summary>
    public string CredencialBackup { get; set; } = "PulsarHabits-backup";

    /// <summary>HEALTHCHECK_WORKER_URL — ping do Healthchecks.io (C1.13). Vazio = desligado. Nunca logar.</summary>
    public string HealthcheckWorkerUrl { get; set; } = "";

    public string PastaMidia => Path.Combine(DataDir, "midia");
    public string PastaLogs => Path.Combine(DataDir, "logs");

    public void Validar()
    {
        if (string.IsNullOrWhiteSpace(TelegramToken))
            throw new InvalidOperationException("Defina a variável de ambiente PH_TELEGRAM_TOKEN.");
        if (ChatId == 0)
            throw new InvalidOperationException("Defina a variável de ambiente PH_CHAT_ID.");
        if (string.IsNullOrWhiteSpace(PostgresSenha))
            throw new InvalidOperationException("Defina POSTGRES_APP_PASSWORD no config.json.");
    }
}
