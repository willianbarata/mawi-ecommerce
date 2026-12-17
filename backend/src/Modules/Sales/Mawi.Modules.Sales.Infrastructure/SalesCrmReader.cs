using Microsoft.EntityFrameworkCore;
using Mawi.Modules.Sales.Application;
using Mawi.Modules.Sales.Domain;

namespace Mawi.Modules.Sales.Infrastructure;

internal sealed class SalesCrmReader(SalesDbContext db) : ISalesCrmReader
{
    public async Task<IReadOnlyList<Order>> ListPaidAsync(IReadOnlyCollection<Guid>? customerIds, DateTimeOffset? since, int take, CancellationToken cancellationToken)
    {
        var q = db.Orders.AsNoTracking().Where(o => o.CustomerId != null && o.PaymentStatus == PaymentStatus.Paid && o.Status != OrderStatus.Canceled);
        if (customerIds is not null)
        {
            var ids = customerIds.ToList();
            q = q.Where(o => ids.Contains(o.CustomerId!.Value));
        }

        if (since is { } from)
        {
            q = q.Where(o => (o.PlacedAt ?? o.CreatedOn) >= from);
        }

        return await q.OrderByDescending(o => o.PlacedAt ?? o.CreatedOn).Take(take).ToListAsync(cancellationToken);
    }
}
