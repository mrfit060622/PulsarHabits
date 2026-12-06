using Microsoft.EntityFrameworkCore;
using Serilog;
using PulsarHabits.Alertas;
using PulsarHabits.Configuracao;
using PulsarHabits.Corpo;
using PulsarHabits.Dados;
using PulsarHabits.IA;
using PulsarHabits.Nutricao;
using PulsarHabits.Rotinas;
using PulsarHabits.Telegram;
using PulsarHabits.Treino;

var builder = Host.CreateApplicationBuilder(args);
// Configuração local (criada por scripts\configurar.ps1) e, por cima, variáveis de ambiente PH_*
var arquivoConfig = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PulsarHabits", "config.json");
builder.Configuration.AddJsonFile(arquivoConfig, optional: true, reloadOnChange: false);
builder.Configuration.AddEnvironmentVariables(prefix: "PH_");

// ---- opções (PH_TELEGRAM_TOKEN → TelegramToken etc.)
var opcoes = new Opcoes();
opcoes.TelegramToken = builder.Configuration["TELEGRAM_TOKEN"] ?? opcoes.TelegramToken;
if (long.TryParse(builder.Configuration["CHAT_ID"], out var chatId)) opcoes.ChatId = chatId;
opcoes.BridgeUrl = builder.Configuration["BRIDGE_URL"] ?? opcoes.BridgeUrl;
opcoes.BridgeToken = builder.Configuration["BRIDGE_TOKEN"] ?? opcoes.BridgeToken;
opcoes.DataDir = builder.Configuration["DATA_DIR"] ?? opcoes.DataDir;
opcoes.BackupDir = builder.Configuration["BACKUP_DIR"] ?? opcoes.BackupDir;
opcoes.PostgresSenha = builder.Configuration["POSTGRES_APP_PASSWORD"] ?? opcoes.PostgresSenha;
opcoes.PostgresHost = builder.Configuration["POSTGRES_HOST"] ?? opcoes.PostgresHost;
opcoes.PostgresBin = builder.Configuration["POSTGRES_BIN"] ?? opcoes.PostgresBin;
opcoes.SevenZipExe = builder.Configuration["SEVENZIP"] ?? opcoes.SevenZipExe;
opcoes.HealthcheckWorkerUrl = builder.Configuration["HEALTHCHECK_WORKER_URL"] ?? opcoes.HealthcheckWorkerUrl;
opcoes.Validar();
Directory.CreateDirectory(opcoes.DataDir);
Directory.CreateDirectory(opcoes.PastaMidia);
builder.Services.AddSingleton(Microsoft.Extensions.Options.Options.Create(opcoes));

