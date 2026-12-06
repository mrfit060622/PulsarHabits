using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PulsarHabits.Alertas;
using PulsarHabits.Configuracao;
using PulsarHabits.Corpo;
using PulsarHabits.Dados;
using PulsarHabits.Nutricao;
using PulsarHabits.Telegram;
using PulsarHabits.Treino;

namespace PulsarHabits.Rotinas;

public sealed class RotinaExecucao
{
    public long Id { get; set; }
    public string Nome { get; set; } = "";
    public DateOnly DiaLocal { get; set; }
    public DateTime ExecutadaEm { get; set; }
    public string Modo { get; set; } = "normal"; // normal | atrasada | retomada | pulada
}

/// <summary>Rotina do dia: horário, dias da semana e até quando ainda faz sentido enviar.</summary>
public sealed record DefinicaoRotina(string Nome, TimeOnly Horario, TimeOnly LimiteNormal, TimeOnly? LimiteAtrasada, bool Domingo = false);

public static class PoliticaRotinas
{
    public static readonly IReadOnlyList<DefinicaoRotina> Padrao =
    [
        new("lembrete_treino", new(5, 40), new(7, 0), new(12, 0)),     // depois das 7h vira "treinou hoje?"; depois do meio-dia, pula
        new("foto_almoco", new(12, 0), new(14, 0), null),                // depois das 14h a regra de refeição cobre
        new("resumo_noite", new(21, 0), new(23, 59), new(23, 59), Domingo: true),
        new("backup", new(2, 30), new(23, 59), null, Domingo: true),     // PC desligado de madrugada: roda quando ligar
    ];

    /// <summary>Lembrete de inglês no horário do perfil (padrão 20h), todos os dias; atrasado até 23h (ADR 0002).</summary>
    public static DefinicaoRotina Ingles(TimeOnly? horario)
    {
        var h = horario ?? PulsarHabits.Ingles.InglesService.HorarioPadrao;
        var limite = h.AddHours(1) < h ? new TimeOnly(23, 59) : h.AddHours(1); // perto da meia-noite não "dá a volta"
        var atrasada = new TimeOnly(23, 0) > limite ? new TimeOnly(23, 0) : limite;
        return new DefinicaoRotina("ingles", h, limite, atrasada, Domingo: true);
    }

    public enum Decisao { Esperar, Executar, Atrasada, Pular }

    /// <summary>Pausa (/pausa) deixa só o resumo das 21h; silêncio (/silencio) corta todas. O backup não passa por aqui.</summary>
    public static bool Envia(string rotina, bool pausado, bool silencio) =>
        !silencio && (!pausado || rotina == "resumo_noite");

    /// <summary>Puro: o que fazer com a rotina agora, dado se já rodou hoje.</summary>
    public static Decisao Decidir(DefinicaoRotina r, DateTime agoraLocal, bool jaExecutadaHoje)
    {
        if (jaExecutadaHoje) return Decisao.Esperar;
        if (agoraLocal.DayOfWeek == DayOfWeek.Sunday && !r.Domingo) return Decisao.Esperar;
        var hora = TimeOnly.FromDateTime(agoraLocal);
        if (hora < r.Horario) return Decisao.Esperar;
        if (hora <= r.LimiteNormal) return Decisao.Executar;
        if (r.LimiteAtrasada is { } la && hora <= la) return Decisao.Atrasada;
        return Decisao.Pular;
    }
}

