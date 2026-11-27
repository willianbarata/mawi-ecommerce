using Orbe.SharedKernel.Domain;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.ValueObjects;

namespace Orbe.Modules.Payments.Domain;

/// <summary>
/// Registro no Inbox para garantir idempotência de webhooks externos do provedor de pagamento (RN-PAY-02).
/// Cada evento recebido com provider_event_id é registrado antes ou durante o processamento.
/// Repetições com o mesmo provider + provider_event_id são reconhecidas e ignoradas sem reprocessar.
/// </summary>
public sealed class PaymentWebhookInbox : AggregateRoot<Guid>
{
    private PaymentWebhookInbox()
    {
    }

    public PaymentWebhookInbox(Guid tenantId, string provider, string providerEventId, string eventType, string payload, DateTimeOffset receivedAt)
        : base(Ids.New(), tenantId)
    {
        Provider = provider;
        ProviderEventId = providerEventId;
        EventType = eventType;
        Payload = payload;
        ReceivedAt = receivedAt;
        ProcessedAt = receivedAt;
    }

    public string Provider { get; private set; } = string.Empty;

    public string ProviderEventId { get; private set; } = string.Empty;

    public string EventType { get; private set; } = string.Empty;

    public string Payload { get; private set; } = string.Empty;

    public DateTimeOffset ReceivedAt { get; private set; }

    public DateTimeOffset? ProcessedAt { get; private set; }
}

public enum PaymentLinkStatus
{
    Active,
    Paid,
    Expired,
    Canceled,
}

/// <summary>
/// Link de pagamento para envio pelo WhatsApp / mensagens (F3-BE-08, docs/20 §20.8).
/// Possui código curto (slug/token) e expiração configurável.
/// </summary>
public sealed class PaymentLink : AggregateRoot<Guid>
{
    private PaymentLink()
    {
    }

    public PaymentLink(Guid tenantId, Guid orderId, decimal amount, string title, string? description, DateTimeOffset now, TimeSpan validity)
        : base(Ids.New(), tenantId)
    {
        OrderId = orderId;
        Amount = amount;
        Title = title;
        Description = description;
        Slug = Guid.NewGuid().ToString("N")[..12];
        Status = PaymentLinkStatus.Active;
        CreatedAt = now;
        ExpiresAt = now.Add(validity);
    }

    public Guid OrderId { get; private set; }

    public decimal Amount { get; private set; }

    public string Title { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    public string Slug { get; private set; } = string.Empty;

    public PaymentLinkStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? PaidAt { get; private set; }

    public bool MarkPaid(DateTimeOffset now)
    {
        if (Status == PaymentLinkStatus.Paid) return false;
        Status = PaymentLinkStatus.Paid;
        PaidAt = now;
        return true;
    }

    public bool ExpireIfDue(DateTimeOffset now)
    {
        if (Status != PaymentLinkStatus.Active || now < ExpiresAt) return false;
        Status = PaymentLinkStatus.Expired;
        return true;
    }

    public Result Cancel()
    {
        if (Status == PaymentLinkStatus.Paid) return Error.Conflict("payments.link_already_paid", "Link de pagamento já foi pago.");
        Status = PaymentLinkStatus.Canceled;
        return Result.Success();
    }
}
