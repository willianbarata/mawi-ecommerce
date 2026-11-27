using System.Globalization;
using System.Text;
using Orbe.Application.Abstractions;
using Orbe.Application.Messaging;
using Orbe.Modules.Notifications.Contracts;
using Orbe.Modules.Organization.Contracts;
using Orbe.Modules.Sales.Contracts;
using Orbe.Modules.Sales.Domain;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.Time;

namespace Orbe.Modules.Sales.Application;

public interface IOrderReceiptDocument
{
    byte[] Render(Order order, CompanyProfile? company, string format = "thermal");
}

public sealed record OrderReceiptPdfQuery(Guid Id, string Format = "thermal") : IQuery<OrderReceiptPdf>;

public sealed record OrderReceiptPdf(byte[] Content, string FileName);

public sealed record SendOrderReceiptWhatsAppCommand(Guid OrderId, string? Phone = null) : ICommand<SendOrderWhatsAppResult>;

public sealed record SendOrderWhatsAppResult(Guid NotificationId, string Recipient, string Status);

public sealed record SendQuoteWhatsAppCommand(Guid QuoteId, string? Phone = null) : ICommand<SendQuoteWhatsAppResult>;

public sealed record SendQuoteWhatsAppResult(Guid NotificationId, string Recipient, string Status);

internal sealed class OrderReceiptPdfHandler(
    IOrderRepository orders,
    IOrderReceiptDocument document,
    IOrganizationQueries organization,
    ITenantContext tenant) : IQueryHandler<OrderReceiptPdfQuery, OrderReceiptPdf>
{
    public async Task<Result<OrderReceiptPdf>> Handle(OrderReceiptPdfQuery r, CancellationToken cancellationToken)
    {
        var order = await orders.GetAsync(r.Id, cancellationToken);
        if (order is null)
        {
            return SalesErrors.NotFound;
        }

        var company = await organization.GetCompanyProfileAsync(tenant.EstablishmentId, cancellationToken);
        var pdfBytes = document.Render(order, company, r.Format);
        var fileName = $"recibo-pedido-{order.Number ?? 0}.pdf";

        return new OrderReceiptPdf(pdfBytes, fileName);
    }
}

internal sealed class SendOrderReceiptWhatsAppHandler(
    IOrderRepository orders,
    INotificationsService notifications,
    IOrganizationQueries organization,
    ITenantContext tenant) : ICommandHandler<SendOrderReceiptWhatsAppCommand, SendOrderWhatsAppResult>
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public async Task<Result<SendOrderWhatsAppResult>> Handle(SendOrderReceiptWhatsAppCommand r, CancellationToken cancellationToken)
    {
        var order = await orders.GetAsync(r.OrderId, cancellationToken);
        if (order is null)
        {
            return SalesErrors.NotFound;
        }

        var phone = !string.IsNullOrWhiteSpace(r.Phone) ? r.Phone.Trim() : order.CustomerPhone;
        if (string.IsNullOrWhiteSpace(phone))
        {
            return Error.Validation("sales.customer_phone_required", "Telefone do destinatário não informado no pedido nem no envio.");
        }

        var company = await organization.GetCompanyProfileAsync(tenant.EstablishmentId, cancellationToken);
        var companyName = company?.Name ?? "Nossa Loja";

        var sb = new StringBuilder();
        sb.AppendLine($"*{companyName.ToUpperInvariant()}*");
        sb.AppendLine($"*COMPROVANTE DO PEDIDO #{order.Number ?? 0}*");
        sb.AppendLine();
        sb.AppendLine($"Olá, {order.CustomerName ?? "Cliente"}! Segue o resumo do seu pedido:");
        sb.AppendLine();

        sb.AppendLine("*Itens:*");
        foreach (var l in order.Lines)
        {
            sb.AppendLine($"• {l.Quantity.ToString("0.###", PtBr)}x {l.Name} - {l.Total.ToString("C", PtBr)}");
        }
        sb.AppendLine();

        sb.AppendLine($"*Subtotal:* {order.Subtotal.ToString("C", PtBr)}");
        if (order.DiscountAmount + order.PromotionDiscounts + order.CouponDiscount > 0)
        {
            var discountTotal = order.DiscountAmount + order.PromotionDiscounts + order.CouponDiscount;
            sb.AppendLine($"*Descontos:* -{discountTotal.ToString("C", PtBr)}");
        }
        if (order.FeesTotal > 0)
        {
            sb.AppendLine($"*Entrega / Taxas:* +{order.FeesTotal.ToString("C", PtBr)}");
        }
        sb.AppendLine($"*TOTAL DO PEDIDO:* {order.Total.ToString("C", PtBr)}");
        sb.AppendLine();

        if (order.Payments.Count > 0)
        {
            sb.AppendLine("*Pagamentos Realizados:*");
            foreach (var p in order.Payments)
            {
                var change = p.Change > 0 ? $" (Troco: {p.Change.ToString("C", PtBr)})" : string.Empty;
                sb.AppendLine($"• {p.Method}: {p.Amount.ToString("C", PtBr)}{change}");
            }
        }
        else
        {
            sb.AppendLine($"*Pagamento:* {order.PaymentStatus}");
        }

        if (order.Balance > 0)
        {
            sb.AppendLine($"*Saldo a Pagar:* {order.Balance.ToString("C", PtBr)}");
        }

        sb.AppendLine();
        sb.AppendLine("Agradecemos a sua preferência! Para qualquer dúvida, responda a esta mensagem.");

        var sendResult = await notifications.EnqueueAsync(new SendNotificationRequest(
            "WhatsApp",
            phone,
            $"Comprovante Pedido #{order.Number ?? 0}",
            sb.ToString().TrimEnd(),
            "Order",
            order.Id), cancellationToken);

        if (!sendResult.IsSuccess)
        {
            return sendResult.Error;
        }

        return new SendOrderWhatsAppResult(sendResult.Value, phone, "Queued");
    }
}

