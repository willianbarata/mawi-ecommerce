using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Orbe.PrintAgent;

// Agente de impressão do PDV (docs/33, F7-AG).
//   orbe-print-agent                → roda (console, serviço do Windows ou systemd)
//   orbe-print-agent --test-page    → imprime uma página de teste local (diagnóstico, sem a API)
// Configuração: appsettings.json, variáveis ORBE_Agent__AgentKey etc. ou argumentos --Agent:AgentKey=...
var builder = Host.CreateApplicationBuilder(args.Where(a => a != "--test-page").ToArray());
builder.Configuration.AddEnvironmentVariables("ORBE_");
builder.Services.AddWindowsService(o => o.ServiceName = "Orbe Print Agent");
builder.Services.AddSystemd();
builder.Services.Configure<AgentOptions>(builder.Configuration.GetSection(AgentOptions.Section));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<PrinterFactory>();
builder.Services.AddSingleton<Func<IPrinter>>(sp => () => sp.GetRequiredService<PrinterFactory>().Create());
builder.Services.AddHttpClient<AgentApi>(c => c.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddHostedService<AgentWorker>();

using var host = builder.Build();

if (args.Contains("--test-page"))
{
    var options = host.Services.GetRequiredService<IOptions<AgentOptions>>().Value;
    var job = new PrintJob(Guid.Empty, "Test", "Teste local do agente",
        false,
        [
            new PrintLine("text", "TESTE DO AGENTE", "center", true, 2),
            new PrintLine("text", $"Impressora: {options.Printer.Kind} {options.Printer.Host ?? options.Printer.Path}", "center"),
            new PrintLine("text", "ÁÉÍÓÚ ÂÊÔ ÃÕ Ç à"),
            new PrintLine("line"),
            new PrintLine("qr", "https://orbe.app", "center"),
            new PrintLine("feed"),
            new PrintLine("cut"),
        ],
        80);
    await host.Services.GetRequiredService<Func<IPrinter>>()().PrintAsync(job, EscPos.Render(job), CancellationToken.None);
    host.Services.GetRequiredService<ILogger<AgentApi>>().LogInformation("Página de teste enviada.");
    return;
}

await host.RunAsync();
