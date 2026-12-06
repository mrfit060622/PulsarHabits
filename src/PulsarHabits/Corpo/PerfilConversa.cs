using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PulsarHabits.Dados;
using PulsarHabits.Telegram;

namespace PulsarHabits.Corpo;

/// <summary>Respostas do /perfil conversacional até agora. Guardado em Perfil.EstadoConversa como "perfil:{json}".</summary>
public sealed record RascunhoPerfil(
    string Passo,
    double? AlturaCm = null,
    double? PesoKg = null,
    double? CinturaCm = null,
    int? Idade = null,
    int? Dias = null);

/// <summary>Próximo estado da conversa: rascunho a guardar (nulo = acabou ou cancelou), texto e se pergunta o local (botões).</summary>
public sealed record PassoPerfil(RascunhoPerfil? Rascunho, string Texto, bool PerguntarLocal = false, bool Cancelado = false);

/// <summary>
/// /perfil conversacional (C2.02): altura → peso → cintura (pode pular) → idade → dias de musculação → onde treina.
/// Regra pura: recebe o rascunho e a resposta, devolve o próximo passo. Quem grava é o <see cref="PerfilServico"/>.
/// </summary>
public static class PerfilConversa
{
    public const string Prefixo = "perfil:";
    public static readonly string[] Locais = ["academia", "casa", "ambos"];

    public static string Estado(RascunhoPerfil r) => Prefixo + JsonSerializer.Serialize(r);

    public static RascunhoPerfil? Ler(string? estado)
    {
        if (estado?.StartsWith(Prefixo) != true) return null;
        try { return JsonSerializer.Deserialize<RascunhoPerfil>(estado[Prefixo.Length..]); }
        catch (JsonException) { return null; }
    }

    public static PassoPerfil Iniciar() => new(new RascunhoPerfil("altura"),
        "Vamos montar seu perfil (6 perguntas; \"cancelar\" para parar).\n1/6 Sua altura em cm? Ex.: 178");

    public static PassoPerfil Responder(RascunhoPerfil r, string texto)
    {
        var t = texto.Trim().ToLowerInvariant();
        if (t is "cancelar" or "parar" or "sair")
            return new PassoPerfil(null, "Perfil cancelado; nada mudou.", Cancelado: true);

        switch (r.Passo)
        {
            case "altura":
                if (!Numero.Ler(t, out var altura) || altura is < 120 or > 230)
                    return new(r, "Não entendi. Altura em cm, entre 120 e 230. Ex.: 178");
                return new(r with { Passo = "peso", AlturaCm = altura }, "2/6 Peso de hoje em kg? Ex.: 94,5");
            case "peso":
                if (!Numero.Ler(t, out var peso) || peso is < 30 or > 300)
                    return new(r, "Não entendi. Peso em kg, entre 30 e 300. Ex.: 94,5");
                return new(r with { Passo = "cintura", PesoKg = peso },
                    "3/6 Cintura em cm, na altura do umbigo? Ex.: 101 (ou \"pular\")");
            case "cintura":
                double? cintura = null;
                if (t != "pular")
                {
                    if (!Numero.Ler(t, out var c) || c is < 50 or > 200)
                        return new(r, "Não entendi. Cintura em cm, entre 50 e 200, ou \"pular\".");
                    cintura = c;
                }
                return new(r with { Passo = "idade", CinturaCm = cintura }, "4/6 Idade?");
            case "idade":
                if (!int.TryParse(t.Replace("anos", "").Trim(), out var idade) || idade is < 14 or > 100)
                    return new(r, "Não entendi. Idade em anos, entre 14 e 100.");
                return new(r with { Passo = "dias", Idade = idade }, "5/6 Quantos dias por semana você tem livres para musculação (0 a 7)?");
            case "dias":
                if (!int.TryParse(t.Replace("dias", "").Trim(), out var dias) || dias is < 0 or > 7)
                    return new(r, "Não entendi. Um número de 0 a 7.");
                return new(r with { Passo = "local", Dias = dias }, "6/6 Onde você treina?", PerguntarLocal: true);
            case "local":
                return new(r, "Toque em uma das opções: academia, casa ou ambos.", PerguntarLocal: true);
            default:
                return new PassoPerfil(null, "Perfil cancelado; nada mudou.", Cancelado: true);
        }
    }

    /// <summary>O rascunho está pronto para virar perfil (todas as respostas obrigatórias dadas).</summary>
    public static bool Completo(RascunhoPerfil r) =>
        r is { AlturaCm: not null, PesoKg: not null, Idade: not null, Dias: not null };

    public static IReadOnlyList<IReadOnlyList<Botao>> BotoesLocal() =>
        Saida.Linha(new Botao("Academia", "perfil:local:academia"), new Botao("Casa", "perfil:local:casa"),
            new Botao("Ambos", "perfil:local:ambos"));
}

