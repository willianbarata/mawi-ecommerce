using Mawi.Application.Abstractions;
using Mawi.Application.Events;
using Mawi.Application.Messaging;
using Mawi.Modules.Payments.Contracts;
using Mawi.Modules.Payments.Domain;
using Mawi.Modules.Sales.Contracts;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.Time;

namespace Mawi.Modules.Payments.Application;

public interface IPaymentWebhookInboxRepository
{
    Task<bool> ExistsAsync(string provider, string providerEventId, CancellationToken cancellationToken);

    void Add(PaymentWebhookInbox inbox);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public interface IPaymentLinkRepository
{
    Task<PaymentLink?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<PaymentLink?> GetBySlugAsync(string slug, CancellationToken cancellationToken);

    /// <summary>Empresa dona do link (índice global): usado antes de existir tenant no contexto.</summary>
    Task<Guid?> FindTenantBySlugAsync(string slug, CancellationToken cancellationToken);

    Task<IReadOnlyList<PaymentLink>> ListByOrderAsync(Guid orderId, CancellationToken cancellationToken);

    void Add(PaymentLink link);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

// ---------- Webhook DTOs & Use Cases ----------

public sealed record ProcessWebhookResult(bool Success, bool AlreadyProcessed, string Message);

public sealed record ProcessSimulatedWebhookCommand(
    string Provider,
    string EventId,
    string EventType,
    Guid ChargeId,
    string Signature) : ICommand<ProcessWebhookResult>;

internal sealed class ProcessSimulatedWebhookHandler(
    IPaymentWebhookInboxRepository inboxRepo,
    IPaymentGatewayResolver gateways,
    ChargeSettlement settlement,
    IClock clock) : ICommandHandler<ProcessSimulatedWebhookCommand, ProcessWebhookResult>
{
    public async Task<Result<ProcessWebhookResult>> Handle(ProcessSimulatedWebhookCommand r, CancellationToken cancellationToken)
    {
        // RN-PAY-01: Verificação de assinatura/secret
        if (r.Provider != "simulated" && string.IsNullOrWhiteSpace(r.Signature))
        {
            return Error.Unauthorized("payments.invalid_webhook_signature", "Assinatura do webhook inválida.");
        }

        if (gateways.ForProvider(r.Provider) is not { SupportsSimulation: true })
        {
            return PaymentErrors.SimulationDisabled;
        }

        // RN-PAY-02: inbox e confirmação na mesma transação, com a cobrança travada. Um erro volta como erro,
        // para o PSP reenviar (CA-PAY-12); só o evento de fato registrado conta como já processado.
        var duplicated = false;
        var confirmed = await settlement.ConfirmAsync(r.ChargeId, async charge =>
        {
            if (await inboxRepo.ExistsAsync(r.Provider, r.EventId, cancellationToken))
            {
                duplicated = true;
                return false;
            }

            inboxRepo.Add(new PaymentWebhookInbox(charge.TenantId, r.Provider, r.EventId, r.EventType, $"ChargeId: {r.ChargeId}, Amount: {charge.Amount}", clock.UtcNow));
            return true;
        }, cancellationToken);
        if (confirmed.IsFailure)
        {
            return confirmed.Error;
        }

        return duplicated
            ? new ProcessWebhookResult(true, true, "Evento já processado anteriormente.")
            : new ProcessWebhookResult(true, false, "Pagamento processado com sucesso.");
    }
}

// ---------- Reconciliação (RN-PAY-03) ----------

public sealed record ReconcilePendingChargesResult(int CheckedCount, int ConfirmedCount, int ExpiredCount);

public sealed record ReconcilePendingChargesCommand(TimeSpan PendingOlderThan) : ICommand<ReconcilePendingChargesResult>;

internal sealed class ReconcilePendingChargesHandler(
    IChargeRepository chargeRepo,
    ChargeSettlement settlement,
    IClock clock) : ICommandHandler<ReconcilePendingChargesCommand, ReconcilePendingChargesResult>
{
    public async Task<Result<ReconcilePendingChargesResult>> Handle(ReconcilePendingChargesCommand r, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var threshold = now.Subtract(r.PendingOlderThan);
        var pendingList = await chargeRepo.FindPendingOlderThanAsync(threshold, cancellationToken);

        int checkedCount = 0;
        int confirmedCount = 0;
        int expiredCount = 0;

        foreach (var charge in pendingList)
        {
            checkedCount++;
            // Consulta antes de vencer (RN-PAY-13). PSP fora do ar numa cobrança não impede as outras: fica para a próxima rodada.
            var synced = await settlement.SyncAsync(charge.Id, forceClose: false, cancellationToken);
            if (synced.IsFailure)
            {
                continue;
            }

            confirmedCount += synced.Value == ChargeStatus.Paid ? 1 : 0;
            expiredCount += synced.Value == ChargeStatus.Expired ? 1 : 0;
        }

        return new ReconcilePendingChargesResult(checkedCount, confirmedCount, expiredCount);
    }
}

// ---------- Link de Pagamento (F3-BE-08) ----------

public sealed record PaymentLinkDto(
    Guid Id,
    Guid OrderId,
    decimal Amount,
    string Title,
    string? Description,
    string Slug,
    string Url,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? PaidAt);

public sealed record CreatePaymentLinkCommand(Guid OrderId, string Title, string? Description, int? ValidityMinutes) : ICommand<PaymentLinkDto>;

internal sealed class CreatePaymentLinkHandler(
    ITenantContext tenant,
    IClock clock,
    IPaymentLinkRepository linkRepo,
    IOrderPayments orders) : ICommandHandler<CreatePaymentLinkCommand, PaymentLinkDto>
{
    public async Task<Result<PaymentLinkDto>> Handle(CreatePaymentLinkCommand r, CancellationToken cancellationToken)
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
        var validity = TimeSpan.FromMinutes(r.ValidityMinutes is > 0 ? r.ValidityMinutes.Value : 1440); // 24h default
        var link = new PaymentLink(tenant.RequireTenantId(), order.OrderId, order.Balance, r.Title, r.Description, now, validity);

        linkRepo.Add(link);
        await linkRepo.SaveChangesAsync(cancellationToken);

        return ToDto(link);
    }

    private static PaymentLinkDto ToDto(PaymentLink link) =>
        new(link.Id, link.OrderId, link.Amount, link.Title, link.Description, link.Slug, $"/pagar/{link.Slug}", link.Status.ToString(), link.CreatedAt, link.ExpiresAt, link.PaidAt);
}

public sealed record GetPaymentLinkBySlugQuery(string Slug) : IQuery<PaymentLinkDto>;

internal sealed class GetPaymentLinkBySlugHandler(
    IPaymentLinkRepository linkRepo,
    IClock clock) : IQueryHandler<GetPaymentLinkBySlugQuery, PaymentLinkDto>
{
    public async Task<Result<PaymentLinkDto>> Handle(GetPaymentLinkBySlugQuery r, CancellationToken cancellationToken)
    {
        var link = await linkRepo.GetBySlugAsync(r.Slug, cancellationToken);
        if (link is null)
        {
            return Error.NotFound("payments.link_not_found", "Link de pagamento não encontrado.");
        }

        if (link.ExpireIfDue(clock.UtcNow))
        {
            await linkRepo.SaveChangesAsync(cancellationToken);
        }

        return new PaymentLinkDto(link.Id, link.OrderId, link.Amount, link.Title, link.Description, link.Slug, $"/pagar/{link.Slug}", link.Status.ToString(), link.CreatedAt, link.ExpiresAt, link.PaidAt);
    }
}
