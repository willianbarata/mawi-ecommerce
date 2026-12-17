using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Mawi.PrintAgent;

/// <summary>Conversa com a API: só a chave do agente identifica a empresa e o caixa (sem login de usuário).</summary>
public sealed class AgentApi(HttpClient http, IOptions<AgentOptions> options)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly string Version = typeof(AgentApi).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "dev";

    private HttpRequestMessage Request(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, new Uri(new Uri(options.Value.ApiUrl.TrimEnd('/') + "/"), path.TrimStart('/')));
        request.Headers.Add("X-Agent-Key", options.Value.AgentKey);
        request.Headers.Add("X-Agent-Version", Version);
        return request;
    }

    /// <summary>Próximo trabalho do caixa (null quando a fila está vazia).</summary>
    public async Task<PrintJob?> NextAsync(CancellationToken cancellationToken)
    {
        using var response = await http.SendAsync(Request(HttpMethod.Get, "api/v1/agent/jobs/next"), cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            throw new UnauthorizedAccessException("Chave do agente inválida ou revogada. Gere outra no painel (Caixas (PDV) → Agente de impressão).");
        }

        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        return string.IsNullOrWhiteSpace(body) || body == "null" ? null : JsonSerializer.Deserialize<PrintJob>(body, Json);
    }

    public async Task ReportAsync(Guid jobId, bool ok, string? error, CancellationToken cancellationToken)
    {
        using var request = Request(HttpMethod.Post, $"api/v1/agent/jobs/{jobId}/result");
        request.Content = JsonContent.Create(new { ok, error }, options: Json);
        using var response = await http.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
    }
}

/// <summary>
/// Laço do agente (F7-AG-02): busca o próximo trabalho, imprime e confirma. Sem internet ou com a API fora,
/// espera com intervalo crescente (até 30 s); a fila fica no servidor, então nada se perde enquanto o agente está fora.
/// Falha na impressora volta para a fila (3 tentativas, depois aparece como falha no painel).
/// </summary>
public sealed class AgentWorker(AgentApi api, Func<IPrinter> printer, IOptions<AgentOptions> options, ILogger<AgentWorker> logger, TimeProvider time) : BackgroundService
{
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (string.IsNullOrWhiteSpace(options.Value.AgentKey))
        {
            logger.LogError("Configure Agent:AgentKey com a chave gerada no painel (Caixas (PDV) → Agente de impressão).");
            return;
        }

        var backoff = TimeSpan.Zero;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var worked = await RunOnceAsync(stoppingToken);
                backoff = TimeSpan.Zero;
                if (!worked)
                {
                    await Task.Delay(TimeSpan.FromSeconds(Math.Max(1, options.Value.PollSeconds)), time, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (UnauthorizedAccessException ex)
            {
                logger.LogError("{Message}", ex.Message);
                await Task.Delay(MaxBackoff, time, stoppingToken);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                backoff = backoff == TimeSpan.Zero ? TimeSpan.FromSeconds(2) : TimeSpan.FromTicks(Math.Min(MaxBackoff.Ticks, backoff.Ticks * 2));
                logger.LogWarning("API indisponível ({Error}); nova tentativa em {Seconds} s.", ex.Message, backoff.TotalSeconds);
                await Task.Delay(backoff, time, stoppingToken);
            }
        }
    }

    /// <summary>Processa um trabalho; false quando a fila estava vazia.</summary>
    public async Task<bool> RunOnceAsync(CancellationToken cancellationToken)
    {
        var job = await api.NextAsync(cancellationToken);
        if (job is null)
        {
            return false;
        }

        try
        {
            await printer().PrintAsync(job, EscPos.Render(job), cancellationToken);
            await api.ReportAsync(job.Id, true, null, cancellationToken);
            logger.LogInformation("Impresso: {Title}", job.Title);
        }
        catch (Exception ex) when (ex is IOException or System.Net.Sockets.SocketException or UnauthorizedAccessException or InvalidOperationException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Falha ao imprimir {Title}: {Error}", job.Title, ex.Message);
            await api.ReportAsync(job.Id, false, ex.Message, cancellationToken);
        }

        return true;
    }
}