/// <summary>Grava o perfil, a medida do dia e a nova meta (nutricao.meta_diaria).</summary>
public static class PerfilServico
{
    public const string ChavePiso = "piso_kcal";

    public static async Task<int?> Piso(AppDbContext db, CancellationToken ct) =>
        int.TryParse(await ConfigDb.Ler(db, ChavePiso, ct), out var p) ? p : null;

    /// <summary>Recalcula e grava. Devolve o texto para o usuário.</summary>
    public static async Task<string> Aplicar(AppDbContext db, double altura, double peso, double? cintura, int idade, int dias,
        string? local, CancellationToken ct)
    {
        var p = await Perfis.Obter(db, ct);
        var piso = await Piso(db, ct);
        var m = CalculadoraMetas.Calcular(peso, altura, idade, dias, p.Fase, piso);

        p.AlturaCm = altura; p.PesoKg = peso; p.Idade = idade; p.DiasTreinoSemana = dias;
        if (local is not null) p.LocalTreino = local;
        p.MetaKcal = m.MetaKcal; p.MetaProteinaG = m.MetaProteinaG; p.AtualizadoEm = DateTime.UtcNow;

        var hoje = Horario.HojeLocal;
        db.Medidas.Add(new Medida { RegistradaEm = DateTime.UtcNow, DiaLocal = hoje, PesoKg = peso, CinturaCm = cintura });
        RegistrarMeta(db, p.Fase, m, hoje);

        return $"Perfil salvo: {altura:0} cm, {peso:0.#} kg" + (cintura is { } c ? $", cintura {c:0.#} cm" : "") +
               $", {idade} anos, {dias} dia(s) de musculação" + (p.LocalTreino is { } l ? $" ({l})" : "") + ".\n" +
               $"Gasto estimado: {m.Gasto} kcal/dia.\n" +
               $"Meta (fase {p.Fase}): {m.MetaKcal} kcal e {m.MetaProteinaG} g de proteína por dia." +
               (m.NoPiso ? $"\nA meta ficou no piso ({m.Piso} kcal); não vou sugerir menos que isso." : "") +
               "\nÉ uma estimativa de partida: o sistema ajusta pela média de peso das próximas semanas.";
    }

    public static void RegistrarMeta(AppDbContext db, string fase, Metas m, DateOnly desde) =>
        db.MetasDiarias.Add(new MetaDiaria
        {
            VigenteDesde = desde, Fase = fase, Kcal = m.MetaKcal, ProteinaG = m.MetaProteinaG,
            GastoKcal = m.Gasto, TmbKcal = m.Tmb, PisoKcal = m.Piso, NoPiso = m.NoPiso, CriadaEm = DateTime.UtcNow,
        });

    /// <summary>Recalcula a meta com o perfil atual (depois de mudar o piso). Nulo se o perfil está incompleto.</summary>
    public static async Task<Metas?> Recalcular(AppDbContext db, CancellationToken ct)
    {
        var p = await Perfis.Obter(db, ct);
        if (p is not { AlturaCm: { } a, PesoKg: { } peso, Idade: { } i, DiasTreinoSemana: { } d }) return null;
        var m = CalculadoraMetas.Calcular(peso, a, i, d, p.Fase, await Piso(db, ct));
        p.MetaKcal = m.MetaKcal; p.MetaProteinaG = m.MetaProteinaG; p.AtualizadoEm = DateTime.UtcNow;
        RegistrarMeta(db, p.Fase, m, Horario.HojeLocal);
        return m;
    }
}

/// <summary>
/// /perfil: sem argumentos mostra o perfil (ou começa a conversa se não houver); "novo" refaz em conversa;
/// "178 95 33 4" grava de uma vez; "piso 1900" / "piso padrao" muda o piso de calorias.
/// </summary>
public sealed class ComandoPerfil : IComando
{
    public string Nome => "perfil";
    public string Ajuda => "/perfil — mostra ou refaz (/perfil novo) o perfil e as metas; /perfil piso 1900";

