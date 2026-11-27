using Orbe.Application.Abstractions;
using Orbe.Modules.Payments.Contracts;
using Orbe.Modules.Payments.Domain;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.Time;

namespace Orbe.Modules.Payments.Application;

public sealed class PaymentsStorefrontService(
    ITenantContext tenant,
    IClock clock,
    IChargeRepository charges,
    IPaymentGateway gateway) : IPaymentsStorefrontService
{
    private static readonly TimeSpan Validity = TimeSpan.FromMinutes(30);

    public async Task<Result<StorefrontPixChargeResult>> CreatePixChargeAsync(CreateStorefrontPixChargeRequest request, CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequireTenantId();
        var now = clock.UtcNow;

        if (await charges.FindPendingAsync(request.OrderId, request.Amount, now, cancellationToken) is { } pending)
        {
            return Result.Success(new StorefrontPixChargeResult(
                pending.Id,
                pending.PixCode ?? string.Empty,
                null,
                pending.Amount,
                pending.ExpiresAt));
        }

        var created = Charge.CreatePix(tenantId, request.OrderId, request.Amount, gateway.Name, now, Validity);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var charge = created.Value;
        var issued = await gateway.CreatePixAsync(charge, request.PayerName, cancellationToken);
        charge.Issued(issued.ProviderChargeId, issued.PixCode);
        charges.Add(charge);
        await charges.SaveChangesAsync(cancellationToken);

        return Result.Success(new StorefrontPixChargeResult(
            charge.Id,
            charge.PixCode ?? string.Empty,
            null,
            charge.Amount,
            charge.ExpiresAt));
    }
}
