using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Mawi.Infrastructure.Documents;

public enum PdfFont
{
    Regular,
    Bold,
}

/// <summary>
/// Gerador de PDF mínimo e sem dependências (licença própria do projeto): páginas em milímetros,
/// texto com as fontes padrão Helvetica (WinAnsi — cobre acentos do português), retângulos e
/// códigos de barras vetoriais. Suficiente para etiquetas, recibos e comandas; layouts ricos
/// devem usar outra solução (docs/10-arquitetura.md §12).
/// </summary>
public sealed class SimplePdf
{
    private const double PointsPerMm = 72 / 25.4;

    // Larguras da Helvetica (AFM, 1/1000 em) para ASCII 32–126; demais caracteres usam a letra base.
    private static readonly int[] HelveticaWidths =
    [
        278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278,
        556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 278, 278, 584, 584, 584, 556,
        1015, 667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778,
        667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 278, 278, 278, 469, 556,
        333, 556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833, 556, 556,
        556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500, 334, 260, 334, 584,
    ];

    private static readonly Encoding WinAnsi = Encoding.Latin1;

    private readonly List<Page> _pages = [];

    public int PageCount => _pages.Count;

    /// <summary>Largura aproximada do texto em mm (negrito ≈ 6% mais largo).</summary>
    public static double TextWidth(string text, double sizePt, PdfFont font = PdfFont.Regular)
    {
        var units = 0d;
        foreach (var ch in text)
        {
            var c = BaseLetter(ch);
            units += c is >= ' ' and <= '~' ? HelveticaWidths[c - ' '] : 556;
        }

        var factor = font == PdfFont.Bold ? 1.06 : 1;
        return units / 1000 * sizePt * factor / PointsPerMm;
    }

    /// <summary>Corta o texto (com "…") para caber na largura em mm.</summary>
    public static string Fit(string text, double widthMm, double sizePt, PdfFont font = PdfFont.Regular)
    {
        if (TextWidth(text, sizePt, font) <= widthMm)
        {
            return text;
        }

        var cut = text;
        while (cut.Length > 1 && TextWidth(cut + "...", sizePt, font) > widthMm)
        {
            cut = cut[..^1];
        }

        return cut.TrimEnd() + "...";
    }

    /// <summary>Quebra o texto em até <paramref name="maxLines"/> linhas que caibam na largura.</summary>
    public static IReadOnlyList<string> Wrap(string text, double widthMm, double sizePt, int maxLines, PdfFont font = PdfFont.Regular)
    {
        var lines = new List<string>();
        var current = string.Empty;
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = current.Length == 0 ? word : current + " " + word;
            if (TextWidth(candidate, sizePt, font) <= widthMm || current.Length == 0)
            {
                current = candidate;
                continue;
            }

            lines.Add(current);
            current = word;
        }

        if (current.Length > 0)
        {
            lines.Add(current);
        }

        if (lines.Count > maxLines)
        {
            var rest = string.Join(' ', lines.Skip(maxLines - 1));
            lines = [.. lines.Take(maxLines - 1), rest];
        }

