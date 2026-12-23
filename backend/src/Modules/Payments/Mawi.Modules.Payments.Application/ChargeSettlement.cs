using Microsoft.Extensions.Logging;
using Mawi.Application.Abstractions;
using Mawi.Application.Messaging;
using Mawi.Modules.Payments.Domain;
using Mawi.Modules.Sales.Contracts;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.Time;

namespace Mawi.Modules.Payments.Application;

/// <summary>
/// Único caminho que muda a situação de uma cobrança (SPEC-PAY-001 §6.2): webhook, reconciliação e vencimento passam
/// por aqui. A confirmação trava a cobrança no banco, então avisos simultâneos nunca pagam duas vezes (CA-PAY-10).
/// </summary>
public sealed class ChargeSettlement(
    IChargeRepository charges,
    IPaymentGatewayResolver gateways,
    IOrderPayments orders,
    IClock clock,
    ILogger<ChargeSettlement> logger)
{
    /// <summary>
    /// Consulta o PSP e aplica o resultado. Uma cobrança só é encerrada depois da consulta (RN-PAY-13):
    /// quando venceu, ou antes disso com <paramref name="forceClose"/> (pedido expirado, troca de forma).
    /// </summary>
    public async Task<Result<ChargeStatus>> SyncAsync(Guid chargeId, bool forceClose, CancellationToken cancellationToken)
    {
        var charge = await charges.GetAsync(chargeId, cancellationToken);
        if (charge is null)
        {
            return PaymentErrors.NotFound;
        }

        if (charge.Status == ChargeStatus.Paid)
        {
            return charge.Status;
        }

        var gateway = gateways.ForProvider(charge.Provider);
        if (gateway is null)
        {
            return PaymentErrors.ProviderUnavailable;
        }

        var query = await gateway.QueryAsync(charge, cancellationToken);
        if (query.IsFailure)
        {
            return query.Error;
        }

        if (query.Value.Status == ChargeStatus.Paid)
        {
            if (query.Value.Amount != charge.Amount)
            {
                // RN-PAY-09: divergência nunca confirma o pedido.
                logger.LogCritical("Cobrança {ChargeId}: valor no PSP ({ProviderAmount}) difere do cobrado ({Amount}).", charge.Id, query.Value.Amount, charge.Amount);
                return PaymentErrors.ProviderMismatch;
            }

            var confirmed = await ConfirmAsync(chargeId, null, cancellationToken);
            return confirmed.IsFailure ? confirmed.Error : ChargeStatus.Paid;
        }

        if (charge.Status != ChargeStatus.Pending)
        {
            return charge.Status;
        }

        var closedAtProvider = query.Value.Status is ChargeStatus.Canceled or ChargeStatus.Expired;
        if (!closedAtProvider && !forceClose && clock.UtcNow < charge.ExpiresAt)
        {
            return charge.Status;
        }

        if (!closedAtProvider)
        {
            var canceled = await gateway.CancelAsync(charge, cancellationToken);
            if (canceled.IsFailure)
            {
                // Pode ter sido paga neste instante: a próxima consulta decide.
                return canceled.Error;
            }
        }

        return await charges.WithLockAsync(chargeId, async locked =>
        {
            locked.Close();
            await charges.SaveChangesAsync(cancellationToken);
            return Result.Success(locked.Status);
        }, cancellationToken);
    }

    /// <summary>
    /// Confirma o pagamento uma única vez; true = acabou de ser confirmada. <paramref name="alongside"/> grava na mesma
    /// transação (ex.: o evento no inbox) e pode devolver false para indicar "já tratado".
    /// </summary>
    internal Task<Result<bool>> ConfirmAsync(Guid chargeId, Func<Charge, Task<bool>>? alongside, CancellationToken cancellationToken) =>
        charges.WithLockAsync(chargeId, async charge =>
        {
            if (alongside is not null && !await alongside(charge))
            {
                return Result.Success(false);
            }

            var confirmed = charge.ConfirmPaid(clock.UtcNow);
            if (confirmed.IsFailure)
            {
                return confirmed;
            }

            if (confirmed.Value)
            {
                // Pedido primeiro (idempotente pela referência = id da cobrança): se gravar a cobrança falhar, repetir é seguro.
                var registered = await orders.RegisterAsync(charge.OrderId, charge.Method, charge.Amount, charge.Id.ToString(), cancellationToken);
                if (registered.IsFailure)
                {
                    logger.LogCritical("Cobrança {ChargeId} paga, mas o pedido {OrderId} não aceitou o pagamento: {Error}.", charge.Id, charge.OrderId, registered.Error.Code);
                    return registered.Error;
                }
            }

            await charges.SaveChangesAsync(cancellationToken);
            return confirmed;
        }, cancellationToken);
}

/// <summary>Emite o Pix de um pedido: no máximo uma cobrança em aberto (RN-PAY-11), gravada antes de chamar o PSP (RN-PAY-10).</summary>
public sealed class PixIssuer(ITenantContext tenant, IClock clock, IChargeRepository charges, IPaymentGatewayResolver gateways, ChargeSettlement settlement)
{
    public static readonly TimeSpan Validity = TimeSpan.FromMinutes(30);

    public async Task<Result<Charge>> IssueAsync(Guid orderId, decimal amount, GatewayPayer payer, CancellationToken cancellationToken)
    {
        var gateway = await gateways.ForTenantAsync(cancellationToken);
        if (gateway is null)
        {
            return PaymentErrors.NotConnected;
        }

        var now = clock.UtcNow;
        Charge? charge = null;
        foreach (var open in await charges.ListPendingByOrderAsync(orderId, cancellationToken))
        {
            if (charge is null && open.Amount == amount && open.Provider == gateway.Name && open.ExpiresAt > now.AddMinutes(2))
            {
                charge = open;
                continue;
            }

            var closed = await settlement.SyncAsync(open.Id, forceClose: true, cancellationToken);
            if (closed.IsFailure)
            {
                return closed.Error;
            }

            if (closed.Value == ChargeStatus.Paid)
            {
                return PaymentErrors.NothingToCharge;
            }
        }

        if (charge is { PixCode: not null })
        {
            return charge;
        }

        if (charge is null)
        {
            var created = Charge.CreatePix(tenant.RequireTenantId(), orderId, amount, gateway.Name, now, Validity);
            if (created.IsFailure)
            {
                return created.Error;
            }

            charge = created.Value;
            if (!await charges.TryAddAsync(charge, cancellationToken))
            {
                return PaymentErrors.AlreadyIssuing;
            }
        }

        // Cobrança gravada sem código = a chamada anterior caiu no meio: repete com a mesma chave (o id da cobrança).
        var issued = await gateway.CreatePixAsync(charge, payer, cancellationToken);
        if (issued.IsFailure)
        {
            return issued.Error;
        }

        charge.Issued(issued.Value.ProviderChargeId, issued.Value.PixCode);
        await charges.SaveChangesAsync(cancellationToken);
        return charge;
    }
}

/// <summary>Reconciliação de cada empresa (RN-PAY-03): cobre webhook perdido e cobranças vencidas.</summary>
internal sealed class ReconcileChargesRoutine(IDispatcher dispatcher) : ITenantRoutine
{
    public string Name => "payments.reconcile";

    public TimeSpan Interval => TimeSpan.FromMinutes(10);

    public async Task RunAsync(CancellationToken cancellationToken) =>
        await dispatcher.Send(new ReconcilePendingChargesCommand(TimeSpan.FromMinutes(5)), cancellationToken);
}
