using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace PulsarHabits.Dados;

/// <summary>
/// PostgreSQL com migrations (ADR 0001). Esquemas por área: core, nutricao, corpo, treino.
/// Os testes usam o mesmo modelo em SQLite em memória (que ignora o esquema).
/// </summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public const string TabelaMigrations = "__ef_migrations";
    public const string EsquemaCore = "core";

    public DbSet<MensagemEntrada> Entradas => Set<MensagemEntrada>();
    public DbSet<MensagemSaida> Saidas => Set<MensagemSaida>();
    public DbSet<Perfil> Perfis => Set<Perfil>();
    public DbSet<ConfiguracaoItem> Configuracoes => Set<ConfiguracaoItem>();
    public DbSet<ChamadaIa> ChamadasIa => Set<ChamadaIa>();
    public DbSet<Rotinas.Rotina> Rotinas => Set<Rotinas.Rotina>();
    public DbSet<Alerta> Alertas => Set<Alerta>();
    public DbSet<Refeicao> Refeicoes => Set<Refeicao>();
    public DbSet<ItemRefeicao> ItensRefeicao => Set<ItemRefeicao>();
    public DbSet<MetaDiaria> MetasDiarias => Set<MetaDiaria>();
    public DbSet<PorcaoHabitual> PorcoesHabituais => Set<PorcaoHabitual>();
    public DbSet<Medida> Medidas => Set<Medida>();
    public DbSet<FotoProgresso> FotosProgresso => Set<FotoProgresso>();
    public DbSet<SessaoTreino> SessoesTreino => Set<SessaoTreino>();
    public DbSet<PlanoTreino> Planos => Set<PlanoTreino>();
    public DbSet<SerieTreino> Series => Set<SerieTreino>();
    public DbSet<BoxeBloco> BoxeBlocos => Set<BoxeBloco>();
    public DbSet<Recorde> Recordes => Set<Recorde>();
    public DbSet<RegistroTreinei> RegistrosTreinei => Set<RegistroTreinei>();
    public DbSet<ExercicioIncluido> ExerciciosIncluidos => Set<ExercicioIncluido>();
    public DbSet<LicaoIngles> LicoesIngles => Set<LicaoIngles>();
    public DbSet<CartaoIngles> CartoesIngles => Set<CartaoIngles>();
    public DbSet<RevisaoCartao> RevisoesCartao => Set<RevisaoCartao>();

    /// <summary>Todo DateTime é UTC (timestamptz). Valores lidos do SQLite antigo vêm sem Kind: são marcados como UTC.</summary>
    private sealed class UtcConverter() : ValueConverter<DateTime, DateTime>(
        v => v.Kind == DateTimeKind.Utc ? v : DateTime.SpecifyKind(v, DateTimeKind.Utc),
        v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

    protected override void ConfigureConventions(ModelConfigurationBuilder c)
    {
        c.Properties<DateTime>().HaveConversion<UtcConverter>();
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        // ---- core
        b.Entity<MensagemEntrada>(e =>
        {
            e.ToTable("mensagem_entrada", EsquemaCore);
            e.HasIndex(x => x.UpdateId).IsUnique();
            e.HasIndex(x => new { x.Status, x.ProximaTentativaEm });
            e.HasIndex(x => x.MidiaGrupo);
        });
        b.Entity<MensagemSaida>(e =>
        {
            e.ToTable("mensagem_saida", EsquemaCore);
            e.HasIndex(x => new { x.Status, x.ProximaTentativaEm });
        });
        b.Entity<Perfil>().ToTable("perfil", EsquemaCore);
        b.Entity<ConfiguracaoItem>(e =>
        {
            e.ToTable("configuracao", EsquemaCore);
            e.HasKey(x => x.Chave);
        });
        b.Entity<ChamadaIa>().ToTable("chamada_ia", EsquemaCore);
        b.Entity<Alerta>(e =>
        {
            e.ToTable("alerta", EsquemaCore);
            e.HasIndex(x => new { x.Regra, x.CriadoEm });
        });
        b.Entity<Rotinas.Rotina>(e =>
        {
            e.ToTable("rotina", EsquemaCore);
            e.HasKey(x => x.Nome);
            e.HasData(PulsarHabits.Rotinas.Rotina.Iniciais);
        });
        b.Entity<Rotinas.RotinaExecucao>(e =>
        {
            e.ToTable("rotina_execucao", EsquemaCore);
            e.HasIndex(x => new { x.Nome, x.DiaLocal }).IsUnique();
        });

        // ---- nutricao
        b.Entity<Refeicao>(e =>
        {
            e.ToTable("refeicao", "nutricao");
            e.HasIndex(x => new { x.DiaLocal, x.Status });
            e.HasMany(x => x.Itens).WithOne().HasForeignKey(i => i.RefeicaoId).OnDelete(DeleteBehavior.Cascade);
            e.Ignore(x => x.KcalMedia);
            e.Ignore(x => x.KcalMin);
            e.Ignore(x => x.KcalMax);
            e.Ignore(x => x.ProteinaG);
        });
        b.Entity<ItemRefeicao>().ToTable("item_refeicao", "nutricao");
        b.Entity<PlanoTreino>(e =>
        {
            e.ToTable("plano", "treino");
            e.HasIndex(x => x.Versao).IsUnique();
        });
        b.Entity<PorcaoHabitual>(e =>
        {
            e.ToTable("porcao_habitual", "nutricao");
            e.HasKey(x => x.Chave);
        });
        b.Entity<MetaDiaria>(e =>
        {
            e.ToTable("meta_diaria", "nutricao");
            e.HasIndex(x => x.VigenteDesde);
        });

        // ---- corpo
        b.Entity<Medida>(e =>
        {
            e.ToTable("medida", "corpo");
            e.HasIndex(x => x.DiaLocal);
        });
        b.Entity<FotoProgresso>(e =>
        {
            e.ToTable("foto_progresso", "corpo");
            e.HasIndex(x => x.Hash);
        });

        // ---- treino
        b.Entity<SessaoTreino>(e =>
        {
            e.ToTable("sessao", "treino");
            e.HasIndex(x => x.DiaLocal);
            e.HasMany(x => x.Series).WithOne().HasForeignKey(s => s.SessaoId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Boxe).WithOne(b => b.Sessao).HasForeignKey(b => b.SessaoId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<BoxeBloco>().ToTable("boxe_sessao", "treino");
        b.Entity<Recorde>(e =>
        {
            e.ToTable("recorde", "treino");
            e.HasIndex(x => x.Exercicio);
            e.HasOne(x => x.Registro).WithMany().HasForeignKey(x => x.RegistroId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<SerieTreino>().ToTable("serie", "treino");
        b.Entity<RegistroTreinei>(e =>
        {
            e.ToTable("registro_treinei", "treino");
            e.HasIndex(x => x.RegistradoEm);
            e.HasOne(x => x.Sessao).WithMany().HasForeignKey(x => x.SessaoId).OnDelete(DeleteBehavior.Cascade);
            // apagar o registro não apaga as séries sozinho: o /desfazer remove as séries explicitamente
            e.HasMany(x => x.Series).WithOne().HasForeignKey(s => s.RegistroId).OnDelete(DeleteBehavior.SetNull);
            e.HasMany(x => x.Boxe).WithOne().HasForeignKey(b => b.RegistroId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<ExercicioIncluido>(e =>
        {
            e.ToTable("exercicio", "treino");
            e.HasKey(x => x.Codigo);
        });

        // ---- ingles (ADR 0002)
        b.Entity<LicaoIngles>(e =>
        {
            e.ToTable("licao", "ingles");
            e.HasIndex(x => x.DiaLocal).IsUnique();
        });
        b.Entity<CartaoIngles>(e =>
        {
            e.ToTable("cartao", "ingles");
            e.HasIndex(x => x.ProximaRevisao);
            e.HasOne<LicaoIngles>().WithMany().HasForeignKey(x => x.LicaoId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<RevisaoCartao>(e =>
        {
            e.ToTable("revisao_cartao", "ingles");
            e.HasOne<CartaoIngles>().WithMany().HasForeignKey(x => x.CartaoId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}

/// <summary>Só para o `dotnet ef migrations add`: o modelo não depende da conexão real.</summary>
public sealed class AppDbContextDesignFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args) =>
        new(Configurar(new DbContextOptionsBuilder<AppDbContext>(),
            "Host=127.0.0.1;Database=pulsar_habits;Username=pulsar_app").Options);

    public static T Configurar<T>(T o, string conexao) where T : DbContextOptionsBuilder
    {
        o.UseNpgsql(conexao, n => n.MigrationsHistoryTable(AppDbContext.TabelaMigrations, AppDbContext.EsquemaCore))
         .UseSnakeCaseNamingConvention();
        return o;
    }
}