internal sealed class SendQuoteWhatsAppHandler(
    IQuoteRepository quotes,
    INotificationsService notifications,
    IOrganizationQueries organization,
    ITenantContext tenant) : ICommandHandler<SendQuoteWhatsAppCommand, SendQuoteWhatsAppResult>
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public async Task<Result<SendQuoteWhatsAppResult>> Handle(SendQuoteWhatsAppCommand r, CancellationToken cancellationToken)
    {
        var quote = await quotes.GetAsync(r.QuoteId, cancellationToken);
        if (quote is null)
        {
            return SalesErrors.QuoteNotFound;
        }

        var phone = !string.IsNullOrWhiteSpace(r.Phone) ? r.Phone.Trim() : quote.CustomerPhone;
        if (string.IsNullOrWhiteSpace(phone))
        {
            return Error.Validation("sales.customer_phone_required", "Telefone do destinatário não informado no orçamento nem no envio.");
        }

        var company = await organization.GetCompanyProfileAsync(tenant.EstablishmentId, cancellationToken);
        var companyName = company?.Name ?? "Nossa Loja";

        var sb = new StringBuilder();
        sb.AppendLine($"*{companyName.ToUpperInvariant()}*");
        sb.AppendLine($"*ORÇAMENTO Nº {quote.Number}*");
        sb.AppendLine($"Válido até {quote.ValidUntil:dd/MM/yyyy}");
        sb.AppendLine();
        sb.AppendLine($"Olá, {quote.CustomerName ?? "Cliente"}! Segue a sua cotação:");
        sb.AppendLine();

        sb.AppendLine("*Itens:*");
        foreach (var l in quote.Lines)
        {
            sb.AppendLine($"• {l.Quantity.ToString("0.###", PtBr)}x {l.Name} - {l.Total.ToString("C", PtBr)}");
        }
        sb.AppendLine();

        sb.AppendLine($"*Subtotal:* {quote.Subtotal.ToString("C", PtBr)}");
        if (quote.DiscountAmount + quote.PromotionDiscounts > 0)
        {
            var discountTotal = quote.DiscountAmount + quote.PromotionDiscounts;
            sb.AppendLine($"*Descontos:* -{discountTotal.ToString("C", PtBr)}");
        }
        if (quote.DeliveryFee > 0)
        {
            sb.AppendLine($"*Entrega:* +{quote.DeliveryFee.ToString("C", PtBr)}");
        }
        sb.AppendLine($"*TOTAL:* {quote.Total.ToString("C", PtBr)}");
        sb.AppendLine();

        if (!string.IsNullOrWhiteSpace(quote.Conditions))
        {
            sb.AppendLine($"*Condições:* {quote.Conditions}");
        }

        sb.AppendLine("Ficamos à disposição para fechamento do pedido!");

        var sendResult = await notifications.EnqueueAsync(new SendNotificationRequest(
            "WhatsApp",
            phone,
            $"Orçamento #{quote.Number}",
            sb.ToString().TrimEnd(),
            "Quote",
            quote.Id), cancellationToken);

        if (!sendResult.IsSuccess)
        {
            return sendResult.Error;
        }

        return new SendQuoteWhatsAppResult(sendResult.Value, phone, "Queued");
    }
}
