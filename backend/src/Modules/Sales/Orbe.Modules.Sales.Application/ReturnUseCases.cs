using Orbe.Application.Events;
using Orbe.Application.Abstractions;
using Orbe.Application.Messaging;
using Orbe.Application.Pagination;
using Orbe.Modules.Catalog.Contracts;
using Orbe.Modules.Inventory.Contracts;
using Orbe.Modules.Sales.Contracts;
using Orbe.Modules.Sales.Domain;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.Time;

namespace Orbe.Modules.Sales.Application;

// ---------- Portas ----------

public interface IReturnRepository
{
    Task<Return?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<PagedResult<Return>> SearchAsync(Guid? orderId, Guid? customerId, PageRequest page, CancellationToken cancellationToken);

    void Add(Return ret);

    Task<long> NextNumberAsync(CancellationToken cancellationToken);

    Task<List<Return>> ListByOrderAsync(Guid orderId, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public interface IStoreCreditRepository
{
    Task<CustomerStoreCredit?> GetByCustomerIdAsync(Guid customerId, CancellationToken cancellationToken);

    Task<CustomerStoreCredit?> GetByCustomerIdForUpdateAsync(Guid customerId, CancellationToken cancellationToken);

    void Add(CustomerStoreCredit credit);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

// ---------- DTOs ----------

public sealed record ReturnLineDto(
    Guid Id,
    Guid? OrderLineId,
    Guid ItemId,
    Guid? VariantId,
    string Name,
    string? Sku,
    decimal Quantity,
    decimal UnitPrice,
    decimal Total,
    string Destination);

public sealed record ReturnDto(
    Guid Id,
    long Number,
    Guid OrderId,
    Guid? ExchangeOrderId,
    Guid? CustomerId,
    string? CustomerName,
    string Status,
    string RefundMethod,
    decimal Total,
    string Reason,
    DateTimeOffset CreatedOn,
    DateTimeOffset? CompletedAt,
    IReadOnlyList<ReturnLineDto> Lines);

public sealed record ReturnSummaryDto(
    Guid Id,
    long Number,
    Guid OrderId,
    Guid? ExchangeOrderId,
    string? CustomerName,
    decimal Total,
    string Status,
    string RefundMethod,
    DateTimeOffset CreatedOn);

public sealed record StoreCreditTransactionDto(
    Guid Id,
    decimal Amount,
    decimal BalanceAfter,
    string Kind,
    Guid? ReferenceId,
    string? Description,
    DateTimeOffset CreatedAt);

public sealed record CustomerStoreCreditDto(
    Guid CustomerId,
    decimal Balance,
    IReadOnlyList<StoreCreditTransactionDto> Transactions);

public sealed record ExchangeResultDto(
    ReturnDto Return,
    OrderDto NewOrder);

internal static class ReturnMapping
{
    public static ReturnDto ToDto(Return r) => new(
        r.Id,
        r.Number,
        r.OrderId,
        r.ExchangeOrderId,
        r.CustomerId,
        r.CustomerName,
        r.Status.ToString(),
        r.RefundMethod.ToString(),
        r.Total,
        r.Reason,
        r.CreatedOn,
        r.CompletedAt,
        r.Lines.Select(l => new ReturnLineDto(
            l.Id,
            l.OrderLineId,
            l.ItemId,
            l.VariantId,
            l.Name,
            l.Sku,
            l.Quantity,
            l.UnitPrice,
            l.Total,
            l.Destination.ToString())).ToList());

    public static ReturnSummaryDto ToSummary(Return r) => new(
        r.Id,
        r.Number,
        r.OrderId,
        r.ExchangeOrderId,
        r.CustomerName,
        r.Total,
        r.Status.ToString(),
        r.RefundMethod.ToString(),
        r.CreatedOn);
}

// ---------- Comandos e Queries ----------

public sealed record CreateReturnLineRequest(
    Guid? OrderLineId,
    Guid ItemId,
    Guid? VariantId,
    decimal Quantity,
    string Destination = "Restock");

public sealed record CreateReturnCommand(
    Guid OrderId,
    string Reason,
    string RefundMethod,
    IReadOnlyList<CreateReturnLineRequest> Lines) : ICommand<ReturnDto>;

public sealed record CreateExchangeCommand(
    Guid OriginalOrderId,
    string Reason,
    IReadOnlyList<CreateReturnLineRequest> ReturnedLines,
    IReadOnlyList<OrderLineRequest> NewLines,
    string? RefundMethod = null) : ICommand<ExchangeResultDto>;

public sealed record GetReturnQuery(Guid Id) : IQuery<ReturnDto>;

public sealed record SearchReturnsQuery(
    Guid? OrderId,
    Guid? CustomerId,
    int Page = 1,
    int PageSize = 25) : IQuery<PagedResult<ReturnSummaryDto>>;

public sealed record GetCustomerStoreCreditQuery(Guid CustomerId) : IQuery<CustomerStoreCreditDto>;

// ---------- Handlers ----------

internal sealed class CreateReturnHandler(
    ITenantContext tenant,
    ICurrentUser user,
    IClock clock,
    IOrderRepository orderRepo,
    IReturnRepository returnRepo,
    IStoreCreditRepository storeCredits,
    IInventoryService inventory,
    IEventBus bus) : ICommandHandler<CreateReturnCommand, ReturnDto>
{
    public async Task<Result<ReturnDto>> Handle(CreateReturnCommand r, CancellationToken cancellationToken)
    {
        var order = await orderRepo.GetAsync(r.OrderId, cancellationToken);
        if (order is null)
        {
            return SalesErrors.NotFound;
        }

        if (order.Status is OrderStatus.Draft or OrderStatus.Canceled)
        {
            return SalesErrors.OrderNotEligibleForReturn;
        }

        if (!Enum.TryParse<RefundMethod>(r.RefundMethod, true, out var refundMethod))
        {
            return Error.Validation("sales.invalid_refund_method", "Forma de reembolso inválida.");
        }

        if (refundMethod == RefundMethod.StoreCredit && order.CustomerId is null)
        {
            return SalesErrors.StoreCreditNeedsCustomer;
        }

        if (r.Lines is null || r.Lines.Count == 0)
        {
            return SalesErrors.ReturnEmpty;
        }

        var priorReturns = await returnRepo.ListByOrderAsync(order.Id, cancellationToken);
        var returnedSoFar = priorReturns
            .SelectMany(pr => pr.Lines)
            .GroupBy(l => l.OrderLineId ?? Guid.Empty)
            .ToDictionary(g => g.Key, g => g.Sum(l => l.Quantity));

        var returnLines = new List<ReturnLine>();
        foreach (var reqLine in r.Lines)
        {
            var orderLine = reqLine.OrderLineId is { } olId
                ? order.Lines.FirstOrDefault(l => l.Id == olId)
                : order.Lines.FirstOrDefault(l => l.ItemId == reqLine.ItemId && l.VariantId == reqLine.VariantId);

            if (orderLine is null)
            {
                return SalesErrors.ReturnQuantityExceeded;
            }

            var priorQty = returnedSoFar.GetValueOrDefault(orderLine.Id, 0m);
            if (priorQty + reqLine.Quantity > orderLine.Quantity)
            {
                return SalesErrors.ReturnQuantityExceeded;
            }

            var dest = Enum.TryParse<ReturnDestination>(reqLine.Destination, true, out var d) ? d : ReturnDestination.Restock;
            var unitPrice = orderLine.Quantity > 0 ? decimal.Round(orderLine.Total / orderLine.Quantity, 4, MidpointRounding.AwayFromZero) : orderLine.UnitPrice;

            returnLines.Add(new ReturnLine(
                orderLine.Id,
                orderLine.ItemId,
                orderLine.VariantId,
                orderLine.Name,
                orderLine.Sku,
                reqLine.Quantity,
                unitPrice,
                dest,
                orderLine.TrackStock,
                orderLine.KitComponents));
        }

        var number = await returnRepo.NextNumberAsync(cancellationToken);
        var retResult = Return.Create(
            tenant.RequireTenantId(),
            number,
            order.Id,
            null,
            order.CustomerId,
            order.CustomerName,
            refundMethod,
            r.Reason,
            returnLines,
            clock.UtcNow,
            user.UserId);

        if (retResult.IsFailure)
        {
            return retResult.Error;
        }

        var ret = retResult.Value;

        // Estorno de estoque para itens com destino Restock
        var restockLines = new List<StockRequestLine>();
        foreach (var rl in ret.Lines.Where(l => l.Destination == ReturnDestination.Restock))
        {
            if (rl.KitComponents is { Count: > 0 } components)
            {
                // RN-CAT-06: Kit estorna estoque dos componentes
                foreach (var comp in components)
                {
                    restockLines.Add(new StockRequestLine(comp.ItemId, null, comp.Quantity * rl.Quantity));
                }
            }
            else if (rl.TrackStock)
            {
                restockLines.Add(new StockRequestLine(rl.ItemId, rl.VariantId, rl.Quantity));
            }
        }

        if (restockLines.Count > 0)
        {
            var grouped = restockLines.GroupBy(l => (l.ItemId, l.VariantId))
                .Select(g => new StockRequestLine(g.Key.ItemId, g.Key.VariantId, g.Sum(l => l.Quantity)))
                .ToList();
            await inventory.ReturnAsync(order.EstablishmentId, grouped, StockDocumentTypes.SaleReturn, ret.Id, cancellationToken);
        }

        // Se vale-troca, credita a conta do cliente
        if (refundMethod == RefundMethod.StoreCredit && order.CustomerId is { } customerId)
        {
            var credit = await storeCredits.GetByCustomerIdForUpdateAsync(customerId, cancellationToken);
            if (credit is null)
            {
                credit = new CustomerStoreCredit(tenant.RequireTenantId(), customerId);
                storeCredits.Add(credit);
            }

            credit.Credit(ret.Total, ret.Id, $"Crédito da devolução #{ret.Number} (pedido #{order.Number})", clock.UtcNow);
        }

        returnRepo.Add(ret);
        bus.Publish(new OrderReturnedIntegrationEvent(tenant.RequireTenantId(), order.Id, ret.Id, order.CustomerId, ret.Total, order.Total));
        await storeCredits.SaveChangesAsync(cancellationToken);
        await returnRepo.SaveChangesAsync(cancellationToken);

        return ReturnMapping.ToDto(ret);
    }
}

internal sealed class CreateExchangeHandler(
    ITenantContext tenant,
    ICurrentUser user,
    IClock clock,
    IOrderRepository orderRepo,
    IReturnRepository returnRepo,
    IStoreCreditRepository storeCredits,
    ICatalogQueries catalog,
    IPricingService pricing,
    OrderStock stock,
    IInventoryService inventory,
    IEventBus bus) : ICommandHandler<CreateExchangeCommand, ExchangeResultDto>
{
    public async Task<Result<ExchangeResultDto>> Handle(CreateExchangeCommand r, CancellationToken cancellationToken)
    {
        var originalOrder = await orderRepo.GetAsync(r.OriginalOrderId, cancellationToken);
        if (originalOrder is null)
        {
            return SalesErrors.NotFound;
        }

        if (originalOrder.Status is OrderStatus.Draft or OrderStatus.Canceled)
        {
            return SalesErrors.OrderNotEligibleForReturn;
        }

        if (r.ReturnedLines is null || r.ReturnedLines.Count == 0)
        {
            return SalesErrors.ReturnEmpty;
        }

        if (r.NewLines is null || r.NewLines.Count == 0)
        {
            return SalesErrors.Empty;
        }

        var priorReturns = await returnRepo.ListByOrderAsync(originalOrder.Id, cancellationToken);
        var returnedSoFar = priorReturns
            .SelectMany(pr => pr.Lines)
            .GroupBy(l => l.OrderLineId ?? Guid.Empty)
            .ToDictionary(g => g.Key, g => g.Sum(l => l.Quantity));

        var returnLines = new List<ReturnLine>();
        foreach (var reqLine in r.ReturnedLines)
        {
            var orderLine = reqLine.OrderLineId is { } olId
                ? originalOrder.Lines.FirstOrDefault(l => l.Id == olId)
                : originalOrder.Lines.FirstOrDefault(l => l.ItemId == reqLine.ItemId && l.VariantId == reqLine.VariantId);

            if (orderLine is null)
            {
                return SalesErrors.ReturnQuantityExceeded;
            }

            var priorQty = returnedSoFar.GetValueOrDefault(orderLine.Id, 0m);
            if (priorQty + reqLine.Quantity > orderLine.Quantity)
            {
                return SalesErrors.ReturnQuantityExceeded;
            }

            var dest = Enum.TryParse<ReturnDestination>(reqLine.Destination, true, out var d) ? d : ReturnDestination.Restock;
            var unitPrice = orderLine.Quantity > 0 ? decimal.Round(orderLine.Total / orderLine.Quantity, 4, MidpointRounding.AwayFromZero) : orderLine.UnitPrice;

            returnLines.Add(new ReturnLine(
                orderLine.Id,
                orderLine.ItemId,
                orderLine.VariantId,
                orderLine.Name,
                orderLine.Sku,
                reqLine.Quantity,
                unitPrice,
                dest,
                orderLine.TrackStock,
                orderLine.KitComponents));
        }

        var returnNumber = await returnRepo.NextNumberAsync(cancellationToken);
        var retResult = Return.Create(
            tenant.RequireTenantId(),
            returnNumber,
            originalOrder.Id,
            null,
            originalOrder.CustomerId,
            originalOrder.CustomerName,
            RefundMethod.StoreCredit,
            r.Reason,
            returnLines,
            clock.UtcNow,
            user.UserId);

        if (retResult.IsFailure)
        {
            return retResult.Error;
        }

        var ret = retResult.Value;

        // Estorno de estoque para os itens devolvidos com Restock
        var restockLines = new List<StockRequestLine>();
        foreach (var rl in ret.Lines.Where(l => l.Destination == ReturnDestination.Restock))
        {
            if (rl.KitComponents is { Count: > 0 } components)
            {
                foreach (var comp in components)
                {
                    restockLines.Add(new StockRequestLine(comp.ItemId, null, comp.Quantity * rl.Quantity));
                }
            }
            else if (rl.TrackStock)
            {
                restockLines.Add(new StockRequestLine(rl.ItemId, rl.VariantId, rl.Quantity));
            }
        }

        if (restockLines.Count > 0)
        {
            var grouped = restockLines.GroupBy(l => (l.ItemId, l.VariantId))
                .Select(g => new StockRequestLine(g.Key.ItemId, g.Key.VariantId, g.Sum(l => l.Quantity)))
                .ToList();
            await inventory.ReturnAsync(originalOrder.EstablishmentId, grouped, StockDocumentTypes.SaleReturn, ret.Id, cancellationToken);
        }

        // Credita vale-troca se cliente identificado
        CustomerStoreCredit? storeCredit = null;
        if (originalOrder.CustomerId is { } customerId)
        {
            storeCredit = await storeCredits.GetByCustomerIdForUpdateAsync(customerId, cancellationToken);
            if (storeCredit is null)
            {
                storeCredit = new CustomerStoreCredit(tenant.RequireTenantId(), customerId);
                storeCredits.Add(storeCredit);
            }

            storeCredit.Credit(ret.Total, ret.Id, $"Crédito da troca #{ret.Number} (pedido #{originalOrder.Number})", clock.UtcNow);
        }

        // Cria a nova venda (CA-SAL-03)
        var newOrder = Order.Create(
            tenant.RequireTenantId(),
            originalOrder.Channel,
            originalOrder.ServiceType,
            originalOrder.EstablishmentId,
            user.UserId,
            clock.UtcNow);

        newOrder.SetCustomer(originalOrder.CustomerId, originalOrder.CustomerName, originalOrder.CustomerPhone);
        newOrder.SetDetails(originalOrder.ServiceType, $"Troca referente ao pedido #{originalOrder.Number}", originalOrder.Delivery, null);

        var newLinesReq = r.NewLines;
        var snapshots = (await catalog.GetForSaleAsync(newLinesReq.Select(l => (l.ItemId, l.VariantId)), cancellationToken))
            .ToDictionary(s => (s.ItemId, s.VariantId));
        if (newLinesReq.Any(l => !snapshots.ContainsKey((l.ItemId, l.VariantId))))
        {
            return SalesErrors.ItemUnavailable;
        }

        var pricingChannel = SaveOrderHandler.PricingChannel(originalOrder.Channel);

        var quote = await pricing.QuoteAsync(
            new PriceRequest(newLinesReq.Select(l => new PriceRequestLine(l.ItemId, l.VariantId, l.Quantity)).ToList(), pricingChannel, originalOrder.EstablishmentId, originalOrder.CustomerId, null, clock.UtcNow),
            cancellationToken);

        var priced = newLinesReq.Select((l, i) =>
        {
            var snap = snapshots[(l.ItemId, l.VariantId)];
            var q = i < quote.Lines.Count && quote.Lines[i].ItemId == l.ItemId && quote.Lines[i].VariantId == l.VariantId ? quote.Lines[i] : null;
            IEnumerable<OrderKitComponent>? kitComponents = snap.KitComponents?.Select(k => new OrderKitComponent(k.ItemId, k.Quantity));
            return new OrderLineDraft(l.ItemId, l.VariantId, q?.Name ?? snap.Name, snap.Sku, snap.Unit, snap.Ncm, snap.TrackStock, l.Quantity, q?.UnitPrice ?? snap.Price, q?.Discount ?? 0m, l.Notes, kitComponents);
        });

        newOrder.ReplaceLines(priced);

        var nextOrderNumber = await orderRepo.NextNumberAsync(originalOrder.EstablishmentId, cancellationToken);
        var placeResult = newOrder.Place(nextOrderNumber, clock.UtcNow, user.UserId);
        if (placeResult.IsFailure)
        {
            return placeResult.Error;
        }

        await stock.ReserveAsync(newOrder, cancellationToken);

        // Vincula a devolução com a nova venda
        ret.LinkExchangeOrder(newOrder.Id);

        // Pagamento da nova venda com o crédito gerado pela devolução
        // Se valores forem iguais (CA-SAL-03), cobre 100% e não gera nova cobrança
        var creditAmount = Math.Min(newOrder.Total, ret.Total);
        if (creditAmount > 0)
        {
            if (storeCredit is not null)
            {
                storeCredit.Debit(creditAmount, newOrder.Id, $"Pagamento do pedido #{newOrder.Number} (troca)", clock.UtcNow);
            }

            newOrder.AddPayment(PaymentMethod.StoreCredit, creditAmount, null, $"Troca #{ret.Number}", clock.UtcNow, user.UserId);
        }

        orderRepo.Add(newOrder);
        returnRepo.Add(ret);
        bus.Publish(new OrderReturnedIntegrationEvent(tenant.RequireTenantId(), originalOrder.Id, ret.Id, originalOrder.CustomerId, ret.Total, originalOrder.Total));

        await storeCredits.SaveChangesAsync(cancellationToken);
        await orderRepo.SaveChangesAsync(cancellationToken);
        await returnRepo.SaveChangesAsync(cancellationToken);

        return new ExchangeResultDto(ReturnMapping.ToDto(ret), OrderMapping.ToDto(newOrder));
    }
}

internal sealed class GetReturnHandler(IReturnRepository repository) : IQueryHandler<GetReturnQuery, ReturnDto>
{
    public async Task<Result<ReturnDto>> Handle(GetReturnQuery r, CancellationToken cancellationToken) =>
        await repository.GetAsync(r.Id, cancellationToken) is { } ret ? ReturnMapping.ToDto(ret) : SalesErrors.ReturnNotFound;
}

internal sealed class SearchReturnsHandler(IReturnRepository repository) : IQueryHandler<SearchReturnsQuery, PagedResult<ReturnSummaryDto>>
{
    public async Task<Result<PagedResult<ReturnSummaryDto>>> Handle(SearchReturnsQuery r, CancellationToken cancellationToken)
    {
        var paged = await repository.SearchAsync(r.OrderId, r.CustomerId, new PageRequest(r.Page, r.PageSize), cancellationToken);
        return new PagedResult<ReturnSummaryDto>(paged.Items.Select(ReturnMapping.ToSummary).ToList(), paged.Page, paged.PageSize, paged.TotalCount);
    }
}

internal sealed class GetCustomerStoreCreditHandler(IStoreCreditRepository repository) : IQueryHandler<GetCustomerStoreCreditQuery, CustomerStoreCreditDto>
{
    public async Task<Result<CustomerStoreCreditDto>> Handle(GetCustomerStoreCreditQuery r, CancellationToken cancellationToken)
    {
        var credit = await repository.GetByCustomerIdAsync(r.CustomerId, cancellationToken);
        var balance = credit?.Balance ?? 0m;
        var txs = (credit?.Transactions ?? [])
            .Select(t => new StoreCreditTransactionDto(t.Id, t.Amount, t.BalanceAfter, t.Kind.ToString(), t.ReferenceId, t.Description, t.CreatedAt))
            .ToList();

        return new CustomerStoreCreditDto(r.CustomerId, balance, txs);
    }
}
