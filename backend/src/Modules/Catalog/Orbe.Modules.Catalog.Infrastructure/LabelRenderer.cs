using System.Globalization;
using Orbe.Infrastructure.Documents;
using Orbe.Modules.Catalog.Application;

namespace Orbe.Modules.Catalog.Infrastructure;

/// <summary>Etiquetas em PDF vetorial (nítido em impressora térmica e laser), sem dependências externas.</summary>
internal sealed class LabelRenderer : ILabelRenderer
{
    // Pimaco 6180 / Avery 5160 em A4: 3 colunas × 10 linhas de 66,7 × 25,4 mm.
    private const double SheetLabelWidth = 66.7;
    private const double SheetLabelHeight = 25.4;
    private const double SheetTop = 12.7;
    private const double SheetLeft = 4.7;
    private const double SheetGap = 2.5;

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public byte[] Render(LabelLayout layout, IReadOnlyList<LabelData> labels, bool showPrice)
    {
        var pdf = new SimplePdf();
        switch (layout)
        {
            case LabelLayout.Thermal40x25:
                foreach (var label in labels)
                {
                    Thermal(pdf.AddPage(40, 25), label, showPrice);
                }

                break;
            case LabelLayout.Shelf60x40:
                foreach (var label in labels)
                {
                    Shelf(pdf.AddPage(60, 40), label, showPrice);
                }

                break;
            default:
                SimplePdf.PdfPage? page = null;
                for (var i = 0; i < labels.Count; i++)
                {
                    var slot = i % 30;
                    if (slot == 0)
                    {
                        page = pdf.AddPage(210, 297);
                    }

                    var x = SheetLeft + ((slot % 3) * (SheetLabelWidth + SheetGap));
                    var y = SheetTop + ((slot / 3) * SheetLabelHeight);
                    Sheet(page!, x, y, labels[i], showPrice);
                }

                break;
        }

        return pdf.ToBytes();
    }

    internal static string Money(decimal value) => value.ToString("C", PtBr).Replace(' ', ' ');

    private static string? PerUnit(string unit) => unit == "UN" ? null : $"/{unit.ToLowerInvariant()}";

    private static string Title(LabelData label) => label.VariantLabel is null ? label.Name : $"{label.Name} {label.VariantLabel}";

    /// <summary>Rolo térmico 40 × 25 mm: nome, código de barras e preço.</summary>
    private static void Thermal(SimplePdf.PdfPage page, LabelData label, bool showPrice)
    {
        const double Margin = 1.5;
        var width = page.WidthMm - (2 * Margin);
        var lines = SimplePdf.Wrap(Title(label), width, 6.5, 2, PdfFont.Bold);
        for (var i = 0; i < lines.Count; i++)
        {
            page.Text(Margin, 3.6 + (i * 2.6), lines[i], 6.5, PdfFont.Bold);
        }

        var drawn = Barcodes.Encode(label.Barcode) is { } code && page.Barcode(code, Margin, 7.6, width, 8) > 0;
        if (drawn)
        {
            page.TextCentered(page.WidthMm / 2, 18, label.Barcode!, 5);
        }

        if (showPrice)
        {
            var price = Money(label.Price) + (PerUnit(label.Unit) ?? string.Empty);
            page.TextCentered(page.WidthMm / 2, drawn ? 23.2 : 16, price, drawn ? 9 : 14, PdfFont.Bold);
        }
    }

    /// <summary>Gôndola 60 × 40 mm: preço em destaque, "de/por" e código de barras pequeno.</summary>
    private static void Shelf(SimplePdf.PdfPage page, LabelData label, bool showPrice)
    {
        const double Margin = 2.5;
        var width = page.WidthMm - (2 * Margin);
        var lines = SimplePdf.Wrap(label.Name, width, 10, 2, PdfFont.Bold);
        var y = 6.5;
        foreach (var line in lines)
        {
            page.Text(Margin, y, line, 10, PdfFont.Bold);
            y += 4.3;
        }

        if (label.VariantLabel is not null)
        {
            page.Text(Margin, y, SimplePdf.Fit(label.VariantLabel, width, 8), 8);
        }

        if (showPrice)
        {
            if (label.CompareAtPrice is { } before)
            {
                var text = $"de {Money(before)}";
                page.Text(Margin, 19.5, text, 8);
                page.Line(Margin + SimplePdf.TextWidth("de ", 8), 18.6, Margin + SimplePdf.TextWidth(text, 8), 18.6, 0.6);
                page.Text(Margin + SimplePdf.TextWidth(text, 8) + 1.5, 19.5, "por", 8);
            }

            var price = Money(label.Price);
            page.Text(Margin, 28.5, price, 22, PdfFont.Bold);
            if (PerUnit(label.Unit) is { } unit)
            {
                page.Text(Margin + SimplePdf.TextWidth(price, 22, PdfFont.Bold) + 1, 28.5, unit, 9);
            }
        }

        if (Barcodes.Encode(label.Barcode) is { } code && page.Barcode(code, Margin, 31, 32, 5.5) > 0)
        {
            page.Text(Margin, 38.6, label.Barcode!, 5);
        }

        if (label.Sku is not null && label.Sku != label.Barcode)
        {
            page.TextRight(page.WidthMm - Margin, 38.6, SimplePdf.Fit(label.Sku, 20, 6), 6);
        }
    }

    /// <summary>Etiqueta da folha A4 (66,7 × 25,4 mm): nome e preço em cima, código de barras embaixo.</summary>
    private static void Sheet(SimplePdf.PdfPage page, double x, double y, LabelData label, bool showPrice)
    {
        const double Pad = 3;
        var priceWidth = 0d;
        if (showPrice)
        {
            var price = Money(label.Price);
            priceWidth = SimplePdf.TextWidth(price, 11, PdfFont.Bold);
            page.TextRight(x + SheetLabelWidth - Pad, y + 6.5, price, 11, PdfFont.Bold);
            if (PerUnit(label.Unit) is { } unit)
            {
                page.TextRight(x + SheetLabelWidth - Pad, y + 10, unit, 6.5);
            }
        }

        var nameWidth = SheetLabelWidth - (2 * Pad) - (priceWidth > 0 ? priceWidth + 2 : 0);
        var lines = SimplePdf.Wrap(label.Name, nameWidth, 7.5, 2, PdfFont.Bold);
        for (var i = 0; i < lines.Count; i++)
        {
            page.Text(x + Pad, y + 5 + (i * 3), lines[i], 7.5, PdfFont.Bold);
        }

        if (label.VariantLabel is not null)
        {
            page.Text(x + Pad, y + 5 + (lines.Count * 3), SimplePdf.Fit(label.VariantLabel, nameWidth, 6.5), 6.5);
        }

        if (Barcodes.Encode(label.Barcode) is { } code && page.Barcode(code, x + Pad, y + 13, SheetLabelWidth - (2 * Pad), 7.5) > 0)
        {
            page.TextCentered(x + (SheetLabelWidth / 2), y + 23, label.Barcode!, 5.5);
        }
    }
}
