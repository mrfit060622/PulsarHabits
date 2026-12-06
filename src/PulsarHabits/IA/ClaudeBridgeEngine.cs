using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using PulsarHabits.Configuracao;
using PulsarHabits.Dados;
using PulsarHabits.Telegram;

namespace PulsarHabits.IA;

/// <summary>
/// Chama o bridge local (POST /v2/executar, contrato em bridge/README.md) e registra cada chamada em core.chamada_ia.
/// Retenta uma vez só <c>timeout</c> e <c>interno</c>. Os outros erros sobem na hora:
/// passageiros viram <see cref="IaIndisponivelException"/> (mensagem fica pendente), o resto <see cref="IaFalhaException"/>.
/// </summary>
public sealed class ClaudeBridgeEngine(
    HttpClient http,
    IOptions<Opcoes> opcoes,
    IServiceScopeFactory scopes,
    ILogger<ClaudeBridgeEngine> log) : IAiEngine
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    /// <summary>Espera antes da nova tentativa (os testes zeram).</summary>
    internal TimeSpan EsperaRetentativa { get; set; } = TimeSpan.FromSeconds(3);

    private sealed class RespostaBridge
    {
        public bool Ok { get; set; }
        public string? Texto { get; set; }
        public JsonElement? Json { get; set; }
        public string? SessaoId { get; set; }
        public int DuracaoMs { get; set; }
        public ErroBridge? Erro { get; set; }
    }

    private sealed class ErroBridge
    {
        public string Tipo { get; set; } = "interno";
        public string? Mensagem { get; set; }
    }

    /// <summary>Erro da chamada com o tipo do contrato; vira exceção pública no fim.</summary>
    private sealed class ErroChamada(string tipo, string mensagem) : Exception(mensagem)
    {
        public string Tipo { get; } = tipo;
    }

    /// <summary>
    /// Pendente (reprocessa depois): limite da assinatura, login expirado, timeout, rede fora,
    /// token recusado e bridge fora do ar. Os demais (esquema_invalido, invalido, interno) são falha da chamada.
    /// </summary>
    public static bool EhPassageiro(string tipo) =>
        tipo is "limite" or "login" or "timeout" or "rede" or "auth" or "bridge_fora";

    /// <summary>Só vale tentar de novo na hora o que pode ter sido acaso. Limite e login não mudam em segundos.</summary>
    public static bool DeveRetentar(string tipo) => tipo is "timeout" or "interno";

    public const int MaxTentativas = 2;

    public async Task<RespostaIa> Executar(PedidoIa pedido, CancellationToken ct)
    {
        for (var tentativa = 1; ; tentativa++)
        {
            try
            {
                return await ChamarUmaVez(pedido, ct);
            }
            catch (ErroChamada e) when (tentativa < MaxTentativas && DeveRetentar(e.Tipo))
            {
                log.LogWarning("IA {Agente}: {Tipo} na tentativa {N}; tentando de novo", pedido.Agente, e.Tipo, tentativa);
                await Task.Delay(EsperaRetentativa, ct);
            }
            catch (ErroChamada e)
            {
                throw EhPassageiro(e.Tipo)
                    ? new IaIndisponivelException(e.Tipo, e.Message)
                    : new IaFalhaException(e.Tipo, e.Message);
            }
        }
    }

    private async Task<RespostaIa> ChamarUmaVez(PedidoIa pedido, CancellationToken ct)
    {
        var tom = await LerTom(pedido.AgenteTom ?? pedido.Agente, ct);
        var inicio = DateTime.UtcNow;
        var sw = Stopwatch.StartNew();
        string? tipoErro = null;
        var sucesso = false;
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, opcoes.Value.BridgeUrl.TrimEnd('/') + "/v2/executar")
            {
                Content = JsonContent.Create(new
                {
                    agente = pedido.Agente,
                    prompt = Tons.Aplicar(pedido.Prompt, tom),
                    contexto = pedido.Contexto,
                    arquivos = pedido.Arquivos ?? Array.Empty<string>(),
                    max_turnos = pedido.MaxTurnos,
                    timeout_s = pedido.TimeoutSegundos,
                    esquema_json = pedido.EsquemaJson,
                    sessao_id = pedido.SessaoId,
                }, options: Json),
            };
            if (!string.IsNullOrEmpty(opcoes.Value.BridgeToken))
                req.Headers.Add("X-Bridge-Token", opcoes.Value.BridgeToken);

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(pedido.TimeoutSegundos + 30));

            HttpResponseMessage resp;
            try
            {
                resp = await http.SendAsync(req, cts.Token);
            }
            catch (HttpRequestException ex)
            {
                tipoErro = "bridge_fora";
                throw new ErroChamada(tipoErro, ex.Message);
            }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested)
            {
                tipoErro = "timeout";
                throw new ErroChamada(tipoErro, "Sem resposta do bridge.");
            }

            using (resp)
            {
                RespostaBridge? r;
                try
                {
                    r = await resp.Content.ReadFromJsonAsync<RespostaBridge>(Json, ct);
                }
                catch (JsonException)
                {
                    r = null;
                }
                if (r is null)
                {
                    tipoErro = "interno";
                    throw new ErroChamada(tipoErro, $"Resposta do bridge sem JSON (HTTP {(int)resp.StatusCode}).");
                }
                if (r.Ok)
                {
                    sucesso = true;
                    return new RespostaIa(r.Texto ?? "", r.SessaoId, r.DuracaoMs,
                        r.Json is { ValueKind: JsonValueKind.Object } j ? j : null);
                }

                tipoErro = r.Erro?.Tipo ?? "interno";
                throw new ErroChamada(tipoErro, r.Erro?.Mensagem ?? "sem detalhe");
            }
        }
        finally
        {
            // Sem tipo e sem sucesso = cancelada (worker parando) ou exceção inesperada: não conta como sucesso.
            await Registrar(pedido, inicio, (int)sw.ElapsedMilliseconds, sucesso ? null : tipoErro ?? "cancelada");
        }
    }

    /// <summary>Tom do agente (/tom, C1.14). Sem banco, segue sem tom: não vale derrubar a chamada por isso.</summary>
    private async Task<string?> LerTom(string agente, CancellationToken ct)
    {
        try
        {
            using var scope = scopes.CreateScope();
            return await Tons.Ler(scope.ServiceProvider.GetRequiredService<AppDbContext>(), agente, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            log.LogWarning(ex, "Não consegui ler o tom do agente {Agente}", agente);
            return null;
        }
    }

    private async Task Registrar(PedidoIa pedido, DateTime inicio, int duracaoMs, string? tipoErro)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.ChamadasIa.Add(new ChamadaIa
            {
                Agente = pedido.Agente,
                InicioEm = inicio,
                DuracaoMs = duracaoMs,
                Sucesso = tipoErro is null,
                TipoErro = tipoErro,
                CorrelacaoId = pedido.CorrelacaoId,
            });
            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Não consegui registrar a chamada de IA");
        }
    }
}