// ---- logs
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft", Serilog.Events.LogEventLevel.Warning)
    .MinimumLevel.Override("System.Net.Http", Serilog.Events.LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .WriteTo.File(Path.Combine(opcoes.PastaLogs, "sistema-.log"), rollingInterval: RollingInterval.Day, retainedFileCountLimit: 30,
        outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss} [{Level:u3}] {Correlacao} {Message:lj}{NewLine}{Exception}")
    .CreateLogger();
builder.Services.AddSerilog();

// ---- serviço do Windows (sem efeito ao rodar no console)
builder.Services.AddWindowsService(o => o.ServiceName = "PulsarHabits");

// ---- banco
builder.Services.AddDbContext<AppDbContext>(o => AppDbContextDesignFactory.Configurar(o, opcoes.ConexaoPostgres));

// ---- integrações
builder.Services.AddHttpClient<TelegramApi>(c => c.Timeout = TimeSpan.FromSeconds(60));
builder.Services.AddHttpClient<IAiEngine, ClaudeBridgeEngine>(c => c.Timeout = Timeout.InfiniteTimeSpan);
builder.Services.AddScoped<MidiaStore>();

// ---- domínio
builder.Services.AddScoped<NutricaoService>();
builder.Services.AddScoped<CorpoService>();
builder.Services.AddScoped<PulsarHabits.Ingles.InglesService>();
builder.Services.AddScoped<MotorRegras>();
builder.Services.AddSingleton<IRegra, RegraTreinoPerdido>();
builder.Services.AddSingleton<IRegra, RegraRefeicaoSemRegistro>();
builder.Services.AddSingleton<IRegra, RegraProteinaBaixa>();
builder.Services.AddSingleton<IRegra, RegraPerdaRapida>();

// ---- roteamento de mensagens
builder.Services.AddScoped<Roteador>();
builder.Services.AddScoped<IFluxoFoto, FluxoFoto>();
builder.Services.AddScoped<IFluxoTextoLivre, FluxoTextoLivre>();
builder.Services.AddScoped<IFluxoCallback, CallbackFoto>();
builder.Services.AddScoped<IFluxoCallback, CallbackRefeicao>();
builder.Services.AddScoped<IFluxoCallback, CallbackPeso>();
builder.Services.AddScoped<IFluxoCallback, PulsarHabits.Corpo.CallbackPerfil>();
builder.Services.AddScoped<IFluxoCallback, CallbackBoxe>();
builder.Services.AddScoped<IFluxoCallback, CallbackRepetir>();
builder.Services.AddScoped<IFluxoCallback, CallbackDesfazer>();
builder.Services.AddScoped<IFluxoCallback, PulsarHabits.Ingles.CallbackIngles>();
builder.Services.AddScoped<IComando, ComandoStart>();
builder.Services.AddScoped<IComando, ComandoAjuda>();
builder.Services.AddScoped<IComando, ComandoPausa>();
builder.Services.AddScoped<PulsarHabits.IA.RoteadorIa>();
builder.Services.AddScoped<IComando, ComandoSilencio>();
builder.Services.AddScoped<IComando, ComandoTom>();
builder.Services.AddScoped<IComando, ComandoStatus>();
builder.Services.AddScoped<IComando, ComandoPerfil>();
builder.Services.AddScoped<IComando, ComandoComi>();
builder.Services.AddScoped<IComando, PulsarHabits.Nutricao.ComandoPorcoes>();
builder.Services.AddScoped<IComando, ComandoRefeicao>();
builder.Services.AddScoped<IComando, ComandoDesfazer>();
builder.Services.AddScoped<IComando, ComandoHoje>();
builder.Services.AddScoped<IComando, ComandoPeso>();
builder.Services.AddScoped<IComando, ComandoCintura>();
builder.Services.AddScoped<IComando, ComandoTreinei>();
builder.Services.AddScoped<IComando, ComandoTreino>();
builder.Services.AddScoped<IComando, ComandoPlano>();
builder.Services.AddScoped<IComando, ComandoBoxe>();
builder.Services.AddScoped<IComando, ComandoRecordes>();
builder.Services.AddScoped<IComando, ComandoExercicios>();
builder.Services.AddScoped<IComando, PulsarHabits.Ingles.ComandoIngles>();

// ---- processos em segundo plano
builder.Services.AddHostedService<TelegramPoller>();
builder.Services.AddHostedService<InboxProcessor>();
builder.Services.AddHostedService<OutboxSender>();
builder.Services.AddHostedService<Agendador>();
// C1.13: o log de System.Net.Http fica em Warning (acima), então a URL do ping não vai para o log.
builder.Services.AddHttpClient(nameof(PulsarHabits.Monitoramento.Healthchecks), c => c.Timeout = TimeSpan.FromSeconds(30));
builder.Services.AddHostedService<PulsarHabits.Monitoramento.Healthchecks>();

var host = builder.Build();

// Migrations do EF Core (ADR 0001): o banco sobe sempre na versão do código.
using (var scope = host.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    // Depois de um reboot o worker pode subir antes do serviço postgresql-18: espera até 3 min.
    for (var tentativa = 1; !await db.Database.CanConnectAsync() && tentativa <= 36; tentativa++)
    {
        Log.Warning("PostgreSQL ainda indisponível (tentativa {N}); aguardando 5 s", tentativa);
        await Task.Delay(TimeSpan.FromSeconds(5));
    }
    db.Database.Migrate();

    // Aceite da C2.08 (scripts	estar-treinei.ps1): frases de tests	reinei.json no agente real, sem subir o worker.
    var aceite = Array.IndexOf(args, "--aceite-treinei");
    if (aceite >= 0)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        var arquivo = aceite + 1 < args.Length ? args[aceite + 1] : Path.Combine("tests", "treinei.json");
        var catalogo = CatalogoExercicios.Com(await ExerciciosIncluidos.Carregar(db, CancellationToken.None));
        var (acertos, total) = await AceiteTreinei.Rodar(scope.ServiceProvider.GetRequiredService<IAiEngine>(), catalogo,
            AceiteTreinei.Ler(await File.ReadAllTextAsync(arquivo)), Console.WriteLine, CancellationToken.None);
        Log.CloseAndFlush();
        Environment.ExitCode = acertos == total ? 0 : 1;
        return;
    }

    // Uma vez só, com o worker parado: PulsarHabits.exe --importar-sqlite [caminho do sistema.db]
    var i = Array.IndexOf(args, "--importar-sqlite");
    if (i >= 0)
    {
        var origem = i + 1 < args.Length ? args[i + 1] : opcoes.CaminhoBancoSqlite;
        var relatorio = await ImportadorSqlite.Importar(origem, db, CancellationToken.None);
        Console.WriteLine(relatorio);
        Log.Information("Importação do SQLite: {Relatorio}", relatorio);
        Log.CloseAndFlush();
        return;
    }
}

Log.Information("PulsarHabits iniciando. Dados em {Dir}", opcoes.DataDir);
try
{
    host.Run();
}
finally
{
    Log.CloseAndFlush();
}
