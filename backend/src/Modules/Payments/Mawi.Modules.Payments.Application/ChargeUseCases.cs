using Mawi.Application.Abstractions;
using Mawi.Application.Events;
using Mawi.Application.Messaging;
using Mawi.Modules.Payments.Contracts;
using Mawi.Modules.Payments.Domain;
using Mawi.Modules.Sales.Contracts;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.Time;

namespace Mawi.Modules.Payments.Application;

// ---------- Portas ----------

public sealed record GatewayPix(string ProviderChargeId, string PixCode);

/// <summary>PSP (Asaas, Mercado Pago, Efí…). Escolha do MVP pendente (F0-PR-02): hoje só o simulado.</summary>
public interface IPaymentGateway
{
    string Name { get; }

    /// <summary>PSP de testes: permite confirmar a cobrança por um botão (sem dinheiro de verdade).</summary>
    bool SupportsSimulation { get; }

    Task<GatewayPix> CreatePixAsync(Charge charge, string? payerName, CancellationToken cancellationToken);

    Task<ChargeStatus> QueryChargeStatusAsync(Charge charge, CancellationToken cancellationToken);
}

public interface IChargeRepository
{
    Task<Charge?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<Charge?> FindPendingAsync(Guid orderId, decimal amount, DateTimeOffset now, CancellationToken cancellationToken);

    Task<IReadOnlyList<Charge>> FindPendingOlderThanAsync(DateTimeOffset threshold, CancellationToken cancellationToken);

    void Add(Charge charge);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

// ---------- DTOs ----------

public sealed record ChargeDto(Guid Id, Guid OrderId, string Method, decimal Amount, string Status, string Provider, bool CanSimulate, string? PixCode, DateTimeOffset ExpiresAt, DateTimeOffset? PaidAt);

internal static class ChargeMapping
{
    public static ChargeDto ToDto(Charge c, IPaymentGateway gateway) =>
        new(c.Id, c.OrderId, c.Method, c.Amount, c.Status.ToString(), c.Provider, gateway.SupportsSimulation && c.Provider == gateway.Name, c.PixCode, c.ExpiresAt, c.PaidAt);
}

// ---------- Casos de uso ----------

/// <summary>Cobra no Pix o que falta pagar do pedido. Reaproveita uma cobrança pendente do mesmo valor.</summary>
public sealed record CreatePixChargeCommand(Guid OrderId) : ICommand<ChargeDto>;

internal sealed class CreatePixChargeHandler(ITenantContext tenant, IClock clock, IChargeRepository charges, IPaymentGateway gateway, IOrderPayments orders)
    : ICommandHandler<CreatePixChargeCommand, ChargeDto>
{
    public static readonly TimeSpan Validity = TimeSpan.FromMinutes(30);

    public async Task<Result<ChargeDto>> Handle(CreatePixChargeCommand r, CancellationToken cancellationToken)
    {
        var order = await orders.GetBalanceAsync(r.OrderId, cancellationToken);
        if (order is null)
        {
            return Error.NotFound("payments.order_not_found", "Pedido não encontrado.");
        }

        if (order.Balance <= 0 || order.Status is "Canceled" or "Draft")
        {
            return PaymentErrors.NothingToCharge;
        }

        var now = clock.UtcNow;
        if (await charges.FindPendingAsync(order.OrderId, order.Balance, now, cancellationToken) is { } pending)
        {
            return ChargeMapping.ToDto(pending, gateway);
        }

        var created = Charge.CreatePix(tenant.RequireTenantId(), order.OrderId, order.Balance, gateway.Name, now, Validity);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var charge = created.Value;
        var issued = await gateway.CreatePixAsync(charge, order.CustomerName, cancellationToken);
        charge.Issued(issued.ProviderChargeId, issued.PixCode);
        charges.Add(charge);
        await charges.SaveChangesAsync(cancellationToken);
        return ChargeMapping.ToDto(charge, gateway);
    }
}

public sealed record GetChargeQuery(Guid Id) : IQuery<ChargeDto>;

internal sealed class GetChargeHandler(IChargeRepository charges, IPaymentGateway gateway, IClock clock) : IQueryHandler<GetChargeQuery, ChargeDto>
{
    public async Task<Result<ChargeDto>> Handle(GetChargeQuery r, CancellationToken cancellationToken)
    {
        var charge = await charges.GetAsync(r.Id, cancellationToken);
        if (charge is null)
        {
            return PaymentErrors.NotFound;
        }

        if (charge.ExpireIfDue(clock.UtcNow))
        {
            await charges.SaveChangesAsync(cancellationToken);
        }

        return ChargeMapping.ToDto(charge, gateway);
    }
}

/// <summary>
/// Confirmação vinda do PSP (webhook verificado, consulta de reconciliação ou, no PSP de testes, o botão "simular").
/// Idempotente: confirmar de novo não registra outro pagamento (CA-PAY-02).
/// </summary>
public sealed record ConfirmChargeCommand(Guid Id, bool Simulated) : ICommand<ChargeDto>;

internal sealed class ConfirmChargeHandler(IChargeRepository charges, IPaymentGateway gateway, IOrderPayments orders, IClock clock)
    : ICommandHandler<ConfirmChargeCommand, ChargeDto>
{
    public async Task<Result<ChargeDto>> Handle(ConfirmChargeCommand r, CancellationToken cancellationToken)
    {
        var charge = await charges.GetAsync(r.Id, cancellationToken);
        if (charge is null)
        {
            return PaymentErrors.NotFound;
        }

        if (r.Simulated && !(gateway.SupportsSimulation && charge.Provider == gateway.Name))
        {
            return PaymentErrors.SimulationDisabled;
        }

        var confirmed = charge.ConfirmPaid(clock.UtcNow);
        if (confirmed.IsFailure)
        {
            return confirmed.Error;
        }

        // Pedido primeiro (idempotente pela referência = id da cobrança): se gravar a cobrança falhar, repetir é seguro.
        var registered = await orders.RegisterAsync(charge.OrderId, charge.Method, charge.Amount, charge.Id.ToString(), cancellationToken);
        if (registered.IsFailure)
        {
            return registered.Error;
        }

        await charges.SaveChangesAsync(cancellationToken);
        return ChargeMapping.ToDto(charge, gateway);
    }
}

internal sealed class PublishPaymentConfirmed(IEventBus bus, ITenantContext tenant) : IDomainEventHandler<ChargePaid>
{
    public Task Handle(ChargePaid e, CancellationToken cancellationToken)
    {
        bus.Publish(new PaymentConfirmedIntegrationEvent(tenant.RequireTenantId(), e.ChargeId, e.OrderId, "Pix", e.Amount));
        return Task.CompletedTask;
    }
}
