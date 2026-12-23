using Mawi.Application.Abstractions;
using Mawi.Application.Events;
using Mawi.Application.Messaging;
using Mawi.Modules.Payments.Contracts;
using Mawi.Modules.Payments.Domain;
using Mawi.Modules.Sales.Contracts;
using Mawi.SharedKernel.Results;

namespace Mawi.Modules.Payments.Application;

// ---------- Portas ----------

public sealed record GatewayPix(string ProviderChargeId, string PixCode);

/// <summary>Quem paga (o PSP exige e-mail; o documento é opcional no Pix).</summary>
public sealed record GatewayPayer(string? Name, string? Email = null, string? Document = null);

/// <summary>Situação da cobrança segundo o PSP, com o valor de fato pago.</summary>
public sealed record GatewayChargeState(ChargeStatus Status, decimal Amount);

/// <summary>PSP das vendas (ADR-001: Mercado Pago; o simulado é só para testes). Falha de rede volta como erro, nunca como "não pago".</summary>
public interface IPaymentGateway
{
    string Name { get; }

    /// <summary>PSP de testes: permite confirmar a cobrança por um botão (sem dinheiro de verdade).</summary>
    bool SupportsSimulation { get; }

    /// <summary>Repetir com a mesma cobrança devolve o mesmo Pix (chave de idempotência = id da cobrança).</summary>
    Task<Result<GatewayPix>> CreatePixAsync(Charge charge, GatewayPayer payer, CancellationToken cancellationToken);

    Task<Result<GatewayChargeState>> QueryAsync(Charge charge, CancellationToken cancellationToken);

    /// <summary>Cancela uma cobrança ainda não paga; falha se ela já foi paga.</summary>
    Task<Result> CancelAsync(Charge charge, CancellationToken cancellationToken);
}

/// <summary>Escolhe o PSP: o conectado pela empresa, ou o simulado fora de produção (RN-PAY-07).</summary>
public interface IPaymentGatewayResolver
{
    /// <summary>PSP para novas cobranças da empresa atual; null = nenhuma forma online disponível.</summary>
    Task<IPaymentGateway?> ForTenantAsync(CancellationToken cancellationToken);

    /// <summary>PSP que emitiu a cobrança.</summary>
    IPaymentGateway? ForProvider(string provider);
}

public interface IChargeRepository
{
    Task<Charge?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Charge>> ListPendingByOrderAsync(Guid orderId, CancellationToken cancellationToken);

    /// <summary>Executa com a cobrança travada (FOR UPDATE) e recarregada; confirma a transação só em caso de sucesso.</summary>
    Task<Result<T>> WithLockAsync<T>(Guid id, Func<Charge, Task<Result<T>>> work, CancellationToken cancellationToken);

    Task<IReadOnlyList<Charge>> FindPendingOlderThanAsync(DateTimeOffset threshold, CancellationToken cancellationToken);

    /// <summary>Empresa dona da cobrança (índice global): usado pelo webhook, antes de existir tenant no contexto.</summary>
    Task<Guid?> FindTenantAsync(Guid chargeId, CancellationToken cancellationToken);

    /// <summary>Grava a cobrança; false = outra requisição abriu uma para o mesmo pedido no mesmo instante.</summary>
    Task<bool> TryAddAsync(Charge charge, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

// ---------- DTOs ----------

public sealed record ChargeDto(Guid Id, Guid OrderId, string Method, decimal Amount, string Status, string Provider, bool CanSimulate, string? PixCode, DateTimeOffset ExpiresAt, DateTimeOffset? PaidAt);

internal static class ChargeMapping
{
    public static ChargeDto ToDto(Charge c, IPaymentGatewayResolver gateways) =>
        new(c.Id, c.OrderId, c.Method, c.Amount, c.Status.ToString(), c.Provider, gateways.ForProvider(c.Provider) is { SupportsSimulation: true }, c.PixCode, c.ExpiresAt, c.PaidAt);
}

// ---------- Casos de uso ----------

/// <summary>Cobra no Pix o que falta pagar do pedido. Reaproveita uma cobrança pendente do mesmo valor.</summary>
public sealed record CreatePixChargeCommand(Guid OrderId, string? PayerEmail = null) : ICommand<ChargeDto>;

internal sealed class CreatePixChargeHandler(PixIssuer issuer, IPaymentGatewayResolver gateways, IOrderPayments orders)
    : ICommandHandler<CreatePixChargeCommand, ChargeDto>
{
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

        var issued = await issuer.IssueAsync(order.OrderId, order.Balance, new GatewayPayer(order.CustomerName, r.PayerEmail), cancellationToken);
        return issued.IsFailure ? issued.Error : ChargeMapping.ToDto(issued.Value, gateways);
    }
}

public sealed record GetChargeQuery(Guid Id) : IQuery<ChargeDto>;

internal sealed class GetChargeHandler(IChargeRepository charges, IPaymentGatewayResolver gateways) : IQueryHandler<GetChargeQuery, ChargeDto>
{
    public async Task<Result<ChargeDto>> Handle(GetChargeQuery r, CancellationToken cancellationToken)
    {
        var charge = await charges.GetAsync(r.Id, cancellationToken);
        if (charge is null)
        {
            return PaymentErrors.NotFound;
        }

        // Só leitura: quem vence a cobrança é a reconciliação, depois de consultar o PSP (RN-PAY-13).
        return ChargeMapping.ToDto(charge, gateways);
    }
}

/// <summary>
/// Botão "simular pagamento" do PSP de testes. Com PSP real, a confirmação só vem de <see cref="ChargeSettlement"/>.
/// Idempotente: confirmar de novo não registra outro pagamento (CA-PAY-02).
/// </summary>
public sealed record ConfirmChargeCommand(Guid Id) : ICommand<ChargeDto>;

internal sealed class ConfirmChargeHandler(IChargeRepository charges, IPaymentGatewayResolver gateways, ChargeSettlement settlement)
    : ICommandHandler<ConfirmChargeCommand, ChargeDto>
{
    public async Task<Result<ChargeDto>> Handle(ConfirmChargeCommand r, CancellationToken cancellationToken)
    {
        var charge = await charges.GetAsync(r.Id, cancellationToken);
        if (charge is null)
        {
            return PaymentErrors.NotFound;
        }

        if (gateways.ForProvider(charge.Provider) is not { SupportsSimulation: true })
        {
            return PaymentErrors.SimulationDisabled;
        }

        var confirmed = await settlement.ConfirmAsync(r.Id, null, cancellationToken);
        return confirmed.IsFailure ? confirmed.Error : ChargeMapping.ToDto(charge, gateways);
    }
}

internal sealed class PublishPaymentConfirmed(IEventBus bus, ITenantContext tenant) : IDomainEventHandler<ChargePaid>
{
    public Task Handle(ChargePaid e, CancellationToken cancellationToken)
    {
        bus.Publish(new PaymentConfirmedIntegrationEvent(tenant.RequireTenantId(), e.ChargeId, e.OrderId, e.Method, e.Amount));
        return Task.CompletedTask;
    }
}
