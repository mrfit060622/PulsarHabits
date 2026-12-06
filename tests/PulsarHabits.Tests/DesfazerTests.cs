using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PulsarHabits.Corpo;
using PulsarHabits.Dados;
using PulsarHabits.Telegram;
using Xunit;

namespace PulsarHabits.Tests;

/// <summary>/desfazer e foto repetida contra SQLite em memória.</summary>
public sealed class DesfazerTests : IDisposable
{
    private static readonly DateTime Agora = DateTime.UtcNow;
    private static readonly DateOnly Hoje = DateOnly.FromDateTime(Horario.ParaLocal(Agora));
    private readonly SqliteConnection _conexao = new("DataSource=:memory:");
    private readonly AppDbContext _db;

    public DesfazerTests()
    {
        _conexao.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conexao).Options);
        _db.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _db.Dispose();
        _conexao.Dispose();
    }

    private async Task<Desfazivel?> Ultimo() => Desfazer.MaisRecente(await Desfazer.Candidatos(_db, Agora, default));

    /// <summary>Simula um /treinei: grava as séries na sessão do dia e o registro para o /desfazer.</summary>
    private async Task Treinei(DateTime em, string texto, int boxe, params string[] exercicios)
    {
        var sessao = await _db.SessoesTreino.Include(s => s.Series).FirstOrDefaultAsync(s => s.DiaLocal == Hoje);
        var anterior = sessao?.TextoOriginal;
        if (sessao is null)
        {
            sessao = new SessaoTreino { DiaLocal = Hoje, RegistradaEm = em, TextoOriginal = texto };
            _db.SessoesTreino.Add(sessao);
        }
        else sessao.TextoOriginal += "; " + texto;
        var novas = exercicios.Select(e => new SerieTreino { Exercicio = e, Grupo = "biceps", Series = 4, Repeticoes = 10, CargaKg = 30 }).ToList();
        sessao.Series.AddRange(novas);
        if (boxe > 0) sessao.BoxeRounds = (sessao.BoxeRounds ?? 0) + boxe;
        _db.RegistrosTreinei.Add(new RegistroTreinei { Sessao = sessao, RegistradoEm = em, Texto = texto, TextoAnterior = anterior, BoxeRounds = boxe, Series = novas });
        await _db.SaveChangesAsync();
    }

    [Fact]
    public async Task Escolhe_o_registro_mais_recente_entre_os_tipos()
    {
        _db.Medidas.Add(new Medida { RegistradaEm = Agora.AddHours(-3), DiaLocal = Hoje, PesoKg = 94.6 });
        _db.Refeicoes.Add(new Refeicao
        {
            RegistradaEm = Agora.AddHours(-1), DiaLocal = Hoje, Tipo = "almoco", Status = StatusRefeicao.Confirmada,
            Itens = [new ItemRefeicao { Alimento = "arroz", KcalMin = 200, KcalMax = 300 }],
        });
        _db.Refeicoes.Add(new Refeicao { RegistradaEm = Agora, DiaLocal = Hoje, Status = StatusRefeicao.Rascunho }); // rascunho não conta
        await _db.SaveChangesAsync();

        var u = await Ultimo();

        Assert.Equal("refeicao", u!.Tipo);
        Assert.Contains("Refeição (almoço)", u.Descricao);
        Assert.Contains("arroz", u.Descricao);
    }

    [Fact]
    public async Task Desfazer_refeicao_descarta_e_peso_remove()
    {
        var r = new Refeicao { RegistradaEm = Agora, DiaLocal = Hoje, Status = StatusRefeicao.Confirmada };
        var m = new Medida { RegistradaEm = Agora, DiaLocal = Hoje, PesoKg = 94.6 };
        _db.AddRange(r, m);
        await _db.SaveChangesAsync();

        Assert.Equal("Refeição desfeita: não conta mais no dia.", await Desfazer.Aplicar(_db, "refeicao", r.Id, default));
        Assert.Equal("Peso desfeito.", await Desfazer.Aplicar(_db, "medida", m.Id, default));
        await _db.SaveChangesAsync();

        Assert.Equal(StatusRefeicao.Descartada, (await _db.Refeicoes.SingleAsync()).Status);
        Assert.Empty(_db.Medidas);
        Assert.Contains("já não existe", await Desfazer.Aplicar(_db, "medida", m.Id, default)); // segundo clique
    }

    [Fact]
    public async Task Desfazer_o_segundo_treinei_mantem_o_primeiro()
    {
        await Treinei(Agora.AddHours(-2), "Rosca Scott máquina 4x10 30kg", 0, "Rosca Scott máquina");
        await Treinei(Agora.AddHours(-1), "Rosca martelo 4x10 24kg, Tríceps barra polia 4x10 30kg, boxe 6 rounds", 6, "Rosca martelo", "Tríceps barra polia");

        var u = await Ultimo();
        Assert.Equal("treino", u!.Tipo);
        Assert.Equal("Último /treinei desfeito; o que foi registrado antes no dia continua.", await Desfazer.Aplicar(_db, u.Tipo, u.Chave, default));
        await _db.SaveChangesAsync();

        var sessao = await _db.SessoesTreino.Include(s => s.Series).SingleAsync();
        Assert.Equal("Rosca Scott máquina", Assert.Single(sessao.Series).Exercicio);
        Assert.Equal("Rosca Scott máquina 4x10 30kg", sessao.TextoOriginal);
        Assert.Null(sessao.BoxeRounds);
        Assert.Single(_db.RegistrosTreinei);

        // e dá para desfazer o anterior também
        var anterior = (await Ultimo())!;
        Assert.Equal("Treino desfeito.", await Desfazer.Aplicar(_db, anterior.Tipo, anterior.Chave, default));
        await _db.SaveChangesAsync();
        Assert.Empty(_db.SessoesTreino);
        Assert.Empty(_db.Series);
    }

    [Fact]
    public async Task Desfazer_o_unico_treinei_do_dia_remove_a_sessao()
    {
        await Treinei(Agora, "Rosca martelo 4x10 24kg", 0, "Rosca martelo");
        var u = await Ultimo();

        Assert.Equal("Treino desfeito.", await Desfazer.Aplicar(_db, u!.Tipo, u.Chave, default));
        await _db.SaveChangesAsync();

        Assert.Empty(_db.SessoesTreino);
        Assert.Empty(_db.Set<SerieTreino>());
    }

    [Fact]
    public async Task Botao_antigo_nao_desfaz_por_baixo_de_um_treinei_mais_novo()
    {
        await Treinei(Agora.AddHours(-1), "Rosca martelo 4x10 24kg", 0, "Rosca martelo");
        var botao = (await Ultimo())!;
        await Treinei(Agora, "Rosca Scott máquina 4x10 30kg", 0, "Rosca Scott máquina");

        Assert.Contains("desfaça aquele primeiro", await Desfazer.Aplicar(_db, botao.Tipo, botao.Chave, default));
        await _db.SaveChangesAsync();
        Assert.Equal(2, _db.Set<SerieTreino>().Count());
    }

    [Fact]
    public async Task Registro_com_mais_de_3_dias_nao_e_desfeito()
    {
        _db.Medidas.Add(new Medida { RegistradaEm = Agora.AddDays(-4), DiaLocal = Hoje.AddDays(-4), PesoKg = 95 });
        await _db.SaveChangesAsync();
        Assert.Null(await Ultimo());
    }

    [Fact]
    public async Task Foto_do_corpo_repetida_e_reconhecida_pelo_hash()
    {
        _db.FotosProgresso.Add(new FotoProgresso { RegistradaEm = Agora, DiaLocal = Hoje, Caminho = "a.jpg", Hash = "ABC" });
        await _db.SaveChangesAsync();

        Assert.NotNull(await CorpoService.FotoRepetida(_db, "ABC", default));
        Assert.Null(await CorpoService.FotoRepetida(_db, "XYZ", default));
        Assert.Null(await CorpoService.FotoRepetida(_db, null, default));
    }
}

