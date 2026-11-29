using Orbe.Application.Abstractions;
using Orbe.Application.Messaging;
using Orbe.Application.Pagination;
using Orbe.Modules.Catalog.Contracts;
using Orbe.Modules.Customers.Contracts;
using Orbe.Modules.Finance.Contracts;
using Orbe.Modules.Sales.Contracts;
using Orbe.Modules.Sales.Domain;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.Time;

namespace Orbe.Modules.Sales.Application;

// ---------- Portas ----------

public sealed record OrderSearchFilter(string? Text, OrderStatus? Status, SalesChannel? Channel, PaymentStatus? PaymentStatus, Guid? CustomerId, DateTimeOffset? From, DateTimeOffset? To);

public interface IOrderRepository
{
    Task<Order?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<PagedResult<Order>> SearchAsync(OrderSearchFilter filter, PageRequest page, CancellationToken cancellationToken);

    void Add(Order order);

    /// <summary>Próximo número da unidade, travando o contador até o fim da transação (RN-SAL-05).</summary>
    Task<long> NextNumberAsync(Guid? establishmentId, CancellationToken cancellationToken);

    /// <summary>Executa em transação: o número só é consumido se o pedido for gravado.</summary>
    Task<Result<T>> InTransactionAsync<T>(Func<Task<Result<T>>> work, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

// ---------- DTOs ----------

public sealed record OrderLineDto(Guid Id, Guid ItemId, Guid? VariantId, string Name, string? Sku, string Unit, decimal Quantity, decimal UnitPrice, decimal Gross, decimal PromotionDiscount, decimal AllocatedDiscount, decimal Total, string? Notes, IReadOnlyList<OrderLineModifierDto>? Modifiers = null);

public sealed record OrderLineModifierDto(string Group, string Name, int Quantity);

public sealed record OrderFeeDto(string Kind, decimal Amount, string? Description);

public sealed record OrderPaymentDto(Guid Id, string Method, decimal Amount, decimal? Received, decimal Change, DateTimeOffset At, string? Reference);

public sealed record StatusChangeDto(string Status, DateTimeOffset At, Guid? UserId, string? Note);

public sealed record DeliveryDto(string ZipCode, string Street, string Number, string? Complement, string District, string City, string State, string? Reference);

public sealed record OrderDto(
    Guid Id,
    long? Number,
    string Channel,
    string ServiceType,
    string Status,
    string PaymentStatus,
    Guid? EstablishmentId,
    Guid? CustomerId,
    string? CustomerName,
    string? CustomerPhone,
    Guid? SellerId,
    decimal Subtotal,
    decimal PromotionDiscounts,
    decimal DiscountAmount,
    string? DiscountReason,
    string? CouponCode,
    decimal CouponDiscount,
    bool CouponFreeShipping,
    decimal FeesTotal,
    decimal Total,
    decimal Paid,
    decimal Balance,
    string? Notes,
    DeliveryDto? Delivery,
    DateTimeOffset? ScheduledFor,
    string? CancelReason,
    DateTimeOffset CreatedAt,
    DateTimeOffset? PlacedAt,
    DateTimeOffset? CompletedAt,
    IReadOnlyList<OrderLineDto> Lines,
    IReadOnlyList<OrderFeeDto> Fees,
    IReadOnlyList<OrderPaymentDto> Payments,
    IReadOnlyList<StatusChangeDto> History);

public sealed record OrderSummaryDto(Guid Id, long? Number, string Channel, string ServiceType, string Status, string PaymentStatus, string? CustomerName, int Items, decimal Total, decimal Balance, DateTimeOffset CreatedAt);

internal static class OrderMapping
{
    public static OrderDto ToDto(Order o) => new(
        o.Id, o.Number, o.Channel.ToString(), o.ServiceType.ToString(), o.Status.ToString(), o.PaymentStatus.ToString(), o.EstablishmentId,
        o.CustomerId, o.CustomerName, o.CustomerPhone, o.SellerId, o.Subtotal, o.PromotionDiscounts, o.DiscountAmount, o.DiscountReason, o.CouponCode, o.CouponDiscount, o.CouponFreeShipping, o.FeesTotal, o.Total, o.Paid, o.Balance,
        o.Notes, o.Delivery is { } d ? new DeliveryDto(d.ZipCode, d.Street, d.Number, d.Complement, d.District, d.City, d.State, d.Reference) : null,
        o.ScheduledFor, o.CancelReason, o.CreatedOn, o.PlacedAt, o.CompletedAt,
        o.Lines.Select(l => new OrderLineDto(l.Id, l.ItemId, l.VariantId, l.Name, l.Sku, l.Unit, l.Quantity, l.UnitPrice, l.Gross, l.PromotionDiscount, l.AllocatedDiscount, l.Total, l.Notes, l.Modifiers.Select(m => new OrderLineModifierDto(m.Group, m.Name, m.Quantity)).ToList())).ToList(),
        o.Fees.Select(f => new OrderFeeDto(f.Kind.ToString(), f.Amount, f.Description)).ToList(),
        o.Payments.Select(p => new OrderPaymentDto(p.Id, p.Method.ToString(), p.Amount, p.Received, p.Change, p.At, p.Reference)).ToList(),
        o.History.Select(h => new StatusChangeDto(h.Status.ToString(), h.At, h.UserId, h.Note)).ToList());

    public static OrderSummaryDto ToSummary(Order o) =>
        new(o.Id, o.Number, o.Channel.ToString(), o.ServiceType.ToString(), o.Status.ToString(), o.PaymentStatus.ToString(), o.CustomerName, o.Lines.Count, o.Total, o.Balance, o.CreatedOn);
}

// ---------- Criar / alterar rascunho ----------

public sealed record OrderLineRequest(Guid ItemId, Guid? VariantId, decimal Quantity, string? Notes = null);

public sealed record OrderFeeRequest(string Kind, decimal Amount, string? Description = null);

/// <summary>
/// Cria (Id nulo) ou substitui o conteúdo de um rascunho. Preços, nomes e NCM vêm do catálogo e do motor de preço
/// (tabela do cliente, promoções do canal) no momento — RN-SAL-01. <c>Place</c> = já sai do rascunho.
/// </summary>
public sealed record SaveOrderCommand(
    Guid? Id,
    string Channel,
    string ServiceType,
    IReadOnlyList<OrderLineRequest> Lines,
    Guid? CustomerId = null,
    string? CustomerName = null,
    string? CustomerPhone = null,
    IReadOnlyList<OrderFeeRequest>? Fees = null,
    decimal? DiscountAmount = null,
    decimal? DiscountPercent = null,
    string? DiscountReason = null,
    string? Notes = null,
    DeliveryDto? Delivery = null,
    DateTimeOffset? ScheduledFor = null,
    bool Place = false,
    string? CouponCode = null) : ICommand<OrderDto>;

internal sealed class SaveOrderHandler(
    ITenantContext tenant,
    ICurrentUser user,
    IClock clock,
    IOrderRepository repository,
    IPricingService pricing,
    ICatalogQueries catalog,
    ICustomerQueries customers,
    OrderStock stock,
    CouponService coupons) : ICommandHandler<SaveOrderCommand, OrderDto>
{
    public async Task<Result<OrderDto>> Handle(SaveOrderCommand r, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<SalesChannel>(r.Channel, true, out var channel) || !Enum.TryParse<ServiceType>(r.ServiceType, true, out var serviceType))
        {
            return Error.Validation("sales.invalid_channel", "Canal ou tipo de atendimento inválido.");
        }

        Order order;
        if (r.Id is { } id)
        {
            var found = await repository.GetAsync(id, cancellationToken);
            if (found is null)
            {
                return SalesErrors.NotFound;
            }

            order = found;
        }
        else
        {
            order = Order.Create(tenant.RequireTenantId(), channel, serviceType, tenant.EstablishmentId, user.UserId, clock.UtcNow);
            repository.Add(order);
        }

        if (!order.IsEditable)
        {
            return SalesErrors.NotEditable;
        }

        // Cliente: cadastrado (nome/telefone do cadastro) ou avulso (nome digitado no balcão/telefone).
        string? customerName = r.CustomerName;
        string? customerPhone = r.CustomerPhone;
        if (r.CustomerId is { } customerId)
        {
            var customer = await customers.GetAsync(customerId, cancellationToken);
            if (customer is null)
            {
                return Error.NotFound("sales.customer_not_found", "Cliente não encontrado.");
            }

            customerName ??= customer.Name;
            customerPhone ??= customer.Phone;
        }

        var steps = new List<Result>
        {
            order.SetCustomer(r.CustomerId, customerName, customerPhone),
            order.SetDetails(serviceType, r.Notes, r.Delivery is { } d ? new DeliveryInfo(d.ZipCode, d.Street, d.Number, d.Complement, d.District, d.City, d.State, d.Reference) : null, r.ScheduledFor),
        };

        var lines = r.Lines ?? [];
        var snapshots = (await catalog.GetForSaleAsync(lines.Select(l => (l.ItemId, l.VariantId)), cancellationToken))
            .ToDictionary(s => (s.ItemId, s.VariantId));
        if (lines.Any(l => !snapshots.ContainsKey((l.ItemId, l.VariantId))))
        {
            return SalesErrors.ItemUnavailable;
        }

        var quote = await pricing.QuoteAsync(
            new PriceRequest(lines.Select(l => new PriceRequestLine(l.ItemId, l.VariantId, l.Quantity)).ToList(), PricingChannel(channel), tenant.EstablishmentId, r.CustomerId, null, clock.UtcNow),
            cancellationToken);
        var priced = lines.Select((l, i) =>
        {
            var snap = snapshots[(l.ItemId, l.VariantId)];
            var q = i < quote.Lines.Count && quote.Lines[i].ItemId == l.ItemId && quote.Lines[i].VariantId == l.VariantId ? quote.Lines[i] : null;
            var kitComponents = snap.KitComponents?.Select(k => new OrderKitComponent(k.ItemId, k.Quantity));
            return new OrderLineDraft(l.ItemId, l.VariantId, q?.Name ?? snap.Name, snap.Sku, snap.Unit, snap.Ncm, snap.TrackStock, l.Quantity, q?.UnitPrice ?? snap.Price, q?.Discount ?? 0m, l.Notes, kitComponents);
        });

        steps.Add(order.ReplaceLines(priced));
        steps.Add(order.SetFees((r.Fees ?? []).Select(f => new OrderFee(Enum.TryParse<FeeKind>(f.Kind, true, out var k) ? k : FeeKind.Other, decimal.Round(f.Amount, 2), f.Description))));
        steps.Add(order.ApplyDiscount(r.DiscountAmount, r.DiscountPercent, r.DiscountReason, user.HasPermission(SalesPermissions.OrdersSupervise)));
        var failure = steps.FirstOrDefault(s => s.IsFailure);
        if (failure is not null)
        {
            return failure.Error;
        }

        // Cupom por último: vale sobre o valor dos itens já com promoções e desconto manual.
        CouponApplication? coupon = null;
        if (!string.IsNullOrWhiteSpace(r.CouponCode))
        {
            var evaluated = await coupons.EvaluateAsync(r.CouponCode, order.Subtotal - order.PromotionDiscounts - order.DiscountAmount, PricingChannel(channel), r.CustomerId, order.Id, cancellationToken);
            if (evaluated.IsFailure)
            {
                return evaluated.Error;
            }

            coupon = evaluated.Value;
        }

        var couponApplied = order.ApplyCoupon(coupon);
        if (couponApplied.IsFailure)
        {
            return couponApplied.Error;
        }

        if (!r.Place)
        {
            await repository.SaveChangesAsync(cancellationToken);
            return OrderMapping.ToDto(order);
        }

        var result = await repository.InTransactionAsync(async () =>
        {
            var consumed = await coupons.ConsumeAsync(order, cancellationToken);
            if (consumed.IsFailure)
            {
                return Result.Failure<OrderDto>(consumed.Error);
            }

            var placed = order.Place(await repository.NextNumberAsync(order.EstablishmentId, cancellationToken), clock.UtcNow, user.UserId);
            if (placed.IsFailure)
            {
                return Result.Failure<OrderDto>(placed.Error);
            }

            await repository.SaveChangesAsync(cancellationToken);
            return OrderMapping.ToDto(order);
        }, cancellationToken);

        if (result.IsSuccess)
        {
            await stock.ReserveAsync(order, cancellationToken);
        }

        return result;
    }

    /// <summary>Canal de preço (tabelas e promoções por canal — RN-CAT-02).</summary>
    internal static string? PricingChannel(SalesChannel channel) => channel switch
    {
        SalesChannel.Pos => SalesChannels.Pos,
        SalesChannel.Ecommerce or SalesChannel.Whatsapp => SalesChannels.Ecommerce,
        SalesChannel.Menu or SalesChannel.Table or SalesChannel.Delivery => SalesChannels.Menu,
        SalesChannel.Appointment => SalesChannels.Scheduling,
        _ => null,
    };
}

// ---------- Transições ----------

public sealed record PlaceOrderCommand(Guid Id) : ICommand<OrderDto>;

internal sealed class PlaceOrderHandler(IOrderRepository repository, IClock clock, ICurrentUser user, OrderStock stock, CouponService coupons) : ICommandHandler<PlaceOrderCommand, OrderDto>
{
    public async Task<Result<OrderDto>> Handle(PlaceOrderCommand request, CancellationToken cancellationToken)
    {
        var order = await repository.GetAsync(request.Id, cancellationToken);
        if (order is null)
        {
            return SalesErrors.NotFound;
        }

        var result = await repository.InTransactionAsync(async () =>
        {
            if (order.Status == OrderStatus.Draft)
            {
                var consumed = await coupons.ConsumeAsync(order, cancellationToken);
                if (consumed.IsFailure)
                {
                    return Result.Failure<OrderDto>(consumed.Error);
                }
            }

            var placed = order.Place(await repository.NextNumberAsync(order.EstablishmentId, cancellationToken), clock.UtcNow, user.UserId);
            if (placed.IsFailure)
            {
                return Result.Failure<OrderDto>(placed.Error);
            }

            await repository.SaveChangesAsync(cancellationToken);
            return OrderMapping.ToDto(order);
        }, cancellationToken);

        if (result.IsSuccess)
        {
            await stock.ReserveAsync(order, cancellationToken);
        }

        return result;
    }
}

public sealed record ChangeOrderStatusCommand(Guid Id, string Status, string? Note) : ICommand<OrderDto>;

internal sealed class ChangeOrderStatusHandler(IOrderRepository repository, IClock clock, ICurrentUser user, OrderStock stock) : ICommandHandler<ChangeOrderStatusCommand, OrderDto>
{
    public async Task<Result<OrderDto>> Handle(ChangeOrderStatusCommand r, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<OrderStatus>(r.Status, true, out var status))
        {
            return Error.Validation("sales.invalid_status", "Status inválido.");
        }