/// <summary>
/// Acorda a cada minuto e executa as rotinas vencidas de core.rotina (C1.10). Cada rotina roda no máximo uma vez
/// por dia (rotina_execucao). Recuperação: no dia, <see cref="PoliticaRotinas.Decidir"/> (no horário, atrasada ou pula);
/// dias inteiros fora, uma mensagem de <see cref="Retomada"/> ao iniciar. Motor de regras a cada 15 minutos.
/// </summary>
public sealed class Agendador(
    IServiceScopeFactory scopes,
    IOptions<Opcoes> opcoes,
    ILogger<Agendador> log) : BackgroundService
{
    private static readonly PoliticaEnvio Politica = new();
    private DateTime _ultimaAvaliacaoRegras = DateTime.MinValue;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await AvisarInicio(ct);
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await Ciclo(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
            catch (Exception ex)
            {
                log.LogError(ex, "Erro no agendador");
            }
            await Task.Delay(TimeSpan.FromMinutes(1), ct);
        }
    }

    /// <summary>
    /// Ao iniciar: se ficou fora por dias inteiros, uma mensagem de retomada com o que foi perdido (C1.10);
    /// senão, o "Voltei" de sempre.
    /// </summary>
    private async Task AvisarInicio(CancellationToken ct)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            // "Fora desde" = último sinal de vida; sem ele (primeira vez), a última mensagem enviada.
            var foraDesde = await AvisoInicio.UltimoSinal(db, ct) ?? await db.Saidas.MaxAsync(s => (DateTime?)s.CriadaEm, ct);
            var foraDesdeLocal = foraDesde is { } u ? Horario.ParaLocal(u) : (DateTime?)null;
            var rotinas = await CarregarRotinas(db, await Perfis.Obter(db, ct), ct);
            var retomada = await Retomada.Avaliar(db, rotinas, Horario.HojeLocal, foraDesdeLocal, ct);
            var pendentes = await db.Entradas.CountAsync(e => e.Status == StatusEntrada.Pendente, ct);
            var texto = AvisoInicio.Texto(foraDesdeLocal, Horario.AgoraLocal, pendentes, retomada);
            if (texto is not null) Saida.Enfileirar(db, opcoes.Value.ChatId, texto, origem: "sistema");
            else log.LogInformation("Reinício curto (fora desde {Desde:HH:mm}); sem aviso", foraDesdeLocal);
            await AvisoInicio.MarcarSinal(db, DateTime.UtcNow, ct);
            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            log.LogError(ex, "Não consegui avisar o início");
        }
    }

    /// <summary>
    /// Rotinas ativas de core.rotina, relidas a cada ciclo (mudar no banco vale no minuto seguinte).
    /// O horário do inglês vem do perfil (/ingles horario) quando definido. Tabela vazia: usa o padrão do código.
    /// </summary>
    internal static async Task<List<DefinicaoRotina>> CarregarRotinas(AppDbContext db, Perfil perfil, CancellationToken ct)
    {
        var linhas = await db.Rotinas.Where(r => r.Ativa).ToListAsync(ct);
        var defs = linhas.Count > 0
            ? linhas.Select(r => r.Definicao()).ToList()
            : [.. PoliticaRotinas.Padrao, PoliticaRotinas.Ingles(null)];
        if (perfil.InglesHorario is { } h)
            defs = defs.Select(d => d.Nome == "ingles" ? PoliticaRotinas.Ingles(h) : d).ToList();
        return defs;
    }

    private async Task Ciclo(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var motor = scope.ServiceProvider.GetRequiredService<MotorRegras>();
        var agora = Horario.AgoraLocal;
        var hoje = DateOnly.FromDateTime(agora);
        var chatId = opcoes.Value.ChatId;
        var perfil = await Perfis.Obter(db, ct);
        var pausado = perfil.PausadoAte is { } ate && ate > DateTime.UtcNow;
        var silencio = await Silencio.Ativo(db, DateTime.UtcNow, ct);

        await AvisoInicio.MarcarSinal(db, DateTime.UtcNow, ct);
        await db.SaveChangesAsync(ct);

        var feitasHoje = await db.Set<RotinaExecucao>().Where(r => r.DiaLocal == hoje).Select(r => r.Nome).ToListAsync(ct);

        foreach (var rotina in await CarregarRotinas(db, perfil, ct))
        {
            var decisao = PoliticaRotinas.Decidir(rotina, agora, feitasHoje.Contains(rotina.Nome));
            if (decisao == PoliticaRotinas.Decisao.Esperar) continue;

            var modo = decisao switch
            {
                PoliticaRotinas.Decisao.Executar => "normal",
                PoliticaRotinas.Decisao.Atrasada => "atrasada",
                _ => "pulada",
            };
            if (rotina.Nome == "backup")
                await ExecutarBackup(db, ct);
            else if (decisao != PoliticaRotinas.Decisao.Pular && PoliticaRotinas.Envia(rotina.Nome, pausado, silencio))
                await Executar(db, motor, rotina.Nome, modo, chatId, hoje, ct);

            db.Set<RotinaExecucao>().Add(new RotinaExecucao { Nome = rotina.Nome, DiaLocal = hoje, ExecutadaEm = DateTime.UtcNow, Modo = modo });
            await db.SaveChangesAsync(ct);
            log.LogInformation("Rotina {Nome}: {Modo}", rotina.Nome, modo);
        }

        if (DateTime.UtcNow - _ultimaAvaliacaoRegras >= TimeSpan.FromMinutes(15))
        {
            _ultimaAvaliacaoRegras = DateTime.UtcNow;
            var n = await motor.Executar(db, chatId, agora, Politica, ct);
            if (n > 0) log.LogInformation("Motor de regras enviou {N} alerta(s)", n);
        }
    }

    private async Task ExecutarBackup(AppDbContext db, CancellationToken ct)
    {
        try
        {
            var r = await Backup.Executar(db, opcoes.Value, log, ct);
            if (r.Avisar) Saida.Enfileirar(db, opcoes.Value.ChatId, r.Texto, origem: "sistema");
            if (r.ArquivoBanco is { } arquivo && TesteRestauracao.Vencido(await TesteRestauracao.Ultimo(db, ct), DateTime.UtcNow))
                await TestarRestauracao(db, arquivo, ct);
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Backup falhou");
            Saida.Enfileirar(db, opcoes.Value.ChatId, "O backup da noite falhou: " + ex.Message, origem: "sistema");
        }
    }

    /// <summary>Uma vez por mês (C1.12). Falhou: avisa e tenta de novo na noite seguinte.</summary>
    private async Task TestarRestauracao(AppDbContext db, string arquivo, CancellationToken ct)
    {
        try
        {
            var (ok, texto) = await TesteRestauracao.Executar(opcoes.Value, arquivo, ct);
            if (ok) await TesteRestauracao.Marcar(db, DateTime.UtcNow, ct);
            log.LogInformation("Teste de restauração: {Ok} {Texto}", ok, texto);
            Saida.Enfileirar(db, opcoes.Value.ChatId, ok
                ? $"Teste mensal de restauração do backup: ok. {Path.GetFileName(arquivo)} restaurado num banco temporário: {texto}."
                : $"Teste mensal de restauração do backup FALHOU: {texto}. Tento de novo amanhã; veja docs/restauracao.md.", origem: "sistema");
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Teste de restauração falhou");
            Saida.Enfileirar(db, opcoes.Value.ChatId,
                $"Teste mensal de restauração do backup FALHOU: {ex.Message}. Tento de novo amanhã; veja docs/restauracao.md.", origem: "sistema");
        }
    }

    private static async Task Executar(AppDbContext db, MotorRegras motor, string nome, string modo, long chatId, DateOnly hoje, CancellationToken ct)
    {
        switch (nome)
        {
            case "lembrete_treino":
                // bom-dia: treino (se for dia) + peso em um toque (se ainda não pesou)
                var dados = await motor.Montar(db, Horario.AgoraLocal, ct);
                var pesou = await db.Medidas.AnyAsync(m => m.PesoKg != null && m.DiaLocal == hoje, ct);
                var ultimaSessao = await db.SessoesTreino.Include(s => s.Series)
                    .Where(s => s.DiaLocal < hoje).OrderByDescending(s => s.DiaLocal).FirstOrDefaultAsync(ct);
                var plano = await PlanoServico.Ativo(db, ct);
                var doPlano = plano is { } p
                    ? TreinoDoDia.Curto(TreinoDoDia.Do(p.Plano, dados.AgoraLocal.DayOfWeek),
                        CatalogoExercicios.Com(await ExerciciosIncluidos.Carregar(db, ct)))
                    : null;
                var texto = BomDia.Texto(dados.AgoraLocal.DayOfWeek, modo == "normal",
                    dados.DiasDeTreino.Contains(dados.AgoraLocal.DayOfWeek), dados.TreinouHoje, pesou,
                    ultimaSessao is null ? null : BomDia.DescreverTreino(ResumoTreino.Resumir(ultimaSessao.DiaLocal, [ultimaSessao])),
                    doPlano);
                if (texto is null || !await MotorRegras.CabeProativa(db, hoje, Politica, ct)) return;
                var ultimo = pesou ? null : await BotoesPeso.UltimoPeso(db, ct);
                Saida.Enfileirar(db, chatId, texto, ultimo is { } u ? BotoesPeso.Botoes(u) : null, origem: "rotina");
                break;

            case "foto_almoco":
                if (!await MotorRegras.CabeProativa(db, hoje, Politica, ct)) return;
                Saida.Enfileirar(db, chatId, "Hora do almoço: mande a foto do prato antes de comer (prato inteiro no quadro, talher como referência).", origem: "rotina");
                break;

            case "ingles":
                // só se a lição do dia ainda não foi feita; conta no limite de proativas
                if (await db.LicoesIngles.AnyAsync(l => l.DiaLocal == hoje && l.ConcluidaEm != null, ct)) return;
                if (!await MotorRegras.CabeProativa(db, hoje, Politica, ct)) return;
                Saida.Enfileirar(db, chatId, modo == "normal"
                        ? "Hora do inglês: 30 min (vocabulário, leitura, escrita e revisão)."
                        : "A lição de inglês de hoje ainda está pendente. Ainda dá tempo: 30 min.",
                    Saida.Linha(new Botao("Começar a lição", "ing:licao")), origem: "rotina");
                break;

            case "resumo_noite":
                Saida.Enfileirar(db, chatId, await ResumoDoDia(db, hoje, ct), origem: "rotina");
                break;
        }
    }

    private static async Task<string> ResumoIngles(AppDbContext db, DateOnly hoje, CancellationToken ct)
    {
        var dias = await db.LicoesIngles.Where(l => l.ConcluidaEm != null && l.DiaLocal > hoje.AddDays(-60))
            .Select(l => l.DiaLocal).ToListAsync(ct);
        var minutos = await db.LicoesIngles.Where(l => l.DiaLocal == hoje).Select(l => l.Minutos).FirstOrDefaultAsync(ct);
        return Ingles.ProgressoIngles.LinhaResumo(dias.Contains(hoje), minutos,
            Ingles.ProgressoIngles.Sequencia(dias, hoje), Ingles.ProgressoIngles.NaSemana(dias, hoje));
    }

    private static async Task<string> ResumoDoDia(AppDbContext db, DateOnly hoje, CancellationToken ct)
    {
        var perfil = await Perfis.Obter(db, ct);
        var (kcal, prot, n) = await NutricaoService.TotaisDoDia(db, hoje, ct);
        var sessoesHoje = await db.SessoesTreino.Include(s => s.Series).Where(s => s.DiaLocal == hoje).ToListAsync(ct);
        var pendentes = await db.Alertas.Where(a => a.DiaLocal == hoje && !a.Enviado).OrderBy(a => a.Prioridade).ToListAsync(ct);
        foreach (var a in pendentes) a.Enviado = true;

        var desde = hoje.AddDays(-60);
        var pesos = (await db.Medidas.Where(m => m.PesoKg != null && m.DiaLocal >= hoje.AddDays(-14))
                .OrderBy(m => m.RegistradaEm).Select(m => new { m.DiaLocal, m.PesoKg }).ToListAsync(ct))
            .Select(m => (m.DiaLocal, m.PesoKg!.Value)).ToList();
        var diasComRegistro = (await db.Refeicoes.Where(r => r.Status == StatusRefeicao.Confirmada && r.DiaLocal >= desde).Select(r => r.DiaLocal).ToListAsync(ct))
            .Concat(await db.Medidas.Where(m => m.DiaLocal >= desde).Select(m => m.DiaLocal).ToListAsync(ct))
            .Concat(await db.SessoesTreino.Where(s => s.DiaLocal >= desde).Select(s => s.DiaLocal).ToListAsync(ct));

        return ResumoNoite.Texto(new DadosResumoNoite(
            hoje, kcal, prot, n, perfil.MetaKcal, perfil.MetaProteinaG,
            sessoesHoje.Count == 0 ? null : ResumoTreino.Resumir(hoje, sessoesHoje),
            (await PlanoServico.DiasDeTreino(db, ct) ?? DiasDeTreino.Padrao(perfil.DiasTreinoSemana)).Contains(hoje.DayOfWeek),
            Peso.Media7Dias(pesos, hoje),
            Peso.Media7Dias(pesos, hoje.AddDays(-7)),
            ResumoNoite.Sequencia(diasComRegistro, hoje),
            pendentes.Select(a => a.Texto).ToList(),
            await ResumoIngles(db, hoje, ct)));
    }
}

