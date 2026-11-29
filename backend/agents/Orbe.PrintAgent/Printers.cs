using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Orbe.PrintAgent;

public enum PrinterKind
{
    /// <summary>Impressora de rede (RAW na porta 9100).</summary>
    Network,

    /// <summary>
    /// Arquivo ou porta: no Windows, o compartilhamento da impressora USB (ex.: <c>\\localhost\TERMICA</c>) recebe o RAW;
    /// no Linux, <c>/dev/usb/lp0</c>. Também serve para gravar num arquivo durante testes.
    /// </summary>
    File,

    /// <summary>Só mostra a prévia em texto no log (demonstração sem impressora).</summary>
    Console,
}

public sealed class PrinterOptions
{
    public PrinterKind Kind { get; set; } = PrinterKind.Console;

    public string? Host { get; set; }

    public int Port { get; set; } = 9100;

    public string? Path { get; set; }
}

public sealed class AgentOptions
{
    public const string Section = "Agent";

    /// <summary>Endereço da API (ex.: https://api.suaempresa.com.br).</summary>
    public string ApiUrl { get; set; } = "http://localhost:5080";

    /// <summary>Chave gerada no painel (Caixas (PDV) → Agente de impressão). Mostrada uma única vez.</summary>
    public string AgentKey { get; set; } = string.Empty;

    /// <summary>Intervalo entre consultas quando não há trabalho.</summary>
    public int PollSeconds { get; set; } = 2;

    public PrinterOptions Printer { get; set; } = new();
}

public interface IPrinter
{
    Task PrintAsync(PrintJob job, byte[] data, CancellationToken cancellationToken);
}

internal sealed class PrinterFactory(IOptions<AgentOptions> options, ILogger<PrinterFactory> logger)
{
    public IPrinter Create() => options.Value.Printer.Kind switch
    {
        PrinterKind.Network => new NetworkPrinter(options.Value.Printer.Host ?? throw new InvalidOperationException("Agent:Printer:Host não configurado."), options.Value.Printer.Port),
        PrinterKind.File => new FilePrinter(options.Value.Printer.Path ?? throw new InvalidOperationException("Agent:Printer:Path não configurado.")),
        _ => new ConsolePrinter(logger),
    };
}

internal sealed class NetworkPrinter(string host, int port) : IPrinter
{
    public async Task PrintAsync(PrintJob job, byte[] data, CancellationToken cancellationToken)
    {
        using var client = new TcpClient { SendTimeout = 5000 };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        await client.ConnectAsync(host, port, timeout.Token);
        await using var stream = client.GetStream();
        await stream.WriteAsync(data, timeout.Token);
        await stream.FlushAsync(timeout.Token);
    }
}

internal sealed class FilePrinter(string path) : IPrinter
{
    public async Task PrintAsync(PrintJob job, byte[] data, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
        await stream.WriteAsync(data, cancellationToken);
    }
}

internal sealed class ConsolePrinter(ILogger logger) : IPrinter
{
    public Task PrintAsync(PrintJob job, byte[] data, CancellationToken cancellationToken)
    {
        logger.LogInformation("Prévia de \"{Title}\" ({Bytes} bytes ESC/POS):{NewLine}{Preview}", job.Title, data.Length, Environment.NewLine, EscPos.Preview(job));
        return Task.CompletedTask;
    }
}