        return lines.Select(l => Fit(l, widthMm, sizePt, font)).ToList();
    }

    public PdfPage AddPage(double widthMm, double heightMm)
    {
        var page = new Page(widthMm, heightMm);
        _pages.Add(page);
        return new PdfPage(page);
    }

    public byte[] ToBytes()
    {
        if (_pages.Count == 0)
        {
            AddPage(210, 297);
        }

        using var output = new MemoryStream();
        var offsets = new List<long>();
        void Write(string s) => output.Write(WinAnsi.GetBytes(s));

        void BeginObject()
        {
            offsets.Add(output.Position);
            Write($"{offsets.Count} 0 obj\n");
        }

        Write("%PDF-1.4\n%âãÏÓ\n");

        // 1 catálogo, 2 páginas, 3 Helvetica, 4 Helvetica-Bold, depois (página, conteúdo) por página.
        var pageIds = Enumerable.Range(0, _pages.Count).Select(i => 5 + (i * 2)).ToList();
        BeginObject();
        Write("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        BeginObject();
        Write($"<< /Type /Pages /Count {_pages.Count} /Kids [{string.Join(' ', pageIds.Select(id => $"{id} 0 R"))}] >>\nendobj\n");
        BeginObject();
        Write("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>\nendobj\n");
        BeginObject();
        Write("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>\nendobj\n");

        foreach (var page in _pages)
        {
            var contentId = offsets.Count + 2;
            BeginObject();
            Write($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {N(page.WidthMm * PointsPerMm)} {N(page.HeightMm * PointsPerMm)}] " +
                  $"/Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> /Contents {contentId} 0 R >>\nendobj\n");

            var raw = WinAnsi.GetBytes(page.Content.ToString());
            using var compressed = new MemoryStream();
            using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            {
                zlib.Write(raw);
            }

            BeginObject();
            Write($"<< /Length {compressed.Length} /Filter /FlateDecode >>\nstream\n");
            output.Write(compressed.ToArray());
            Write("\nendstream\nendobj\n");
        }

        var xref = output.Position;
        Write($"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            Write($"{offset:D10} 00000 n \n");
        }

        Write($"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R /Info << /Producer (MAWI) >> >>\nstartxref\n{xref}\n%%EOF\n");
        return output.ToArray();
    }

    internal static string N(double value) => Math.Round(value, 3).ToString("0.###", CultureInfo.InvariantCulture);

    private static char BaseLetter(char ch)
    {
        if (ch < 128)
        {
            return ch;
        }

        var decomposed = ch.ToString().Normalize(NormalizationForm.FormD);
        return decomposed.Length > 0 && decomposed[0] < 128 ? decomposed[0] : 'o';
    }

    internal sealed class Page(double widthMm, double heightMm)
    {
        public double WidthMm { get; } = widthMm;

        public double HeightMm { get; } = heightMm;

        public StringBuilder Content { get; } = new();
    }

    /// <summary>Página com origem no canto superior esquerdo, em milímetros.</summary>
    public sealed class PdfPage
    {
        private readonly Page _page;

        internal PdfPage(Page page) => _page = page;

        public double WidthMm => _page.WidthMm;

        public double HeightMm => _page.HeightMm;

        /// <summary>Texto com a linha de base em <paramref name="baselineMm"/> (medida a partir do topo).</summary>
        public void Text(double xMm, double baselineMm, string text, double sizePt, PdfFont font = PdfFont.Regular)
        {
            var name = font == PdfFont.Bold ? "F2" : "F1";
            _page.Content.Append(CultureInfo.InvariantCulture, $"BT /{name} {N(sizePt)} Tf {X(xMm)} {Y(baselineMm)} Td ({Escape(text)}) Tj ET\n");
        }

        public void TextCentered(double centerXMm, double baselineMm, string text, double sizePt, PdfFont font = PdfFont.Regular) =>
            Text(centerXMm - (TextWidth(text, sizePt, font) / 2), baselineMm, text, sizePt, font);

        public void TextRight(double rightXMm, double baselineMm, string text, double sizePt, PdfFont font = PdfFont.Regular) =>
            Text(rightXMm - TextWidth(text, sizePt, font), baselineMm, text, sizePt, font);

        /// <summary>Linha horizontal fina (ex.: preço "de" riscado, borda de corte).</summary>
        public void Line(double x1Mm, double y1Mm, double x2Mm, double y2Mm, double widthPt = 0.5) =>
            _page.Content.Append(CultureInfo.InvariantCulture, $"{N(widthPt)} w {X(x1Mm)} {Y(y1Mm)} m {X(x2Mm)} {Y(y2Mm)} l S\n");

        public void FillRect(double xMm, double yMm, double widthMm, double heightMm) =>
            _page.Content.Append(CultureInfo.InvariantCulture, $"{X(xMm)} {Y(yMm + heightMm)} {N(widthMm * PointsPerMm)} {N(heightMm * PointsPerMm)} re f\n");

        /// <summary>
        /// Desenha o código de barras centralizado na largura dada; retorna a largura usada, ou 0 quando
        /// não cabe com o módulo mínimo legível (0,19 mm ≈ 1,5 ponto de uma térmica de 203 dpi).
        /// </summary>
        public double Barcode(BarcodeModules barcode, double xMm, double yMm, double maxWidthMm, double heightMm)
        {
            const double MinModule = 0.19;
            const double MaxModule = 0.4;

            // Zona de silêncio de 10 módulos de cada lado, quando houver espaço.
            var module = Math.Min(MaxModule, maxWidthMm / (barcode.Modules.Length + 20));
            if (module < MinModule)
            {
                if (barcode.Modules.Length * MinModule > maxWidthMm)
                {
                    return 0;
                }

                module = MinModule;
            }
            var width = barcode.Modules.Length * module;
            var start = xMm + Math.Max(0, (maxWidthMm - width) / 2);
            var run = 0;
            for (var i = 0; i <= barcode.Modules.Length; i++)
            {
                if (i < barcode.Modules.Length && barcode.Modules[i])
                {
                    run++;
                    continue;
                }

                if (run > 0)
                {
                    FillRect(start + ((i - run) * module), yMm, run * module, heightMm);
                    run = 0;
                }
            }

            return width;
        }

        private static string X(double mm) => N(mm * PointsPerMm);

        private string Y(double mmFromTop) => N((_page.HeightMm - mmFromTop) * PointsPerMm);

        private static string Escape(string text)
        {
            var sb = new StringBuilder(text.Length);
            foreach (var ch in text)
            {
                // Caracteres do Windows-1252 fora do Latin-1 (WinAnsiEncoding): travessões, aspas curvas, reticências, sinal de menos.
                var c = ch switch
                {
                    '−' => '-',
                    '–' => (char)0x96,
                    '—' => (char)0x97,
                    '‘' => (char)0x91,
                    '’' => (char)0x92,
                    '“' => (char)0x93,
                    '”' => (char)0x94,
                    '•' => (char)0x95,
                    '…' => (char)0x85,
                    '€' => (char)0x80,
                    _ => ch,
                };
                if (c > 255 || (char.IsControl(c) && c is < (char)0x80 or > (char)0x9F))
                {
                    c = '?';
                }

                if (c is '(' or ')' or '\\')
                {
                    sb.Append('\\');
                }

                sb.Append(c);
            }

            return sb.ToString();
        }
    }
}