        var order = await repository.GetAsync(r.Id, cancellationToken);
        if (order is null)
        {
            return SalesErrors.NotFound;
        }

        var result = order.Advance(status, clock.UtcNow, user.UserId, r.Note);
        if (result.IsFailure)
        {
            return result.Error;
        }

        // Concluir baixa o estoque antes de gravar: sem saldo (local que não permite negativo), não conclui.
        if (status == OrderStatus.Completed)
        {
            var issued = await stock.IssueAsync(order, cancellationToken);
            if (issued.IsFailure)
            {
                return issued.Error;
            }
        }

        await repository.SaveChangesAsync(cancellationToken);
        return OrderMapping.ToDto(order);
    }
}

public sealed record CancelOrderCommand(Guid Id, string Reason) : ICommand<OrderDto>;

internal sealed class CancelOrderHandler(IOrderRepository repository, IClock clock, ICurrentUser user, OrderStock stock, IFinanceService? finance = null) : ICommandHandler<CancelOrderCommand, OrderDto>
{
    public async Task<Result<OrderDto>> Handle(CancelOrderCommand r, CancellationToken cancellationToken)
    {
        var order = await repository.GetAsync(r.Id, cancellationToken);
        if (order is null)
        {
            return SalesErrors.NotFound;
        }

        var wasPlaced = order.Number is not null;
        var result = order.Cancel(r.Reason, clock.UtcNow, user.UserId, user.HasPermission(SalesPermissions.OrdersSupervise));
        if (result.IsFailure)
        {
            return result.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        if (wasPlaced)
        {
            await stock.ReleaseAsync(order, cancellationToken);
        }

        await (finance?.CancelSaleAsync(order.Id, r.Reason, cancellationToken) ?? Task.CompletedTask);
        return OrderMapping.ToDto(order);
    }
}

public sealed record AddOrderPaymentCommand(Guid Id, string Method, decimal Amount, decimal? Received = null, string? Reference = null) : ICommand<OrderDto>;

internal sealed class AddOrderPaymentHandler(IOrderRepository repository, IStoreCreditRepository storeCredits, IClock clock, ICurrentUser user, IFinanceService? finance = null) : ICommandHandler<AddOrderPaymentCommand, OrderDto>
{
    public async Task<Result<OrderDto>> Handle(AddOrderPaymentCommand r, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<PaymentMethod>(r.Method, true, out var method))
        {
            return Error.Validation("sales.invalid_payment_method", "Forma de pagamento inválida.");
        }

