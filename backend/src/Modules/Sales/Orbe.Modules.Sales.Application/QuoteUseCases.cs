using Orbe.Application.Abstractions;
using Orbe.Application.Messaging;
using Orbe.Application.Pagination;
using Orbe.Modules.Catalog.Contracts;
using Orbe.Modules.Customers.Contracts;
using Orbe.Modules.Organization.Contracts;
using Orbe.Modules.Sales.Domain;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.Time;

namespace Orbe.Modules.Sales.Application;

// ---------- Portas ----------

public interface IQuoteRepository
{
    Task<Quote?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<PagedResult<Quote>> SearchAsync(string? text, string? status, PageRequest page, CancellationToken cancellationToken);

    void Add(Quote quote);
}

/// <summary>PDF do orçamento (A4) para baixar ou mandar ao cliente.</summary>
public interface IQuoteDocument
{
    byte[] Render(Quote quote, CompanyProfile? company, DateOnly today);
}

// ---------- DTOs ----------

public sealed record QuoteLineDto(Guid ItemId, Guid? VariantId, string Name, string? Sku, string Unit, decimal Quantity, decimal UnitPrice, decimal PromotionDiscount, decimal Total, string? Notes);

public sealed record QuoteDto(
    Guid Id,
    long Number,
    string Status,
    bool Expired,
    Guid? CustomerId,
    string? CustomerName,
    string? CustomerPhone,
    DateOnly ValidUntil,
    decimal Subtotal,
    decimal PromotionDiscounts,
    decimal DiscountAmount,
    decimal DeliveryFee,
    decimal Total,
    string? Conditions,
    string? Notes,
    Guid? OrderId,
    DateTimeOffset CreatedAt,
    IReadOnlyList<QuoteLineDto> Lines);

public sealed record QuoteSummaryDto(Guid Id, long Number, string Status, bool Expired, string? CustomerName, DateOnly ValidUntil, decimal Total, DateTimeOffset CreatedAt);

internal static class QuoteMapping
{
    public static QuoteDto ToDto(Quote q, DateOnly today) => new(
        q.Id, q.Number, q.Status.ToString(), q.Status == QuoteStatus.Open && q.IsExpired(today), q.CustomerId, q.CustomerName, q.CustomerPhone, q.ValidUntil,
        q.Subtotal, q.PromotionDiscounts, q.DiscountAmount, q.DeliveryFee, q.Total, q.Conditions, q.Notes, q.OrderId, q.CreatedOn,
        q.Lines.Select(l => new QuoteLineDto(l.ItemId, l.VariantId, l.Name, l.Sku, l.Unit, l.Quantity, l.UnitPrice, l.PromotionDiscount, l.Total, l.Notes)).ToList());

    public static QuoteSummaryDto ToSummary(Quote q, DateOnly today) =>
        new(q.Id, q.Number, q.Status.ToString(), q.Status == QuoteStatus.Open && q.IsExpired(today), q.CustomerName, q.ValidUntil, q.Total, q.CreatedOn);
}

// ---------- Criar / alterar ----------

/// <summary>Itens precificados pelo motor (tabela do cliente + promoções) no momento; ficam congelados até a validade.</summary>
public sealed record SaveQuoteCommand(
    Guid? Id,
    IReadOnlyList<OrderLineRequest> Lines,
    DateOnly? ValidUntil = null,
    Guid? CustomerId = null,
    string? CustomerName = null,
    string? CustomerPhone = null,
    decimal? DiscountAmount = null,
    decimal? DeliveryFee = null,
    string? Conditions = null,
    string? Notes = null) : ICommand<QuoteDto>;

