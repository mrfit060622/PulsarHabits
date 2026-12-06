using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PulsarHabits.Alertas;
using PulsarHabits.Dados;
using PulsarHabits.Telegram;
using Xunit;

namespace PulsarHabits.Tests;

/// <summary>
/// Motor de regras contra um SQLite em memória com dados de teste em que as 4 regras disparam juntas.
/// Segunda-feira 07/12/2026, 15h: dia de treino sem registro, sem almoço, proteína baixa há 3 dias
/// e perda de ~1,5%/semana há 2 semanas.
/// </summary>
public sealed class MotorRegrasIntegracaoTests : IDisposable
{
    private const long Chat = 1;
    private static readonly DateTime Agora = new(2026, 12, 7, 15, 0, 0); // segunda, horário local
    private static readonly DateOnly Hoje = DateOnly.FromDateTime(Agora);

    private readonly SqliteConnection _conexao = new("DataSource=:memory:");
    private readonly AppDbContext _db;
    private readonly MotorRegras _motor = new(
        [new RegraTreinoPerdido(), new RegraRefeicaoSemRegistro(), new RegraProteinaBaixa(), new RegraPerdaRapida()]);

    public MotorRegrasIntegracaoTests()
    {
        _conexao.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conexao).Options);
        _db.Database.EnsureCreated();
        Semear();
    }

    public void Dispose()
    {
        _db.Dispose();
        _conexao.Dispose();
    }

    private void Semear()
    {
        _db.Perfis.Add(new Perfil { Id = 1, DiasTreinoSemana = 4, MetaProteinaG = 171, AtualizadoEm = DateTime.UtcNow });

        // Proteína: 100 g/dia (< 80% de 171 = 136,8 g) nos 3 dias anteriores.
        for (var i = 1; i <= 3; i++)
        {
            var dia = Hoje.AddDays(-i);
            _db.Refeicoes.Add(new Refeicao
            {
                DiaLocal = dia, RegistradaEm = DateTime.UtcNow, Tipo = "almoco", Status = StatusRefeicao.Confirmada,
                Itens = [new ItemRefeicao { Alimento = "teste", KcalMin = 600, KcalMax = 700, ProteinaG = 100 }],
            });
        }

        // Peso: 100 kg (3 semanas atrás) → 98,5 → 97: cerca de -1,5% por semana, duas semanas seguidas.
        for (var i = 0; i < 21; i++)
        {
            var dia = Hoje.AddDays(-i);
            var peso = i < 7 ? 97.0 : i < 14 ? 98.5 : 100.0;
            _db.Medidas.Add(new Medida { DiaLocal = dia, RegistradaEm = DateTime.UtcNow, PesoKg = peso });
        }
        _db.SaveChanges();
    }

    private void ProativasJaEnviadasHoje(int n)
    {
        for (var i = 0; i < n; i++)
            _db.Saidas.Add(new MensagemSaida
            {
                ChatId = Chat, Texto = "rotina de teste", Origem = "rotina",
                CriadaEm = Horario.InicioDoDiaUtc(Hoje).AddHours(6 + i),
            });
        _db.SaveChanges();
    }

    private Task<int> Executar() => _motor.Executar(_db, Chat, Agora, new PoliticaEnvio(), CancellationToken.None);

    [Fact]
    public async Task As_4_regras_disparam_com_os_dados_de_teste()
    {
        var enviados = await Executar();

        Assert.Equal(4, enviados);
        var regras = await _db.Alertas.Select(a => a.Regra).OrderBy(r => r).ToListAsync();
        Assert.Equal(["perda_rapida", "proteina_baixa", "refeicao_sem_registro", "treino_perdido"], regras);
        Assert.Equal(4, await _db.Saidas.CountAsync(s => s.Origem == "alerta"));
    }

    [Fact]
    public async Task Limite_de_4_proativas_por_dia_e_excedente_vai_para_o_resumo()
    {
        ProativasJaEnviadasHoje(3); // ex.: 5h40, 12h e mais uma

        var enviados = await Executar();

        // Segurança sempre sai (prioridade 1) e ocupa a 4ª vaga; as outras 3 ficam pendentes para o resumo.
        Assert.Equal(1, enviados);
        var enviado = await _db.Alertas.SingleAsync(a => a.Enviado);
        Assert.Equal("perda_rapida", enviado.Regra);
        Assert.Equal(3, await _db.Alertas.CountAsync(a => !a.Enviado && a.DiaLocal == Hoje));
    }

    [Fact]
    public async Task Seguranca_fura_o_limite_diario()
    {
        ProativasJaEnviadasHoje(4);

        var enviados = await Executar();

        Assert.Equal(1, enviados);
        Assert.Equal("perda_rapida", (await _db.Alertas.SingleAsync(a => a.Enviado)).Regra);
    }

    [Fact]
    public async Task Mesma_regra_espera_48_horas()
    {
        await Executar();
        var segunda = await Executar();

        Assert.Equal(0, segunda);
        Assert.Equal(4, await _db.Alertas.CountAsync());
    }

    [Fact]
    public async Task Pausa_silencia_cobrancas_mas_nao_a_seguranca()
    {
        var perfil = await _db.Perfis.SingleAsync();
        perfil.PausadoAte = DateTime.UtcNow.AddDays(1);
        await _db.SaveChangesAsync();

        var enviados = await Executar();

        Assert.Equal(1, enviados);
        Assert.Equal("perda_rapida", (await _db.Alertas.SingleAsync()).Regra);
    }

    [Fact]
    public async Task Silencio_corta_cobrancas_mas_nao_a_seguranca()
    {
        await ConfigDb.Gravar(_db, Silencio.Chave, DateTime.UtcNow.AddHours(3).ToString("O"), "teste", CancellationToken.None);
        await _db.SaveChangesAsync();

        var enviados = await Executar();

        Assert.Equal(1, enviados);
        Assert.Equal("perda_rapida", (await _db.Alertas.SingleAsync()).Regra);
    }

    [Fact]
    public async Task Silencio_vencido_nao_conta()
    {
        await ConfigDb.Gravar(_db, Silencio.Chave, DateTime.UtcNow.AddHours(-1).ToString("O"), "teste", CancellationToken.None);
        await _db.SaveChangesAsync();

        Assert.True(await Executar() > 1);
    }

    [Fact]
    public async Task Domingo_sem_cobranca()
    {
        var domingo = Agora.AddDays(-1);
        var enviados = await _motor.Executar(_db, Chat, domingo, new PoliticaEnvio(), CancellationToken.None);

        // No domingo só a segurança poderia sair; com os dados semeados (até segunda) ela não dispara.
        Assert.Equal(0, await _db.Alertas.CountAsync(a => a.Regra != "perda_rapida"));
        Assert.Equal(await _db.Alertas.CountAsync(a => a.Enviado), enviados);
    }
}