        var order = await repository.GetAsync(r.Id, cancellationToken);
        if (order is null)
        {
            return SalesErrors.NotFound;
        }

        if (method == PaymentMethod.StoreCredit)
        {
            if (order.CustomerId is null)
            {
                return SalesErrors.StoreCreditNeedsCustomer;
            }

            var credit = await storeCredits.GetByCustomerIdForUpdateAsync(order.CustomerId.Value, cancellationToken);
            if (credit is null || credit.Balance < r.Amount)
            {
                return SalesErrors.InsufficientStoreCredit(credit?.Balance ?? 0m);
            }

            var debit = credit.Debit(r.Amount, order.Id, $"Pagamento do pedido #{order.Number}", clock.UtcNow);
            if (debit.IsFailure)
            {
                return debit.Error;
            }
        }

        var result = order.AddPayment(method, r.Amount, r.Received, r.Reference, clock.UtcNow, user.UserId);
        if (result.IsFailure)
        {
            return result.Error;
        }

        if (method == PaymentMethod.OnAccount)
        {
            await (finance?.RegisterSaleOnAccountAsync(order.Id, order.Number ?? 0, order.CustomerId, order.CustomerName, r.Amount, clock.UtcNow.AddDays(30), cancellationToken) ?? Task.CompletedTask);
        }
        else
        {
            await (finance?.RegisterSalePaymentAsync(order.Id, order.Number ?? 0, order.CustomerId, order.CustomerName, method.ToString(), r.Amount, clock.UtcNow, cancellationToken) ?? Task.CompletedTask);
        }

