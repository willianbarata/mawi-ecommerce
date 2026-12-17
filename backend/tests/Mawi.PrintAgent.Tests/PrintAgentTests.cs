using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Mawi.PrintAgent;

namespace Mawi.PrintAgent.Tests;

public sealed class EscPosTests
{
    private static PrintJob Job(int paper = 80, bool drawer = false, params PrintLine[] lines) => new(Guid.NewGuid(), "Receipt", "Venda #1", drawer, lines, paper);

    private static bool Contains(byte[] haystack, byte[] needle) =>
        Enumerable.Range(0, haystack.Length - needle.Length + 1).Any(i => haystack.AsSpan(i, needle.Length).SequenceEqual(needle));

    [Fact]
    public void F7_AG_03_cupom_inicia_impressora_com_acentos_em_cp860_negrito_centralizado_e_corte()
    {
        var bytes = EscPos.Render(Job(80, false, new PrintLine("text", "PÃO DE QUEIJO", "center", true), new PrintLine("cut")));
        bytes.Take(2).ShouldBe(new byte[] { 0x1B, (byte)'@' });
        Contains(bytes, [0x1B, (byte)'t', 3]).ShouldBeTrue(); // PC860
        Contains(bytes, [0x1B, (byte)'a', 1]).ShouldBeTrue(); // centro
        Contains(bytes, [0x1B, (byte)'E', 1]).ShouldBeTrue(); // negrito
        Contains(bytes, [0x1D, (byte)'V', 66, 0]).ShouldBeTrue(); // corte
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Contains(bytes, Encoding.GetEncoding(860).GetBytes("PÃO")).ShouldBeTrue();
    }

    [Fact]
    public void F7_AG_03_linha_separadora_usa_a_largura_da_bobina_58_ou_80()
    {
        EscPos.Columns(58).ShouldBe(32);
        EscPos.Columns(80).ShouldBe(48);
        Contains(EscPos.Render(Job(58, false, new PrintLine("line"))), Encoding.ASCII.GetBytes(new string('-', 32) + "\n")).ShouldBeTrue();
    }

    [Fact]
    public void F7_AG_04_venda_em_dinheiro_abre_a_gaveta()
    {
        Contains(EscPos.Render(Job(80, true, new PrintLine("text", "TOTAL"))), EscPos.DrawerKick()).ShouldBeTrue();
        Contains(EscPos.Render(Job(80, false, new PrintLine("text", "TOTAL"))), EscPos.DrawerKick()).ShouldBeFalse();
    }

    [Fact]
    public void F7_AG_03_qr_code_da_nfce_vai_com_o_tamanho_certo()
    {
        var key = "35261112345678000199650010000000011000000019";
        var qr = EscPos.QrCode(key);
        var length = key.Length + 3;
        Contains(qr, [0x1D, (byte)'(', (byte)'k', (byte)(length % 256), (byte)(length / 256), 49, 80, 48]).ShouldBeTrue();
        Contains(qr, Encoding.ASCII.GetBytes(key)).ShouldBeTrue();
    }

    [Fact]
    public void Texto_longo_quebra_sem_cortar_palavras()
    {
        EscPos.Wrap("Pizza Margherita grande com borda recheada de catupiry", 20).ShouldBe(["Pizza Margherita", "grande com borda", "recheada de catupiry"]);
    }
}

public sealed class AgentWorkerTests
{
    private sealed class FakeApi : HttpMessageHandler
    {
        public Queue<string> Jobs { get; } = new();

        public List<(Guid Id, bool Ok, string? Error)> Results { get; } = [];

        public List<string?> Keys { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Keys.Add(request.Headers.TryGetValues("X-Agent-Key", out var k) ? k.Single() : null);
            if (request.Method == HttpMethod.Get)
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Jobs.Count > 0 ? Jobs.Dequeue() : string.Empty) };
            }

            var id = Guid.Parse(request.RequestUri!.Segments[^2].TrimEnd('/'));
            var body = JsonSerializer.Deserialize<JsonElement>(await request.Content!.ReadAsStringAsync(cancellationToken));
            Results.Add((id, body.GetProperty("ok").GetBoolean(), body.GetProperty("error").GetString()));
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }
    }

    private sealed class FakePrinter(Exception? fail = null) : IPrinter
    {
        public List<byte[]> Printed { get; } = [];

        public Task PrintAsync(PrintJob job, byte[] data, CancellationToken cancellationToken)
        {
            if (fail is not null)
            {
                throw fail;
            }

            Printed.Add(data);
            return Task.CompletedTask;
        }
    }

    private static (AgentWorker Worker, FakeApi Api) Create(IPrinter printer)
    {
        var api = new FakeApi();
        var options = Options.Create(new AgentOptions { ApiUrl = "http://api.test", AgentKey = "pa_teste" });
        var worker = new AgentWorker(new AgentApi(new HttpClient(api), options), () => printer, options, NullLogger<AgentWorker>.Instance, TimeProvider.System);
        return (worker, api);
    }

    private static string JobJson(Guid id) =>
        JsonSerializer.Serialize(new { id, kind = "Receipt", title = "Venda #7", openDrawer = true, paperWidth = 80, lines = new[] { new { type = "text", text = "TOTAL R$ 43,70", align = "right", bold = true, size = 2 } } });

    [Fact]
    public async Task F7_AG_02_imprime_o_proximo_trabalho_e_confirma_com_a_chave_do_agente()
    {
        var printer = new FakePrinter();
        var (worker, api) = Create(printer);
        var id = Guid.NewGuid();
        api.Jobs.Enqueue(JobJson(id));

        (await worker.RunOnceAsync(CancellationToken.None)).ShouldBeTrue();
        (await worker.RunOnceAsync(CancellationToken.None)).ShouldBeFalse(); // fila vazia

        printer.Printed.ShouldHaveSingleItem();
        api.Results.ShouldBe([(id, true, null)]);
        api.Keys.ShouldAllBe(k => k == "pa_teste");
    }

    [Fact]
    public async Task F7_AG_02_impressora_desligada_devolve_o_trabalho_para_a_fila_com_o_erro()
    {
        var (worker, api) = Create(new FakePrinter(new SocketException((int)SocketError.ConnectionRefused)));
        var id = Guid.NewGuid();
        api.Jobs.Enqueue(JobJson(id));

        (await worker.RunOnceAsync(CancellationToken.None)).ShouldBeTrue();

        api.Results.ShouldHaveSingleItem().Id.ShouldBe(id);
        api.Results[0].Ok.ShouldBeFalse();
        api.Results[0].Error.ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task F7_AG_03_impressora_de_rede_recebe_os_bytes_na_porta_raw()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var received = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync();
            using var ms = new MemoryStream();
            await client.GetStream().CopyToAsync(ms);
            return ms.ToArray();
        });

        var options = Options.Create(new AgentOptions { Printer = new PrinterOptions { Kind = PrinterKind.Network, Host = "127.0.0.1", Port = port } });
        var printer = new PrinterFactory(options, NullLogger<PrinterFactory>.Instance).Create();
        var job = new PrintJob(Guid.NewGuid(), "Test", "Teste", false, [new PrintLine("text", "OLÁ")], 80);
        var data = EscPos.Render(job);
        await printer.PrintAsync(job, data, CancellationToken.None);

        (await received.WaitAsync(TimeSpan.FromSeconds(5))).ShouldBe(data);
        listener.Stop();
    }
}