public class ImportadorSqliteTests
{
    [Fact]
    public void Converte_os_tipos_gravados_pelo_sqlite()
    {
        var dt = (DateTime)ImportadorSqlite.Converter("2026-11-30 10:15:00.1234567", typeof(DateTime))!;
        Assert.Equal(new DateTime(2026, 11, 30, 10, 15, 0).AddTicks(1234567), dt);
        Assert.Equal(DateTimeKind.Utc, dt.Kind); // o MVP sempre gravou UTC

        Assert.Equal(new DateOnly(2026, 11, 29), ImportadorSqlite.Converter("2026-11-29", typeof(DateOnly)));
        Assert.Equal(true, ImportadorSqlite.Converter(1L, typeof(bool)));
        Assert.Equal(StatusRefeicao.Confirmada, ImportadorSqlite.Converter(1L, typeof(StatusRefeicao)));
        Assert.Equal(94.55, ImportadorSqlite.Converter(94.55, typeof(double?)));
        Assert.Equal(5, ImportadorSqlite.Converter(5L, typeof(int)));
    }
}

public sealed class ExerciciosIncluidosTests : IDisposable
{
    private readonly SqliteConnection _conexao = new("DataSource=:memory:");
    private readonly AppDbContext _db;

    public ExerciciosIncluidosTests()
    {
        _conexao.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conexao).Options);
        _db.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _db.Dispose();
        _conexao.Dispose();
    }

    [Fact]
    public async Task Incluido_fica_na_tabela_e_entra_no_catalogo()
    {
        PulsarHabits.Treino.ExerciciosIncluidos.Incluir(_db, new PulsarHabits.Treino.ExercicioPadrao("triceps_barra_invertida_polia", "Tríceps barra invertida polia", "triceps"));
        await _db.SaveChangesAsync();

        var catalogo = PulsarHabits.Treino.CatalogoExercicios.Com(await PulsarHabits.Treino.ExerciciosIncluidos.Carregar(_db, default));
        Assert.Equal("Tríceps barra invertida polia", catalogo.NomeExato("triceps barra invertida polia")?.Nome);
        Assert.Empty(_db.Configuracoes); // não usa mais a tabela de configuração
    }
}
