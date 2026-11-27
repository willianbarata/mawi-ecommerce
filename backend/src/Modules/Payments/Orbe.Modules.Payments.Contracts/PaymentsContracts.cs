using Orbe.SharedKernel.Events;

namespace Orbe.Modules.Payments.Contracts;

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
    public const string ConfigsWrite = "sales.orders.write";
    public const string ConfigsRead = "sales.orders.read";
}

/// <summary>Pagamento confirmado pelo PSP (financeiro lança a entrada; notificações avisam o cliente).</summary>
public sealed record PaymentConfirmedIntegrationEvent(Guid TenantId, Guid ChargeId, Guid OrderId, string Method, decimal Amount) : IntegrationEvent(TenantId);