        await storeCredits.SaveChangesAsync(cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        return OrderMapping.ToDto(order);
    }
}

// ---------- Consultas ----------

public sealed record GetOrderQuery(Guid Id) : IQuery<OrderDto>;

internal sealed class GetOrderHandler(IOrderRepository repository) : IQueryHandler<GetOrderQuery, OrderDto>
{
    public async Task<Result<OrderDto>> Handle(GetOrderQuery request, CancellationToken cancellationToken) =>
        await repository.GetAsync(request.Id, cancellationToken) is { } o ? OrderMapping.ToDto(o) : SalesErrors.NotFound;
}

public sealed record SearchOrdersQuery(string? Q, string? Status, string? Channel, string? PaymentStatus, Guid? CustomerId, DateTimeOffset? From, DateTimeOffset? To, int Page = 1, int PageSize = 25)
    : IQuery<PagedResult<OrderSummaryDto>>;

internal sealed class SearchOrdersHandler(IOrderRepository repository) : IQueryHandler<SearchOrdersQuery, PagedResult<OrderSummaryDto>>
{
    public async Task<Result<PagedResult<OrderSummaryDto>>> Handle(SearchOrdersQuery r, CancellationToken cancellationToken)
    {
        var filter = new OrderSearchFilter(
            r.Q,
            Enum.TryParse<OrderStatus>(r.Status, true, out var s) ? s : null,
            Enum.TryParse<SalesChannel>(r.Channel, true, out var c) ? c : null,
            Enum.TryParse<PaymentStatus>(r.PaymentStatus, true, out var p) ? p : null,
            r.CustomerId,
            r.From,
            r.To);
        var page = await repository.SearchAsync(filter, new PageRequest(r.Page, r.PageSize), cancellationToken);
        return new PagedResult<OrderSummaryDto>(page.Items.Select(OrderMapping.ToSummary).ToList(), page.Page, page.PageSize, page.TotalCount);
    }
}

// ---------- Resumo para o painel ----------

/// <summary>Vendas do dia (fuso de Brasília), comparação com ontem, ticket médio e fila em aberto.</summary>
public sealed record SalesSummaryDto(decimal SalesToday, int OrdersToday, decimal AverageTicket, decimal SalesYesterday, int OpenOrders, decimal ToReceive);

public sealed record GetSalesSummaryQuery : IQuery<SalesSummaryDto>;

public interface ISalesSummaryReader
{
    /// <summary>Total e quantidade de pedidos não cancelados (fora rascunho) recebidos no intervalo.</summary>
    Task<(decimal Total, int Count)> SalesBetweenAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    Task<(int OpenOrders, decimal ToReceive)> OpenAsync(CancellationToken cancellationToken);
}

internal sealed class GetSalesSummaryHandler(ISalesSummaryReader reader, IClock clock) : IQueryHandler<GetSalesSummaryQuery, SalesSummaryDto>
{
    private static readonly TimeZoneInfo Brasilia = TimeZoneInfo.FindSystemTimeZoneById(OperatingSystem.IsWindows() ? "E. South America Standard Time" : "America/Sao_Paulo");

    public async Task<Result<SalesSummaryDto>> Handle(GetSalesSummaryQuery request, CancellationToken cancellationToken)
    {
        var local = TimeZoneInfo.ConvertTime(clock.UtcNow, Brasilia);
        var startOfToday = new DateTimeOffset(local.Date, Brasilia.GetUtcOffset(local.Date)).ToUniversalTime();
        var today = await reader.SalesBetweenAsync(startOfToday, startOfToday.AddDays(1), cancellationToken);
        var yesterday = await reader.SalesBetweenAsync(startOfToday.AddDays(-1), startOfToday, cancellationToken);
        var open = await reader.OpenAsync(cancellationToken);
        var average = today.Count == 0 ? 0 : decimal.Round(today.Total / today.Count, 2, MidpointRounding.AwayFromZero);
        return new SalesSummaryDto(today.Total, today.Count, average, yesterday.Total, open.OpenOrders, open.ToReceive);
    }
}
