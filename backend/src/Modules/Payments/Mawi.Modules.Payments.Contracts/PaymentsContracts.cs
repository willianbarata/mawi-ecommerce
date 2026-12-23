using Mawi.SharedKernel.Events;

namespace Mawi.Modules.Payments.Contracts;

public static class PaymentsModuleInfo
{
    public const string Code = "payments";
    public const string Schema = "payments";
}

public static class PaymentsPermissions
{
    /// <summary>Gerar cobrança de um pedido (quem vende).</summary>
    public const string ChargesWrite = "sales.orders.write";
    public const string ChargesRead = "sales.orders.read";
    public const string LinksWrite = "sales.orders.write";
    public const string LinksRead = "sales.orders.read";
    /// <summary>Formas aceitas e desconto do Pix mexem no preço cobrado: dono e gerente (SPEC-PAY-001).</summary>
    public const string ConfigsWrite = "payments.accounts.manage";
    public const string ConfigsRead = "sales.orders.read";

    /// <summary>Conectar ou desconectar a conta que recebe o dinheiro (dono e gerente).</summary>
    public const string AccountsManage = "payments.accounts.manage";
}

/// <summary>Pagamento confirmado pelo PSP (financeiro lança a entrada; notificações avisam o cliente).</summary>
public sealed record PaymentConfirmedIntegrationEvent(Guid TenantId, Guid ChargeId, Guid OrderId, string Method, decimal Amount) : IntegrationEvent(TenantId);

public sealed record CreateStorefrontPixChargeRequest(
    Guid OrderId,
    decimal Amount,
    string PayerName,
    string? PayerDocument,
    string? PayerEmail = null);

public sealed record StorefrontPixChargeResult(
    Guid ChargeId,
    string PixCode,
    string? QrCodeUrl,
    decimal Amount,
    DateTimeOffset ExpiresAt);

/// <summary>Formas online que a loja pode oferecer agora: exigem conta conectada e forma ligada (RN-PAY-07).</summary>
public sealed record StorefrontPaymentOptions(bool Pix, decimal PixDiscountPercent);

public interface IPaymentsStorefrontService
{
    Task<StorefrontPaymentOptions> GetOptionsAsync(CancellationToken cancellationToken);

    Task<SharedKernel.Results.Result<StorefrontPixChargeResult>> CreatePixChargeAsync(CreateStorefrontPixChargeRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Encerra as cobranças em aberto do pedido, consultando o PSP antes (RN-PAY-13). true = uma delas estava paga
    /// (o pedido vale); erro = não foi possível saber agora, tente depois e não cancele o pedido.
    /// </summary>
    Task<SharedKernel.Results.Result<bool>> CloseOrderChargesAsync(Guid orderId, CancellationToken cancellationToken);
}