internal sealed class SaveQuoteHandler(
    ITenantContext tenant,
    IClock clock,
    IQuoteRepository quotes,
    IOrderRepository orders,
    IPricingService pricing,
    ICatalogQueries catalog,
    ICustomerQueries customers) : ICommandHandler<SaveQuoteCommand, QuoteDto>
{
    public const int DefaultValidityDays = 7;

    public async Task<Result<QuoteDto>> Handle(SaveQuoteCommand r, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        string? name = r.CustomerName;
        string? phone = r.CustomerPhone;
        if (r.CustomerId is { } customerId)
        {
            var customer = await customers.GetAsync(customerId, cancellationToken);
            if (customer is null)
            {
                return Error.NotFound("sales.customer_not_found", "Cliente não encontrado.");
            }

            name ??= customer.Name;
            phone ??= customer.Phone;
        }

        var lines = await PriceAsync(r.Lines ?? [], r.CustomerId, cancellationToken);
        if (lines.IsFailure)
        {
            return lines.Error;
        }

        return await orders.InTransactionAsync(async () =>
        {
            Quote quote;
            if (r.Id is { } id)
            {
                var found = await quotes.GetAsync(id, cancellationToken);
                if (found is null)
                {
                    return Result.Failure<QuoteDto>(SalesErrors.QuoteNotFound);
                }

                quote = found;
            }
            else
            {
                quote = Quote.Create(tenant.RequireTenantId(), await orders.NextNumberAsync(Quote.SequenceKey, cancellationToken), clock.UtcNow).Value;
                quotes.Add(quote);
            }

            var updated = quote.Update(r.CustomerId, name, phone, r.ValidUntil ?? today.AddDays(DefaultValidityDays), today, lines.Value, r.DiscountAmount ?? 0m, r.DeliveryFee ?? 0m, r.Conditions, r.Notes);
            if (updated.IsFailure)
            {
                return Result.Failure<QuoteDto>(updated.Error);
            }

            await orders.SaveChangesAsync(cancellationToken);
            return QuoteMapping.ToDto(quote, today);
        }, cancellationToken);
    }

    private async Task<Result<IReadOnlyList<QuoteLine>>> PriceAsync(IReadOnlyList<OrderLineRequest> lines, Guid? customerId, CancellationToken cancellationToken)
    {
        var snapshots = (await catalog.GetForSaleAsync(lines.Select(l => (l.ItemId, l.VariantId)), cancellationToken)).ToDictionary(s => (s.ItemId, s.VariantId));
        if (lines.Any(l => !snapshots.ContainsKey((l.ItemId, l.VariantId))))
        {
            return SalesErrors.ItemUnavailable;
        }

        var quote = await pricing.QuoteAsync(new PriceRequest(lines.Select(l => new PriceRequestLine(l.ItemId, l.VariantId, l.Quantity)).ToList(), null, tenant.EstablishmentId, customerId, null, clock.UtcNow), cancellationToken);
        IReadOnlyList<QuoteLine> priced = lines.Select((l, i) =>
        {
            var snap = snapshots[(l.ItemId, l.VariantId)];
            var q = i < quote.Lines.Count && quote.Lines[i].ItemId == l.ItemId && quote.Lines[i].VariantId == l.VariantId ? quote.Lines[i] : null;
            return new QuoteLine(l.ItemId, l.VariantId, q?.Name ?? snap.Name, snap.Sku, snap.Unit, l.Quantity, q?.UnitPrice ?? snap.Price, q?.Discount ?? 0m, l.Notes);
        }).ToList();
        return Result.Success(priced);
    }
}

// ---------- Converter em pedido (CA-SAL-02) ----------

public sealed record ConvertQuoteCommand(Guid Id, string Channel = "Phone", string ServiceType = "Pickup") : ICommand<ConvertQuoteResult>;

/// <summary><c>Repriced</c> = orçamento vencido: o pedido saiu com os preços do dia (avisar o cliente).</summary>
public sealed record ConvertQuoteResult(OrderDto Order, bool Repriced, decimal QuotedTotal);

internal sealed class ConvertQuoteHandler(IQuoteRepository quotes, IClock clock, IDispatcher dispatcher, IOrderRepository orders, ITenantContext tenant, ICurrentUser user, ICatalogQueries catalog)
    : ICommandHandler<ConvertQuoteCommand, ConvertQuoteResult>
{
    public async Task<Result<ConvertQuoteResult>> Handle(ConvertQuoteCommand r, CancellationToken cancellationToken)
    {
        var quote = await quotes.GetAsync(r.Id, cancellationToken);
        if (quote is null)
        {
            return SalesErrors.QuoteNotFound;
        }

        if (quote.Status != QuoteStatus.Open)
        {
            return SalesErrors.QuoteClosed;
        }

        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        if (quote.IsExpired(today))
        {
            // Vencido: recalcula pelo motor de preço do dia (mesmo caminho de um pedido novo).
            var repriced = await dispatcher.Send(new SaveOrderCommand(
                null, r.Channel, r.ServiceType,
                quote.Lines.Select(l => new OrderLineRequest(l.ItemId, l.VariantId, l.Quantity, l.Notes)).ToList(),
                quote.CustomerId, quote.CustomerName, quote.CustomerPhone,
                quote.DeliveryFee > 0 ? [new OrderFeeRequest("Delivery", quote.DeliveryFee)] : [],
                Notes: $"Orçamento #{quote.Number} (vencido em {quote.ValidUntil:dd/MM/yyyy}: preços atualizados)"), cancellationToken);
            if (repriced.IsFailure)
            {
                return repriced.Error;
            }

            quote.MarkConverted(repriced.Value.Id);
            await orders.SaveChangesAsync(cancellationToken);
            return new ConvertQuoteResult(repriced.Value, true, quote.Total);
        }

        // Dentro da validade: o pedido mantém exatamente os preços e o desconto do orçamento.
        if (!Enum.TryParse<SalesChannel>(r.Channel, true, out var channel) || !Enum.TryParse<ServiceType>(r.ServiceType, true, out var serviceType))
        {
            return Error.Validation("sales.invalid_channel", "Canal ou tipo de atendimento inválido.");
        }

        var snapshots = (await catalog.GetForSaleAsync(quote.Lines.Select(l => (l.ItemId, l.VariantId)), cancellationToken)).ToDictionary(s => (s.ItemId, s.VariantId));
        var order = Order.Create(tenant.RequireTenantId(), channel, serviceType == ServiceType.Delivery ? ServiceType.Pickup : serviceType, tenant.EstablishmentId, user.UserId, clock.UtcNow);
        var steps = new[]
        {
            order.SetCustomer(quote.CustomerId, quote.CustomerName, quote.CustomerPhone),
            order.SetDetails(order.ServiceType, $"Orçamento #{quote.Number}" + (quote.Notes is null ? string.Empty : $" — {quote.Notes}"), null, null),
            order.ReplaceLines(quote.Lines.Select(l => new OrderLineDraft(l.ItemId, l.VariantId, l.Name, l.Sku, l.Unit, snapshots.GetValueOrDefault((l.ItemId, l.VariantId))?.Ncm, snapshots.GetValueOrDefault((l.ItemId, l.VariantId))?.TrackStock ?? false, l.Quantity, l.UnitPrice, l.PromotionDiscount, l.Notes, snapshots.GetValueOrDefault((l.ItemId, l.VariantId))?.KitComponents?.Select(k => new OrderKitComponent(k.ItemId, k.Quantity))))),
            order.SetFees(quote.DeliveryFee > 0 ? [new OrderFee(FeeKind.Delivery, quote.DeliveryFee, "Entrega (orçamento)")] : []),
            order.ApplyDiscount(quote.DiscountAmount, null, $"Orçamento #{quote.Number}", canExceedLimit: true),
        };
        if (steps.FirstOrDefault(s => s.IsFailure) is { } failure)
        {
            return failure.Error;
        }

        orders.Add(order);
        quote.MarkConverted(order.Id);
        await orders.SaveChangesAsync(cancellationToken);
        return new ConvertQuoteResult(OrderMapping.ToDto(order), false, quote.Total);
    }
}

