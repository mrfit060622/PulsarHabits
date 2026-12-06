using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PulsarHabits.Corpo;
using PulsarHabits.Dados;
using PulsarHabits.Ingles;
using PulsarHabits.Telegram;
using Xunit;

namespace PulsarHabits.Tests;

public class FotosCorpoTests
{
    private static readonly DateOnly Hoje = new(2026, 12, 19);

    private static FotoProgresso F(int id, DateOnly dia, int hora, string? pose) => new()
    {
        Id = id, DiaLocal = dia, Pose = pose,
        RegistradaEm = dia.ToDateTime(new TimeOnly(hora, 0), DateTimeKind.Utc),
    };

    [Theory]
    [InlineData("Frente", "frente")]
    [InlineData("front", "frente")]
    [InlineData("lateral", "lado")]
    [InlineData("perfil direito", "lado")]
    [InlineData("Costas", "costas")]
    [InlineData("back", "costas")]
    [InlineData("rosto", "outra")]
    [InlineData(null, "outra")]
    public void Pose_normalizada(string? pose, string esperado) => Assert.Equal(esperado, FotosCorpo.NormalizarPose(pose));

    [Fact]
    public void Antes_e_o_conjunto_do_ultimo_dia_anterior_uma_por_pose()
    {
        var sabadoPassado = Hoje.AddDays(-14);
        var fotos = new[]
        {
            F(1, Hoje.AddDays(-28), 8, "frente"),
            F(2, sabadoPassado, 8, "frente"),
            F(3, sabadoPassado, 9, "frente"),  // refez a frente: vale a mais recente
            F(4, sabadoPassado, 10, "lado"),
            F(5, sabadoPassado, 11, "costas"),
            F(6, Hoje, 8, "frente"),            // de hoje: não é "antes"
        };
        Assert.Equal([3, 4, 5], FotosCorpo.Anteriores(fotos, Hoje).Select(f => f.Id));
    }

    [Fact]
    public void Fotos_antigas_sem_pose_entram_ate_tres()
    {
        var dia = Hoje.AddDays(-20);
        var fotos = Enumerable.Range(1, 4).Select(i => F(i, dia, 8 + i, null));
        Assert.Equal([2, 3, 4], FotosCorpo.Anteriores(fotos, Hoje).Select(f => f.Id));
    }

    [Fact]
    public void Lado_de_hoje_nao_e_comparado_com_a_frente_de_hoje()
    {
        Assert.Empty(FotosCorpo.Anteriores([F(1, Hoje, 8, "frente")], Hoje));
    }

    [Fact]
    public void Linha_do_conjunto()
    {
        Assert.Equal("Foto 1 de 3 de hoje. Falta: lado, costas.", FotosCorpo.LinhaConjunto(["frente"]));
        Assert.Equal("Foto 2 de 3 de hoje. Falta: costas.", FotosCorpo.LinhaConjunto(["lado", "frente", "frente"]));
        Assert.StartsWith("Conjunto de hoje completo", FotosCorpo.LinhaConjunto(["costas", "frente", "lado"]));
    }
}

public class RespostaInglesTests
{
    [Theory]
    [InlineData("Ok", false)]
    [InlineData("Valeu, depois eu faço", false)]
    [InlineData("1. Because the test missed an edge case. 2. The reviewer. 3. Add a regression test. Last month I pointed out a bug in a pull request.", true)]
    public void Mensagem_curta_nao_e_resposta_da_licao(string texto, bool esperado) =>
        Assert.Equal(esperado, InglesService.PareceResposta(texto));
}

public sealed class AlbumTests : IDisposable
{
    private readonly SqliteConnection _conexao = new("DataSource=:memory:");
    private readonly AppDbContext _db;

    public AlbumTests()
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

    private MensagemEntrada Foto(long update, string? grupo) =>
        new() { UpdateId = update, Tipo = "foto", MidiaGrupo = grupo, RecebidaEm = DateTime.UtcNow, ProximaTentativaEm = DateTime.UtcNow };

    [Fact]
    public async Task Irmas_e_anteriores_do_mesmo_album()
    {
        var a = Foto(1, "g1"); var b = Foto(2, "g1"); var c = Foto(3, "g1"); var outra = Foto(4, "g2"); var solta = Foto(5, null);
        _db.Entradas.AddRange(a, b, c, outra, solta);
        await _db.SaveChangesAsync();

        Assert.Equal([a.Id, b.Id], (await Album.Anteriores(_db, c, default)).Select(e => e.Id));
        Assert.Equal([a.Id, c.Id], (await Album.Irmas(_db, b, default)).Select(e => e.Id));
        Assert.Empty(await Album.Irmas(_db, solta, default));
        Assert.Empty(await Album.Anteriores(_db, a, default));
    }
}

public class BridgeErrosTests
{
    [Theory]
    [InlineData("limite", true)]
    [InlineData("login", true)]
    [InlineData("timeout", true)]
    [InlineData("rede", true)]
    [InlineData("auth", true)]
    [InlineData("esquema_invalido", false)]
    [InlineData("invalido", false)]
    [InlineData("interno", false)]
    public void Erros_passageiros_deixam_a_mensagem_pendente(string tipo, bool passageiro) =>
        Assert.Equal(passageiro, PulsarHabits.IA.ClaudeBridgeEngine.EhPassageiro(tipo));
}
