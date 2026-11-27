using Orbe.Application.Abstractions;
using Orbe.Application.Pagination;
using Orbe.Modules.Sales.Contracts;
using Orbe.Modules.Sales.Domain;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.Time;

namespace Orbe.Modules.Sales.Application;

internal sealed class SalesStorefrontService(
    ITenantContext tenant,
    IClock clock,
    IOrderRepository repository,
    OrderStock stock) : ISalesStorefrontService
{
    public async Task<Result<StorefrontOrderSummary>> CreateOrderAsync(CreateOrderFromStorefrontRequest r, CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequireTenantId();
        var order = Order.Create(tenantId, SalesChannel.Ecommerce, ServiceType.Delivery, tenant.EstablishmentId, null, clock.UtcNow);

        repository.Add(order);

        order.SetCustomer(r.CustomerId, r.CustomerName, r.CustomerPhone);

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

        order.SetDetails(ServiceType.Delivery, r.Notes, delivery, null);

        var drafts = r.Lines.Select(l => new Domain.OrderLineDraft(
            l.ItemId,
            l.VariantId,
            l.Name,
            l.Sku,
            l.Unit,
            null,
            true,
            l.Quantity,
            l.UnitPrice,
            0m,
            null,
            null));

        var replaceResult = order.ReplaceLines(drafts);
        if (replaceResult.IsFailure)
        {
            return replaceResult.Error;
        }

        if (r.ShippingAmount > 0)
        {
            order.SetFees([new OrderFee(FeeKind.Delivery, decimal.Round(r.ShippingAmount, 2), r.ShippingMethod ?? "Frete")]);
        }

        if (!string.IsNullOrWhiteSpace(r.CouponCode) && r.CouponDiscount > 0)
        {
            order.ApplyCoupon(new CouponApplication(r.CouponCode, decimal.Round(r.CouponDiscount, 2), false, r.CouponCode));
        }

        var result = await repository.InTransactionAsync(async () =>
        {
            var nextNumber = await repository.NextNumberAsync(order.EstablishmentId, cancellationToken);
            var placed = order.Place(nextNumber, clock.UtcNow, null);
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

    public async Task<bool> HasCustomerPurchasedItemAsync(Guid customerId, Guid itemId, CancellationToken cancellationToken)
    {
        var searchFilter = new OrderSearchFilter(null, null, null, null, customerId, null, null);
        var page = await repository.SearchAsync(searchFilter, new PageRequest(1, 100), cancellationToken);

        return page.Items.Any(o => o.Status != OrderStatus.Canceled && o.Lines.Any(l => l.ItemId == itemId));
    }
}
