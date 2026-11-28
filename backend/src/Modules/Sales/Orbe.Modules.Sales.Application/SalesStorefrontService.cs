using Orbe.Application.Abstractions;
using Orbe.Application.Pagination;
using Orbe.Modules.Catalog.Contracts;
using Orbe.Modules.Sales.Contracts;
using Orbe.Modules.Sales.Domain;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.Time;

namespace Orbe.Modules.Sales.Application;

internal sealed class SalesStorefrontService(
    ITenantContext tenant,
    IClock clock,
    IOrderRepository repository,
    OrderStock stock,
    ICatalogQueries catalog,
    IPricingService pricing,
    CouponService coupons) : ISalesStorefrontService
{
    /// <summary>
    /// Pedido da loja virtual com as mesmas regras do pedido do painel: itens ativos, preço e promoções
    /// cotados aqui e cupom validado e consumido aqui. Nenhum valor vem do navegador do comprador.
    /// </summary>
    public async Task<Result<StorefrontOrderSummary>> CreateOrderAsync(CreateOrderFromStorefrontRequest r, CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequireTenantId();
        if (r.Lines.Count == 0 || r.Lines.Any(l => l.Quantity <= 0))
        {
            return SalesErrors.Empty;
        }

        // Cardápio digital (F5-BE-06) usa o canal "menu": preço/promoção/cupom do canal e retirada ou entrega.
        var isMenu = string.Equals(r.Channel, SalesChannels.Menu, StringComparison.OrdinalIgnoreCase);
        var channel = isMenu ? SalesChannel.Menu : SalesChannel.Ecommerce;
        var priceChannel = isMenu ? SalesChannels.Menu : SalesChannels.Ecommerce;
        var serviceType = string.Equals(r.ServiceType, "pickup", StringComparison.OrdinalIgnoreCase) ? ServiceType.Pickup : ServiceType.Delivery;
        var order = Order.Create(tenantId, channel, serviceType, tenant.EstablishmentId, null, clock.UtcNow);

        DeliveryInfo? delivery = null;
        if (!string.IsNullOrWhiteSpace(r.DeliveryAddressZipCode))
        {
            delivery = new DeliveryInfo(
                r.DeliveryAddressZipCode,
                r.DeliveryAddressStreet ?? string.Empty,
                r.DeliveryAddressNumber ?? string.Empty,
                r.DeliveryAddressComplement,
                r.DeliveryAddressDistrict ?? string.Empty,
                r.DeliveryAddressCity ?? string.Empty,
                r.DeliveryAddressState ?? string.Empty,
                null);
        }

        var snapshots = (await catalog.GetForSaleAsync(r.Lines.Select(l => (l.ItemId, l.VariantId)), cancellationToken))
            .DistinctBy(s => (s.ItemId, s.VariantId)).ToDictionary(s => (s.ItemId, s.VariantId));
        if (r.Lines.Any(l => !snapshots.ContainsKey((l.ItemId, l.VariantId))))
        {
            return SalesErrors.ItemUnavailable;
        }

        var quote = await pricing.QuoteAsync(
            new PriceRequest(r.Lines.Select(l => new PriceRequestLine(l.ItemId, l.VariantId, l.Quantity)).ToList(), priceChannel, tenant.EstablishmentId, r.CustomerId, null, clock.UtcNow),
            cancellationToken);
        var drafts = new List<OrderLineDraft>();
        for (var i = 0; i < r.Lines.Count; i++)
        {
            var l = r.Lines[i];
            var snap = snapshots[(l.ItemId, l.VariantId)];
            var q = i < quote.Lines.Count && quote.Lines[i].ItemId == l.ItemId && quote.Lines[i].VariantId == l.VariantId ? quote.Lines[i] : null;
            var kit = snap.KitComponents?.Select(k => new OrderKitComponent(k.ItemId, k.Quantity));

            // CA-FOOD-01/02: complementos validados e precificados de novo aqui com os preços atuais do catálogo.
            var modifiers = await catalog.PriceModifiersAsync(l.ItemId, l.VariantId, (l.Modifiers ?? []).Select(m => new ModifierChoice(m.GroupId, m.OptionId, m.Quantity)).ToList(), cancellationToken);
            if (modifiers.IsFailure)
            {
                return modifiers.Error;
            }

            var frozen = modifiers.Value.Choices.Select(c => new OrderLineModifier(c.GroupId, c.GroupName, c.OptionId, c.OptionName, c.Quantity)).ToList();
            drafts.Add(new OrderLineDraft(l.ItemId, l.VariantId, q?.Name ?? snap.Name, snap.Sku, snap.Unit, snap.Ncm, snap.TrackStock, l.Quantity, (q?.UnitPrice ?? snap.Price) + modifiers.Value.Extra, q?.Discount ?? 0m, l.Notes, kit, frozen));
        }

        var steps = new List<Result>
        {
            order.SetCustomer(r.CustomerId, r.CustomerName, r.CustomerPhone),
            order.SetDetails(serviceType, r.Notes, serviceType == ServiceType.Pickup ? null : delivery, r.ScheduledFor),
            order.ReplaceLines(drafts),
            order.SetFees(r.ShippingAmount > 0 ? [new OrderFee(FeeKind.Delivery, decimal.Round(r.ShippingAmount, 2), r.ShippingMethod ?? "Frete")] : []),
        };
        var failure = steps.FirstOrDefault(s => s.IsFailure);
        if (failure is not null)
        {
            return failure.Error;
        }

        if (!string.IsNullOrWhiteSpace(r.CouponCode))
        {
            var evaluated = await coupons.EvaluateAsync(r.CouponCode, order.Subtotal - order.PromotionDiscounts, priceChannel, r.CustomerId, order.Id, cancellationToken);
            if (evaluated.IsFailure)
            {
                return evaluated.Error;
            }

            var applied = order.ApplyCoupon(evaluated.Value);
            if (applied.IsFailure)
            {
                return applied.Error;
            }
        }

        repository.Add(order);
        var result = await repository.InTransactionAsync(async () =>
        {
            var consumed = await coupons.ConsumeAsync(order, cancellationToken);
            if (consumed.IsFailure)
            {
                return Result.Failure<StorefrontOrderSummary>(consumed.Error);
            }

            var placed = order.Place(await repository.NextNumberAsync(order.EstablishmentId, cancellationToken), clock.UtcNow, null);
            if (placed.IsFailure)
            {
                return Result.Failure<StorefrontOrderSummary>(placed.Error);
            }

            await repository.SaveChangesAsync(cancellationToken);
            return Result.Success(new StorefrontOrderSummary(order.Id, order.Number!.Value, order.Total, order.Status.ToString(), order.CreatedOn));
        }, cancellationToken);

        if (result.IsSuccess)
        {
            await stock.ReserveAsync(order, cancellationToken);
        }

        return result;
    }

    public Task<Result<StorefrontCouponResult>> EvaluateCouponAsync(string code, decimal itemsValue, Guid? customerId, CancellationToken cancellationToken) =>
        EvaluateCouponAsync(code, itemsValue, customerId, SalesChannels.Ecommerce, cancellationToken);

    public async Task<Result<StorefrontCouponResult>> EvaluateCouponAsync(string code, decimal itemsValue, Guid? customerId, string channel, CancellationToken cancellationToken)
    {
        var evaluated = await coupons.EvaluateAsync(code, itemsValue, channel, customerId, null, cancellationToken);
        if (evaluated.IsFailure)
        {
            return evaluated.Error;
        }

        var c = evaluated.Value;
        return new StorefrontCouponResult(c.Code, c.Discount, c.FreeShipping, c.Description);
    }

    public async Task<IReadOnlyList<StorefrontOrderSummary>> GetOrdersByCustomerAsync(Guid customerId, CancellationToken cancellationToken)
    {
        var searchFilter = new OrderSearchFilter(null, null, null, null, customerId, null, null);
        var page = await repository.SearchAsync(searchFilter, new PageRequest(1, 50), cancellationToken);

        return page.Items
            .Select(o => new StorefrontOrderSummary(o.Id, o.Number ?? 0, o.Total, o.Status.ToString(), o.CreatedOn))
            .ToList();
    }

    public async Task<Result> CancelOrderAsync(Guid orderId, string reason, CancellationToken cancellationToken)
    {
        var order = await repository.GetAsync(orderId, cancellationToken);
        if (order is null) return Result.Success();
        if (order.Status == OrderStatus.Canceled) return Result.Success();

        var wasPlaced = order.Number is not null;
        var cancelResult = order.Cancel(reason, clock.UtcNow, null, true);
        if (cancelResult.IsFailure) return cancelResult;

        await repository.SaveChangesAsync(cancellationToken);
        if (wasPlaced)
        {
            await stock.ReleaseAsync(order, cancellationToken);
        }

        return Result.Success();
    }

    public async Task<Result> AdvanceOrderAsync(Guid orderId, string status, string? note, CancellationToken cancellationToken)
    {
        var order = await repository.GetAsync(orderId, cancellationToken);
        if (order is null)
        {
            return SalesErrors.NotFound;
        }

        if (!Enum.TryParse<OrderStatus>(status, true, out var target))
        {
            return SalesErrors.InvalidTransition(order.Status, OrderStatus.Draft);
        }

        if (order.Status >= target)
        {
            return Result.Success();
        }

        var advanced = order.Advance(target, clock.UtcNow, null, note);
        if (advanced.IsFailure)
        {
            return advanced;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<bool> HasCustomerPurchasedItemAsync(Guid customerId, Guid itemId, CancellationToken cancellationToken)
    {
        var searchFilter = new OrderSearchFilter(null, null, null, null, customerId, null, null);
        var page = await repository.SearchAsync(searchFilter, new PageRequest(1, 100), cancellationToken);

        return page.Items.Any(o => o.Status != OrderStatus.Canceled && o.Lines.Any(l => l.ItemId == itemId));
    }
}