public sealed record RejectQuoteCommand(Guid Id) : ICommand<QuoteDto>;

internal sealed class RejectQuoteHandler(IQuoteRepository quotes, IOrderRepository orders, IClock clock) : ICommandHandler<RejectQuoteCommand, QuoteDto>
{
    public async Task<Result<QuoteDto>> Handle(RejectQuoteCommand r, CancellationToken cancellationToken)
    {
        var quote = await quotes.GetAsync(r.Id, cancellationToken);
        if (quote is null)
        {
            return SalesErrors.QuoteNotFound;
        }

        var result = quote.Reject();
        if (result.IsFailure)
        {
            return result.Error;
        }

        await orders.SaveChangesAsync(cancellationToken);
        return QuoteMapping.ToDto(quote, DateOnly.FromDateTime(clock.UtcNow.UtcDateTime));
    }
}

// ---------- Consultas e PDF ----------

public sealed record GetQuoteQuery(Guid Id) : IQuery<QuoteDto>;

internal sealed class GetQuoteHandler(IQuoteRepository quotes, IClock clock) : IQueryHandler<GetQuoteQuery, QuoteDto>
{
    public async Task<Result<QuoteDto>> Handle(GetQuoteQuery r, CancellationToken cancellationToken) =>
        await quotes.GetAsync(r.Id, cancellationToken) is { } q ? QuoteMapping.ToDto(q, DateOnly.FromDateTime(clock.UtcNow.UtcDateTime)) : SalesErrors.QuoteNotFound;
}

public sealed record SearchQuotesQuery(string? Q, string? Status, int Page = 1, int PageSize = 25) : IQuery<PagedResult<QuoteSummaryDto>>;

internal sealed class SearchQuotesHandler(IQuoteRepository quotes, IClock clock) : IQueryHandler<SearchQuotesQuery, PagedResult<QuoteSummaryDto>>
{
    public async Task<Result<PagedResult<QuoteSummaryDto>>> Handle(SearchQuotesQuery r, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        var page = await quotes.SearchAsync(r.Q, r.Status, new PageRequest(r.Page, r.PageSize), cancellationToken);
        return new PagedResult<QuoteSummaryDto>(page.Items.Select(q => QuoteMapping.ToSummary(q, today)).ToList(), page.Page, page.PageSize, page.TotalCount);
    }
}

public sealed record QuotePdfQuery(Guid Id) : IQuery<QuotePdf>;

public sealed record QuotePdf(byte[] Content, string FileName);

internal sealed class QuotePdfHandler(IQuoteRepository quotes, IQuoteDocument document, IOrganizationQueries organization, ITenantContext tenant, IClock clock) : IQueryHandler<QuotePdfQuery, QuotePdf>
{
    public async Task<Result<QuotePdf>> Handle(QuotePdfQuery r, CancellationToken cancellationToken)
    {
        var quote = await quotes.GetAsync(r.Id, cancellationToken);
        if (quote is null)
        {
            return SalesErrors.QuoteNotFound;
        }

        var company = await organization.GetCompanyProfileAsync(tenant.EstablishmentId, cancellationToken);
        return new QuotePdf(document.Render(quote, company, DateOnly.FromDateTime(clock.UtcNow.UtcDateTime)), $"orcamento-{quote.Number}.pdf");
    }
}
