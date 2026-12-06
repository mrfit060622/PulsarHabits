using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PulsarHabits.Dados;
using PulsarHabits.Telegram;

namespace PulsarHabits.Alertas;

public sealed record PoliticaEnvio(int LimiteDiario = 4, int EsperaHoras = 48);

/// <summary>
/// Monta os dados, roda as regras e decide o que vira mensagem:
/// tempo de espera por regra, limite diário de proativas, domingo e pausa sem cobrança.
/// Alerta de segurança fura tudo. O que não couber no limite fica para o resumo das 21h.
/// </summary>
public sealed class MotorRegras(IEnumerable<IRegra> regras)
{
    public static readonly string[] OrigensProativas = ["alerta", "rotina"];

    public async Task<DadosAvaliacao> Montar(AppDbContext db, DateTime agoraLocal, CancellationToken ct)
    {
        var hoje = DateOnly.FromDateTime(agoraLocal);
        var perfil = await Perfis.Obter(db, ct);

        var treinou = await db.SessoesTreino.AnyAsync(s => s.DiaLocal == hoje, ct);
        var almoco = await db.Refeicoes.AnyAsync(r => r.DiaLocal == hoje && r.Tipo == "almoco" && r.Status != StatusRefeicao.Descartada, ct);

        var desde = hoje.AddDays(-4);
        var refeicoes = await db.Refeicoes.Include(r => r.Itens)
            .Where(r => r.DiaLocal >= desde && r.DiaLocal < hoje && r.Status == StatusRefeicao.Confirmada)
            .ToListAsync(ct);
        var proteina = refeicoes.GroupBy(r => r.DiaLocal)
            .Select(g => (g.Key, g.Sum(r => r.ProteinaG), g.Count()))
            .ToList();

        var pesos = await db.Medidas.Where(m => m.PesoKg != null && m.DiaLocal >= hoje.AddDays(-21))
            .OrderBy(m => m.RegistradaEm).Select(m => new { m.DiaLocal, m.PesoKg })
            .ToListAsync(ct);

        return new DadosAvaliacao(
            agoraLocal,
            await Treino.PlanoServico.DiasDeTreino(db, ct) ?? DiasDeTreino.Padrao(perfil.DiasTreinoSemana),
            treinou,
            almoco,
            perfil.MetaProteinaG,
            proteina,
            pesos.Select(p => (p.DiaLocal, p.PesoKg!.Value)).ToList());
    }

    /// <summary>Avalia todas as regras e grava os alertas; envia os que cabem. Retorna quantos foram enviados.</summary>
    public async Task<int> Executar(AppDbContext db, long chatId, DateTime agoraLocal, PoliticaEnvio politica, CancellationToken ct)
    {
        var dados = await Montar(db, agoraLocal, ct);
        var perfil = await Perfis.Obter(db, ct);
        var agoraUtc = DateTime.UtcNow;
        var inicioDia = Horario.InicioDoDiaUtc(dados.Hoje);
        var pausado = perfil.PausadoAte is { } ate && ate > agoraUtc
                      || await Silencio.Ativo(db, agoraUtc, ct);
        var domingo = agoraLocal.DayOfWeek == DayOfWeek.Sunday;

        var enviadasHoje = await db.Saidas.CountAsync(s => OrigensProativas.Contains(s.Origem) && s.CriadaEm >= inicioDia, ct);
        var enviados = 0;

        foreach (var evento in regras.Select(r => r.Avaliar(dados)).OfType<Evento>().OrderBy(e => e.Prioridade))
        {
            var corte = agoraUtc.AddHours(-politica.EsperaHoras);
            if (await db.Alertas.AnyAsync(a => a.Regra == evento.Regra && a.CriadoEm > corte, ct)) continue;
            if (!evento.Seguranca && (pausado || domingo)) continue;

            var cabe = evento.Seguranca || enviadasHoje < politica.LimiteDiario;
            db.Alertas.Add(new Alerta
            {
                Regra = evento.Regra,
                Prioridade = evento.Prioridade,
                Seguranca = evento.Seguranca,
                DadosJson = JsonSerializer.Serialize(evento.Dados),
                Texto = evento.Texto,
                CriadoEm = agoraUtc,
                DiaLocal = dados.Hoje,
                Enviado = cabe,
            });
            if (cabe)
            {
                Saida.Enfileirar(db, chatId, evento.Texto, origem: "alerta");
                enviadasHoje++;
                enviados++;
            }
        }
        await db.SaveChangesAsync(ct);
        return enviados;
    }

    public static async Task<bool> CabeProativa(AppDbContext db, DateOnly hoje, PoliticaEnvio politica, CancellationToken ct)
    {
        var inicioDia = Horario.InicioDoDiaUtc(hoje);
        var n = await db.Saidas.CountAsync(s => OrigensProativas.Contains(s.Origem) && s.CriadaEm >= inicioDia, ct);
        return n < politica.LimiteDiario;
    }
}
