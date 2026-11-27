using System.Globalization;
using Orbe.Infrastructure.Documents;
using Orbe.Modules.Organization.Contracts;
using Orbe.Modules.Sales.Application;
using Orbe.Modules.Sales.Domain;

namespace Orbe.Modules.Sales.Infrastructure;

/// <summary>
/// Gerador de recibo / comprovante do pedido (térmico 80mm ou A4) sem dependências externas (ADR-009/docs 10 §12).
/// </summary>
internal sealed class OrderReceiptDocument : IOrderReceiptDocument
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public byte[] Render(Order order, CompanyProfile? company, string format = "thermal")
    {
        return string.Equals(format, "a4", StringComparison.OrdinalIgnoreCase)
            ? RenderA4(order, company)
            : RenderThermal(order, company);
    }

    private static byte[] RenderThermal(Order order, CompanyProfile? company)
    {
        const double Width = 80d;
        const double Left = 4d;
        const double Right = 76d;
        const double Center = 40d;

        // Estima altura com base no conteúdo
        var lineCount = order.Lines.Count;
        var paymentCount = Math.Max(1, order.Payments.Count);
        var height = Math.Max(160d, 85d + (lineCount * 7d) + (paymentCount * 5d) + 35d);

        var pdf = new SimplePdf();
        var page = pdf.AddPage(Width, height);
        var y = 8d;

        // Cabeçalho da Empresa
        var companyName = company?.Name ?? "ORBE COMMERCE";
        page.TextCentered(Center, y, SimplePdf.Fit(companyName, 70, 11, PdfFont.Bold), 11, PdfFont.Bold);
        y += 4.5;

        var docPhone = string.Join(" · ", new[]
        {
            company?.Document is { } d ? FormatDocument(d) : null,
            company?.Phone is { } p ? FormatPhone(p) : null
        }.Where(x => x is not null));

        if (!string.IsNullOrEmpty(docPhone))
        {
            page.TextCentered(Center, y, SimplePdf.Fit(docPhone, 72, 7), 7);
            y += 3.5;
        }

        if (company?.AddressLine is { } addr)
        {
            page.TextCentered(Center, y, SimplePdf.Fit(addr, 72, 6.5), 6.5);
            y += 3.5;
        }

        page.Line(Left, y, Right, y, 0.4);
        y += 4.5;

        // Identificação do Pedido
        page.TextCentered(Center, y, "COMPROVANTE DE PEDIDO / VENDA", 8, PdfFont.Bold);
        y += 4.5;
        page.Text(Left, y, $"PEDIDO #{order.Number ?? 0}", 9, PdfFont.Bold);
        page.TextRight(Right, y, order.CreatedOn.ToOffset(TimeSpan.FromHours(-3)).ToString("dd/MM/yyyy HH:mm"), 7.5);
        y += 3.8;

        page.Text(Left, y, $"Canal: {order.Channel}", 7);
        page.TextRight(Right, y, $"Atendimento: {order.ServiceType}", 7);
        y += 4;

        page.Line(Left, y, Right, y, 0.4);
        y += 4;

        // Cliente
        page.Text(Left, y, $"Cliente: {SimplePdf.Fit(order.CustomerName ?? "Consumidor Final", 45, 7.5, PdfFont.Bold)}", 7.5, PdfFont.Bold);
        if (order.CustomerPhone is { } ph)
        {
            page.TextRight(Right, y, FormatPhone(ph), 7);
        }
        y += 3.5;

        if (order.Delivery is { } deliv)
        {
            var delivText = $"Entrega: {deliv.Street}, {deliv.Number} - {deliv.District}, {deliv.City}/{deliv.State}";
            page.Text(Left, y, SimplePdf.Fit(delivText, 72, 6.5), 6.5);
            y += 3.5;
        }

        page.Line(Left, y, Right, y, 0.4);
        y += 4;

        // Itens
        page.Text(Left, y, "QTD x ITEM", 7.5, PdfFont.Bold);
        page.TextRight(Right, y, "TOTAL", 7.5, PdfFont.Bold);
        y += 3;
        page.Line(Left, y, Right, y, 0.2);
        y += 3.5;

        foreach (var l in order.Lines)
        {
            var lineDesc = $"{l.Quantity.ToString("0.###", PtBr)}x {l.Name}";
            page.Text(Left, y, SimplePdf.Fit(lineDesc, 50, 7.5), 7.5);
            page.TextRight(Right, y, Money(l.Total), 7.5);
            y += 3.8;

            if (l.UnitPrice != l.Total && l.Quantity != 1)
            {
                page.Text(Left + 3, y, $"Unit: {Money(l.UnitPrice)}", 6.5);
                y += 3;
            }
        }

        page.Line(Left, y, Right, y, 0.4);
        y += 4;

        // Totais
        page.Text(Left, y, "Subtotal", 7.5);
        page.TextRight(Right, y, Money(order.Subtotal), 7.5);
        y += 3.5;

        var discounts = order.DiscountAmount + order.PromotionDiscounts + order.CouponDiscount;
        if (discounts > 0)
        {
            page.Text(Left, y, "Descontos", 7.5);
            page.TextRight(Right, y, $"-{Money(discounts)}", 7.5);
            y += 3.5;
        }

        if (order.FeesTotal > 0)
        {
            page.Text(Left, y, "Entrega / Taxas", 7.5);
            page.TextRight(Right, y, $"+{Money(order.FeesTotal)}", 7.5);
            y += 3.5;
        }

        page.Text(Left, y, "TOTAL", 9, PdfFont.Bold);
        page.TextRight(Right, y, Money(order.Total), 9, PdfFont.Bold);
        y += 4.5;

        page.Line(Left, y, Right, y, 0.4);
        y += 4;

        // Pagamentos
        page.Text(Left, y, "PAGAMENTO", 7.5, PdfFont.Bold);
        page.TextRight(Right, y, order.PaymentStatus.ToString(), 7.5, PdfFont.Bold);
        y += 3.5;

        if (order.Payments.Count > 0)
        {
            foreach (var pay in order.Payments)
            {
                page.Text(Left, y, pay.Method.ToString(), 7);
                page.TextRight(Right, y, Money(pay.Amount), 7);
                y += 3.2;

                if (pay.Change > 0)
                {
                    page.Text(Left + 3, y, "Troco", 6.5);
                    page.TextRight(Right, y, Money(pay.Change), 6.5);
                    y += 3;
                }
            }
        }

        if (order.Balance > 0)
        {
            page.Text(Left, y, "Saldo a Pagar", 7.5, PdfFont.Bold);
            page.TextRight(Right, y, Money(order.Balance), 7.5, PdfFont.Bold);
            y += 4;
        }

        page.Line(Left, y, Right, y, 0.4);
        y += 5;

        // Código de barras (Code128) do número do pedido
        var barcodeVal = (order.Number ?? 0).ToString(CultureInfo.InvariantCulture);
        if (barcodeVal.Length > 0 && barcodeVal != "0")
        {
            var bc = Barcodes.Code128(barcodeVal);
            page.Barcode(bc, Left, y, Right - Left, 9);
            y += 11;
            page.TextCentered(Center, y, barcodeVal, 7);
            y += 4;
        }

        page.TextCentered(Center, y, "Obrigado pela preferência!", 7, PdfFont.Bold);
        return pdf.ToBytes();
    }

    private static byte[] RenderA4(Order order, CompanyProfile? company)
    {
        const double Left = 18;
        const double Right = 192;
        var pdf = new SimplePdf();
        var page = pdf.AddPage(210, 297);
        var y = 22d;

        // Cabeçalho da empresa
        page.Text(Left, y, company?.Name ?? "Comprovante de Venda", 16, PdfFont.Bold);
        page.TextRight(Right, y, $"PEDIDO Nº {order.Number ?? 0}", 12, PdfFont.Bold);
        y += 6;

        var contact = string.Join(" · ", new[]
        {
            company?.Document is { } d ? $"CNPJ {FormatDocument(d)}" : null,
            company?.Phone is { } p ? FormatPhone(p) : null,
            company?.Email
        }.Where(x => x is not null));

        if (contact.Length > 0)
        {
            page.Text(Left, y, SimplePdf.Fit(contact, 120, 8.5), 8.5);
        }

        page.TextRight(Right, y, $"Emitido em {order.CreatedOn.ToOffset(TimeSpan.FromHours(-3)):dd/MM/yyyy HH:mm}", 8.5);
        y += 4.5;

        if (company?.AddressLine is { } address)
        {
            page.Text(Left, y, SimplePdf.Fit(address, 130, 8.5), 8.5);
        }

        page.TextRight(Right, y, $"Canal: {order.Channel} · {order.ServiceType}", 8.5);
        y += 5;
        page.Line(Left, y, Right, y, 1);
        y += 8;

        // Cliente
        page.Text(Left, y, "Cliente", 8.5, PdfFont.Bold);
        y += 5;
        page.Text(Left, y, order.CustomerName ?? "Consumidor Final", 11);
        if (order.CustomerPhone is { } phone)
        {
            page.TextRight(Right, y, FormatPhone(phone), 10);
        }
        y += 5;

        if (order.Delivery is { } deliv)
        {
            var delivText = $"Entrega: {deliv.Street}, {deliv.Number} - {deliv.District}, {deliv.City}/{deliv.State} (CEP {deliv.ZipCode})";
            page.Text(Left, y, SimplePdf.Fit(delivText, 170, 8.5), 8.5);
            y += 5;
        }

        y += 5;

        // Itens
        const double QtyX = 120;
        const double PriceX = 155;
        page.Text(Left, y, "Item", 8.5, PdfFont.Bold);
        page.TextRight(QtyX, y, "Qtde", 8.5, PdfFont.Bold);
        page.TextRight(PriceX, y, "Unitário", 8.5, PdfFont.Bold);
        page.TextRight(Right, y, "Total", 8.5, PdfFont.Bold);
        y += 2;
        page.Line(Left, y, Right, y, 0.5);
        y += 5;

        foreach (var line in order.Lines)
        {
            if (y > 240)
            {
                page = pdf.AddPage(210, 297);
                y = 22;
            }

            page.Text(Left, y, SimplePdf.Fit(line.Name, QtyX - Left - 18, 9.5), 9.5);
            page.TextRight(QtyX, y, $"{line.Quantity.ToString("0.###", PtBr)} {line.Unit}", 9.5);
            page.TextRight(PriceX, y, Money(line.UnitPrice), 9.5);
            page.TextRight(Right, y, Money(line.Total), 9.5);
            y += 5;
        }

        y += 3;
        page.Line(Left, y, Right, y, 0.5);
        y += 6;

        // Totais
        const double TotalLabelX = 145;
        page.Text(TotalLabelX, y, "Subtotal", 9);
        page.TextRight(Right, y, Money(order.Subtotal), 9);
        y += 5;

        var disc = order.DiscountAmount + order.PromotionDiscounts + order.CouponDiscount;
        if (disc > 0)
        {
            page.Text(TotalLabelX, y, "Descontos", 9);
            page.TextRight(Right, y, $"-{Money(disc)}", 9);
            y += 5;
        }

        if (order.FeesTotal > 0)
        {
            page.Text(TotalLabelX, y, "Entrega / Taxas", 9);
            page.TextRight(Right, y, $"+{Money(order.FeesTotal)}", 9);
            y += 5;
        }

        page.Text(TotalLabelX, y, "Total", 11, PdfFont.Bold);
        page.TextRight(Right, y, Money(order.Total), 11, PdfFont.Bold);
        y += 8;

        // Pagamentos
        page.Line(Left, y, Right, y, 0.5);
        y += 5;
        page.Text(Left, y, "Pagamentos", 8.5, PdfFont.Bold);
        y += 5;

        if (order.Payments.Count > 0)
        {
            foreach (var pay in order.Payments)
            {
                page.Text(Left, y, $"• {pay.Method}: {Money(pay.Amount)}", 9);
                if (pay.Change > 0)
                {
                    page.Text(Left + 60, y, $"(Troco: {Money(pay.Change)})", 8.5);
                }
                y += 4.5;
            }
        }
        else
        {
            page.Text(Left, y, $"Status do Pagamento: {order.PaymentStatus}", 9);
            y += 4.5;
        }

        if (order.Balance > 0)
        {
            page.Text(Left, y, $"Saldo a Pagar: {Money(order.Balance)}", 9, PdfFont.Bold);
            y += 5;
        }

        // Código de barras no rodapé
        var barcodeVal = (order.Number ?? 0).ToString(CultureInfo.InvariantCulture);
        if (barcodeVal.Length > 0 && barcodeVal != "0")
        {
            var bc = Barcodes.Code128(barcodeVal);
            page.Barcode(bc, Left, 265, Right - Left, 12);
            page.TextCentered(105, 281, $"PEDIDO {barcodeVal}", 8);
        }

        page.Text(Left, 288, "Documento não fiscal emitido como comprovante de pedido.", 7.5);
        return pdf.ToBytes();
    }

    private static string Money(decimal value) => value.ToString("C", PtBr).Replace(' ', ' ');

    private static string FormatPhone(string phone)
    {
        var digits = new string(phone.Where(char.IsDigit).ToArray());
        if (digits.Length is 12 or 13 && digits.StartsWith("55", StringComparison.Ordinal))
        {
            digits = digits[2..];
        }

        return digits.Length switch
        {
            11 => $"({digits[..2]}) {digits[2..7]}-{digits[7..]}",
            10 => $"({digits[..2]}) {digits[2..6]}-{digits[6..]}",
            _ => phone,
        };
    }

    private static string FormatDocument(string d) =>
        d.Length == 14 ? $"{d[..2]}.{d[2..5]}.{d[5..8]}/{d[8..12]}-{d[12..]}" : d;
}
