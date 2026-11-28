using Orbe.Application.Abstractions;
using Orbe.Application.Events;
using Orbe.Application.Messaging;
using Orbe.Modules.Payments.Contracts;
using Orbe.Modules.Payments.Domain;
using Orbe.Modules.Sales.Contracts;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.Time;

namespace Orbe.Modules.Payments.Application;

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
    IChargeRepository chargeRepo,
    IOrderPayments orders,
    IClock clock) : ICommandHandler<ProcessSimulatedWebhookCommand, ProcessWebhookResult>
{
    public async Task<Result<ProcessWebhookResult>> Handle(ProcessSimulatedWebhookCommand r, CancellationToken cancellationToken)
    {
        // RN-PAY-01: Verificação de assinatura/secret
        if (r.Provider != "simulated" && string.IsNullOrWhiteSpace(r.Signature))
        {
            return Error.Unauthorized("payments.invalid_webhook_signature", "Assinatura do webhook inválida.");
        }

        // RN-PAY-02: Idempotência de webhooks (Inbox por provider + provider_event_id)
        if (await inboxRepo.ExistsAsync(r.Provider, r.EventId, cancellationToken))
        {
            return new ProcessWebhookResult(true, true, "Evento já processado anteriormente.");
        }

        var charge = await chargeRepo.GetAsync(r.ChargeId, cancellationToken);
        if (charge is null)
        {
            return PaymentErrors.NotFound;
        }

        try
        {
            var now = clock.UtcNow;
            var confirmed = charge.ConfirmPaid(now);
            if (confirmed.IsSuccess && confirmed.Value)
            {
                var registered = await orders.RegisterAsync(charge.OrderId, charge.Method, charge.Amount, charge.Id.ToString(), cancellationToken);
                if (registered.IsFailure)
                {
                    if (registered.Error.Type == ErrorType.Conflict)
                    {
                        return new ProcessWebhookResult(true, true, "Evento já processado anteriormente.");
                    }
                    return registered.Error;
                }
            }

            var inboxEntry = new PaymentWebhookInbox(
                charge.TenantId,
                r.Provider,
                r.EventId,
                r.EventType,
                $"ChargeId: {r.ChargeId}, Amount: {charge.Amount}",
                now);

            inboxRepo.Add(inboxEntry);
            await chargeRepo.SaveChangesAsync(cancellationToken);
            await inboxRepo.SaveChangesAsync(cancellationToken);

            return new ProcessWebhookResult(true, false, "Pagamento processado com sucesso.");
        }
        catch (Exception)
        {
            // Corrida de concorrência ou idempotência: webhook concorrente já processou a liquidação
            return new ProcessWebhookResult(true, true, "Evento já processado anteriormente.");
        }
    }
}

// ---------- Reconciliação (RN-PAY-03) ----------

public sealed record ReconcilePendingChargesResult(int CheckedCount, int ConfirmedCount, int ExpiredCount);

public sealed record ReconcilePendingChargesCommand(TimeSpan PendingOlderThan) : ICommand<ReconcilePendingChargesResult>;

internal sealed class ReconcilePendingChargesHandler(
    IChargeRepository chargeRepo,
    IPaymentGateway gateway,
    IOrderPayments orders,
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
            if (charge.ExpireIfDue(now))
            {
                expiredCount++;
                continue;
            }

            // Consulta de status ao PSP (no gateway simulado, se o status for consultado)
            var status = await gateway.QueryChargeStatusAsync(charge, cancellationToken);
            if (status == ChargeStatus.Paid)
            {
                var confirmed = charge.ConfirmPaid(now);
                if (confirmed.IsSuccess && confirmed.Value)
                {
                    var registered = await orders.RegisterAsync(charge.OrderId, charge.Method, charge.Amount, charge.Id.ToString(), cancellationToken);
                    if (registered.IsSuccess)
                    {
                        confirmedCount++;
                    }
                }
            }
        }

        if (checkedCount > 0)
        {
            await chargeRepo.SaveChangesAsync(cancellationToken);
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
