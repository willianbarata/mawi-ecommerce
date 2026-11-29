using System.Text;

namespace Orbe.PrintAgent;

/// <summary>Linha do trabalho de impressão, como a API envia (PrintLine do módulo Pos).</summary>
public sealed record PrintLine(string Type, string? Text = null, string Align = "left", bool Bold = false, int Size = 1);

/// <summary>Trabalho de impressão (cupom, sangria, fechamento, teste) — <c>GET /api/v1/agent/jobs/next</c>.</summary>
public sealed record PrintJob(Guid Id, string Kind, string Title, bool OpenDrawer, IReadOnlyList<PrintLine> Lines, int PaperWidth);

/// <summary>
/// Converte o trabalho em comandos ESC/POS (padrão Epson, aceito pela maioria das térmicas nacionais:
/// Elgin, Bematech, Daruma, Tanca, Epson). Texto em CP860 (português), QR Code nativo (GS ( k).
/// </summary>
public static class EscPos
{
    private const byte Esc = 0x1B;
    private const byte Gs = 0x1D;

    static EscPos() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private static Encoding Cp860 => Encoding.GetEncoding(860);

    /// <summary>Colunas da fonte A: 48 na bobina de 80 mm, 32 na de 58 mm.</summary>
    public static int Columns(int paperWidth) => paperWidth <= 58 ? 32 : 48;

    public static byte[] Render(PrintJob job)
    {
        var columns = Columns(job.PaperWidth);
        var buffer = new List<byte>(1024);
        buffer.AddRange([Esc, (byte)'@']); // inicializa
        buffer.AddRange([Esc, (byte)'t', 3]); // tabela de caracteres PC860 (português)

        if (job.OpenDrawer)
        {
            buffer.AddRange(DrawerKick());
        }

        foreach (var line in job.Lines)
        {
            switch (line.Type)
            {
                case "text":
                    buffer.AddRange([Esc, (byte)'a', Alignment(line.Align)]);
                    buffer.AddRange([Esc, (byte)'E', line.Bold ? (byte)1 : (byte)0]);
                    var size = (byte)Math.Clamp(line.Size, 1, 4);
                    buffer.AddRange([Gs, (byte)'!', (byte)(((size - 1) << 4) | (size - 1))]);
                    foreach (var part in Wrap(line.Text ?? string.Empty, columns / size))
                    {
                        buffer.AddRange(Cp860.GetBytes(part));
                        buffer.Add((byte)'\n');
                    }

                    buffer.AddRange([Gs, (byte)'!', 0]);
                    buffer.AddRange([Esc, (byte)'E', 0]);
                    break;
                case "line":
                    buffer.AddRange([Esc, (byte)'a', 0]);
                    buffer.AddRange(Cp860.GetBytes(new string('-', columns)));
                    buffer.Add((byte)'\n');
                    break;
                case "qr":
                    buffer.AddRange([Esc, (byte)'a', Alignment(line.Align)]);
                    buffer.AddRange(QrCode(line.Text ?? string.Empty));
                    buffer.Add((byte)'\n');
                    break;
                case "feed":
                    buffer.AddRange([Esc, (byte)'d', 3]);
                    break;
                case "cut":
                    buffer.AddRange([Gs, (byte)'V', 66, 0]); // avança e corta parcial
                    break;
                case "drawer":
                    buffer.AddRange(DrawerKick());
                    break;
            }
        }

        buffer.AddRange([Esc, (byte)'a', 0]);
        return [.. buffer];
    }

    /// <summary>Pulso no pino 2 da gaveta (ESC p 0 25 250).</summary>
    public static byte[] DrawerKick() => [Esc, (byte)'p', 0, 25, 250];

    private static byte Alignment(string align) => align switch
    {
        "center" => 1,
        "right" => 2,
        _ => 0,
    };

    /// <summary>QR Code modelo 2, módulo 6, correção M (GS ( k).</summary>
    public static byte[] QrCode(string data)
    {
        var payload = Encoding.UTF8.GetBytes(data);
        var length = payload.Length + 3;
        var bytes = new List<byte>
        {
            Gs, (byte)'(', (byte)'k', 4, 0, 49, 65, 50, 0, // modelo 2
            Gs, (byte)'(', (byte)'k', 3, 0, 49, 67, 6, // tamanho do módulo
            Gs, (byte)'(', (byte)'k', 3, 0, 49, 69, 49, // correção M
            Gs, (byte)'(', (byte)'k', (byte)(length % 256), (byte)(length / 256), 49, 80, 48,
        };
        bytes.AddRange(payload);
        bytes.AddRange([Gs, (byte)'(', (byte)'k', 3, 0, 49, 81, 48]); // imprime
        return [.. bytes];
    }

    /// <summary>Quebra o texto na largura da bobina sem cortar palavras (quando couber).</summary>
    public static IEnumerable<string> Wrap(string text, int width)
    {
        width = Math.Max(1, width);
        foreach (var paragraph in text.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n'))
        {
            var rest = paragraph;
            while (rest.Length > width)
            {
                var cut = rest.LastIndexOf(' ', width);
                if (cut <= 0)
                {
                    cut = width;
                }

                yield return rest[..cut].TrimEnd();
                rest = rest[cut..].TrimStart();
            }

            yield return rest;
        }
    }

    /// <summary>Prévia em texto (diagnóstico e modo "console").</summary>
    public static string Preview(PrintJob job)
    {
        var columns = Columns(job.PaperWidth);
        var sb = new StringBuilder();
        foreach (var line in job.Lines)
        {
            switch (line.Type)
            {
                case "text":
                    foreach (var part in Wrap(line.Text ?? string.Empty, columns / Math.Clamp(line.Size, 1, 4)))
                    {
                        sb.AppendLine(line.Align switch
                        {
                            "center" => part.PadLeft((columns + part.Length) / 2),
                            "right" => part.PadLeft(columns),
                            _ => part,
                        });
                    }

                    break;
                case "line":
                    sb.AppendLine(new string('-', columns));
                    break;
                case "qr":
                    sb.AppendLine($"[QR] {line.Text}");
                    break;
                case "cut":
                    sb.AppendLine(new string('✂', 3));
                    break;
            }
        }

        return sb.ToString();
    }
}
