using Mawi.Modules.Payments.Contracts;
using Mawi.Modules.Payments.Domain;
using Mawi.SharedKernel.Results;

namespace Mawi.Modules.Payments.Application;

public sealed class PaymentsStorefrontService(
    IChargeRepository charges, PixIssuer issuer, ChargeSettlement settlement, IPaymentGatewayResolver gateways, IPaymentChannelConfigRepository configs) : IPaymentsStorefrontService
{
    /// <summary>Canal da tela "Pagamentos" que vale para a loja virtual e o cardápio.</summary>
    private const string StorefrontChannel = "Storefront";

    public async Task<StorefrontPaymentOptions> GetOptionsAsync(CancellationToken cancellationToken)
    {
        // Sem configuração salva, o Pix vale sem desconto: os valores sugeridos na tela não contam (RN-PAY-15).
        var config = await configs.GetByChannelAsync(StorefrontChannel, cancellationToken);
        var pix = config is null or { IsActive: true, AllowPix: true } && await gateways.ForTenantAsync(cancellationToken) is not null;
        return new StorefrontPaymentOptions(pix, pix ? config?.PixDiscountPercent ?? 0m : 0m);
    }

    public async Task<Result<StorefrontPixChargeResult>> CreatePixChargeAsync(CreateStorefrontPixChargeRequest request, CancellationToken cancellationToken)
    {
        var issued = await issuer.IssueAsync(request.OrderId, request.Amount, new GatewayPayer(request.PayerName, request.PayerEmail, request.PayerDocument), cancellationToken);
        if (issued.IsFailure)
        {
            return issued.Error;
        }

        var charge = issued.Value;
        return new StorefrontPixChargeResult(charge.Id, charge.PixCode ?? string.Empty, null, charge.Amount, charge.ExpiresAt);
    }

    public async Task<Result<bool>> CloseOrderChargesAsync(Guid orderId, CancellationToken cancellationToken)
    {
        foreach (var charge in await charges.ListPendingByOrderAsync(orderId, cancellationToken))
        {
            var closed = await settlement.SyncAsync(charge.Id, forceClose: true, cancellationToken);
            if (closed.IsFailure)
            {
                return closed.Error;
            }

            if (closed.Value == ChargeStatus.Paid)
            {
                return true;
            }
        }

        return false;
    }
}