    public async Task Executar(ContextoMensagem ctx, string argumentos, CancellationToken ct)
    {
        var p = await Perfis.Obter(ctx.Db, ct);
        var partes = argumentos.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        if (partes.Length == 0 && p.MetaKcal is not null)
        {
            var piso = await PerfilServico.Piso(ctx.Db, ct);
            ctx.Responder($"Perfil: {p.AlturaCm} cm, {p.PesoKg} kg, {p.Idade} anos, {p.DiasTreinoSemana} dia(s) de musculação" +
                          (p.LocalTreino is { } l ? $" ({l})" : "") + ".\n" +
                          $"Meta (fase {p.Fase}): {p.MetaKcal} kcal e {p.MetaProteinaG} g de proteína por dia.\n" +
                          $"Piso de calorias: {(piso is { } x ? $"{x} kcal (configurado)" : "a taxa basal (padrão)")}.\n" +
                          "Refazer: /perfil novo. Piso: /perfil piso 1900 ou /perfil piso padrao.");
            return;
        }
        if (partes.Length == 0 || (partes.Length == 1 && partes[0].ToLowerInvariant() == "novo"))
        {
            var inicio = PerfilConversa.Iniciar();
            p.EstadoConversa = PerfilConversa.Estado(inicio.Rascunho!);
            ctx.Responder(inicio.Texto);
            return;
        }
        if (partes[0].ToLowerInvariant() == "piso")
        {
            await MudarPiso(ctx, partes.Length > 1 ? partes[1].ToLowerInvariant() : "", ct);
            return;
        }
        if (partes.Length != 4
            || !Numero.Ler(partes[0], out var altura)
            || !Numero.Ler(partes[1], out var peso)
            || !int.TryParse(partes[2], out var idade)
            || !int.TryParse(partes[3], out var dias))
        {
            ctx.Responder("Use /perfil novo (em conversa) ou /perfil 178 95 33 4 (altura, peso, idade, dias de musculação).");
            return;
        }
        try { ctx.Responder(await PerfilServico.Aplicar(ctx.Db, altura, peso, null, idade, dias, null, ct)); }
        catch (ArgumentOutOfRangeException) { ctx.Responder("Algum valor ficou fora do esperado. Confira altura, peso e idade."); }
    }

    private static async Task MudarPiso(ContextoMensagem ctx, string arg, CancellationToken ct)
    {
        if (arg is "padrao" or "padrão")
            await ConfigDb.Gravar(ctx.Db, PerfilServico.ChavePiso, null, "", ct);
        else if (int.TryParse(arg, out var kcal) && kcal is >= CalculadoraMetas.PisoMinimo and <= CalculadoraMetas.PisoMaximo)
            await ConfigDb.Gravar(ctx.Db, PerfilServico.ChavePiso, kcal.ToString(),
                "Piso de calorias (kcal/dia): a meta nunca fica abaixo disso. Sem a chave, o piso é a taxa basal.", ct);
        else
        {
            ctx.Responder($"Use /perfil piso 1900 (entre {CalculadoraMetas.PisoMinimo} e {CalculadoraMetas.PisoMaximo}) ou /perfil piso padrao.");
            return;
        }
        await ctx.Db.SaveChangesAsync(ct); // o recálculo lê o piso do banco
        var m = await PerfilServico.Recalcular(ctx.Db, ct);
        ctx.Responder(m is null
            ? "Piso salvo. Vale quando o perfil for preenchido (/perfil novo)."
            : $"Piso {(arg.StartsWith("padr") ? "padrão (taxa basal)" : arg + " kcal")}. Meta recalculada: {m.MetaKcal} kcal e {m.MetaProteinaG} g de proteína." +
              (m.NoPiso ? " A meta está no piso." : ""));
    }
}

/// <summary>Texto livre enquanto o /perfil conversa está aberto.</summary>
public static class PerfilFluxo
{
    public static async Task Responder(ContextoMensagem ctx, Perfil perfil, RascunhoPerfil r, string texto, CancellationToken ct)
    {
        var passo = PerfilConversa.Responder(r, texto);
        perfil.EstadoConversa = passo.Rascunho is null ? null : PerfilConversa.Estado(passo.Rascunho);
        ctx.Responder(passo.Texto, passo.PerguntarLocal ? PerfilConversa.BotoesLocal() : null);
    }
}

/// <summary>Botões do último passo: perfil:local:academia|casa|ambos.</summary>
public sealed class CallbackPerfil : IFluxoCallback
{
    public string Prefixo => "perfil";

    public async Task Executar(ContextoMensagem ctx, string dados, CancellationToken ct)
    {
        var partes = dados.Split(':');
        if (partes is not ["local", var local] || !PerfilConversa.Locais.Contains(local)) return;
        var perfil = await Perfis.Obter(ctx.Db, ct);
        var r = PerfilConversa.Ler(perfil.EstadoConversa);
        if (r is null || r.Passo != "local" || !PerfilConversa.Completo(r))
        {
            ctx.Responder("Essa conversa de perfil já terminou. Para refazer: /perfil novo.");
            return;
        }
        perfil.EstadoConversa = null;
        ctx.Responder(await PerfilServico.Aplicar(ctx.Db, r.AlturaCm!.Value, r.PesoKg!.Value, r.CinturaCm,
            r.Idade!.Value, r.Dias!.Value, local, ct));
    }
}
