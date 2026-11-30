using Microsoft.EntityFrameworkCore;
using Orbe.Application.Abstractions;
using Orbe.Modules.Platform.Domain.Tenants;
using Orbe.Modules.Platform.Infrastructure.Persistence;

namespace Orbe.Modules.Platform.Infrastructure;

/// <summary>Empresas em teste, ativas ou com pagamento pendente recebem as rotinas (suspensas e canceladas não).</summary>
internal sealed class ActiveTenantDirectory(PlatformDbContext db) : IActiveTenantDirectory
{
    public async Task<IReadOnlyList<Guid>> ListActiveAsync(CancellationToken cancellationToken) =>
        await db.Tenants.AsNoTracking().Where(t => t.Status == TenantStatus.Trial || t.Status == TenantStatus.Active || t.Status == TenantStatus.PastDue)
            .Select(t => t.Id).ToListAsync(cancellationToken);
}
