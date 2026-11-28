using Orbe.Modules.Sales.Contracts;
using Orbe.Modules.Sales.Domain;

namespace Orbe.Modules.Sales.Application;

internal sealed class SalesFiscalQueries(IOrderRepository orders) : ISalesFiscalQueries
{
    public async Task<FiscalOrderSnapshot?> GetOrderAsync(Guid orderId, CancellationToken cancellationToken)
    {
        var o = await orders.GetAsync(orderId, cancellationToken);
        if (o is null || o.Number is null)
        {
            return null;
        }

        var freight = o.Fees.Where(f => f.Kind == FeeKind.Delivery && !o.CouponFreeShipping).Sum(f => f.Amount);
        var other = o.Fees.Where(f => f.Kind != FeeKind.Delivery).Sum(f => f.Amount);
        var lines = o.Lines.Select(l => new FiscalOrderLine(l.ItemId, l.VariantId, l.Name, l.Sku, l.Unit, l.Ncm, l.Quantity, l.UnitPrice, l.PromotionDiscount + l.AllocatedDiscount, l.Total)).ToList();
        var address = o.Delivery is { } d ? new FiscalOrderAddress(d.ZipCode, d.Street, d.Number, d.Complement, d.District, d.City, d.State) : null;
        return new FiscalOrderSnapshot(
            o.Id, o.Number, o.Channel.ToString(), o.Status.ToString(), o.EstablishmentId, o.CustomerId, o.CustomerName,
            o.Subtotal, o.PromotionDiscounts + o.DiscountAmount + o.CouponDiscount, freight, other, o.Total, lines,
            o.Payments.Select(p => p.Method.ToString()).Distinct().ToList(), address);
    }
}