/// <summary>Textos do bom-dia (5h40, ou atrasado até 12h) e do fechamento do resumo da noite.</summary>
public static class BomDia
{
    /// <summary>Null quando não há nada a dizer (já treinou ou não é dia de treino, e já pesou).</summary>
    /// <param name="treinoDoPlano">C2.10: "Superior A (Supino reto barra, ...)" quando há plano; troca a linha genérica.</param>
    public static string? Texto(DayOfWeek dia, bool horarioNormal, bool diaDeTreino, bool treinou, bool pesou, string? ultimoTreino = null,
        string? treinoDoPlano = null)
    {
        var linhas = new List<string>();
        if (diaDeTreino && !treinou && treinoDoPlano is not null)
        {
            linhas.Add((horarioNormal ? "Treino às 6h: " : "Treino de hoje, ainda sem registro: ") + treinoDoPlano + ".");
            linhas.Add("Cargas de hoje em /treino (ou 🏋️ Treino); depois registre com /treinei.");
        }
        else if (diaDeTreino && !treinou)
        {
            linhas.Add(horarioNormal
                ? "Treino às 6h. Depois envie: treinei Supino reto barra 3x8 60kg (ou toque em 🏋️ Treino para ver o último)."
                : "Treinou hoje? Envie: treinei Supino reto barra 3x8 60kg. Se não treinou, ainda dá para encaixar 30 min.");
            if (ultimoTreino is not null) linhas.Add("Último treino: " + ultimoTreino + ". Meta: bater a carga ou as repetições da última vez.");
        }
        if (!pesou)
            linhas.Add(dia == DayOfWeek.Saturday
                ? "Sábado é o dia de pesagem que conta para a média: em jejum, depois do banheiro, toque no valor."
                : "Peso em jejum: toque no valor (ou /peso 94,3).");
        if (linhas.Count == 0) return null;
        return (horarioNormal ? "Bom dia.\n" : "") + string.Join("\n", linhas);
    }

    /// <summary>"30/11 (biceps, triceps)" ou "30/11 (boxe)".</summary>
    public static string DescreverTreino(ResumoDia d)
    {
        var partes = d.Grupos.Select(g => g.Grupo).ToList();
        if (d.BoxeRounds > 0) partes.Add("boxe");
        return partes.Count == 0 ? $"{d.Dia:dd/MM}" : $"{d.Dia:dd/MM} ({string.Join(", ", partes)})";
    }

    /// <summary>Última linha do resumo das 21h: só lembra a pesagem de sábado na sexta.</summary>
    public static string? LinhaAmanha(DayOfWeek hoje) =>
        hoje == DayOfWeek.Friday ? "Amanhã é sábado: pesagem em jejum ao acordar (o botão vem no bom-dia)." : null;
}
