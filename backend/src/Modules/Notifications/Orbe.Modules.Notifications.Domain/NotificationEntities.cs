using Orbe.SharedKernel.Domain;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.ValueObjects;

namespace Orbe.Modules.Notifications.Domain;

public enum NotificationChannel
{
    WhatsApp,
    Email,
    Sms,
    Push
}

public enum NotificationStatus
{
    Queued,
    Sent,
    Delivered,
    Failed,
    Canceled
}

/// <summary>
/// Modelo de mensagem parametrizado (docs/20 §20.11).
/// </summary>
public sealed class NotificationTemplate : AggregateRoot<Guid>
{
    private NotificationTemplate()
    {
    }

    public NotificationTemplate(
        Guid tenantId,
        string code,
        NotificationChannel channel,
        string? subject,
        string body,
        bool isActive = true)
        : base(Ids.New(), tenantId)
    {
        Code = code.Trim().ToLowerInvariant();
        Channel = channel;
        Subject = subject;
        Body = body;
        IsActive = isActive;
    }

    public string Code { get; private set; } = string.Empty;
    public NotificationChannel Channel { get; private set; }
    public string? Subject { get; private set; }
    public string Body { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;

    public void Update(string? subject, string body, bool isActive)
    {
        Subject = subject;
        Body = body;
        IsActive = isActive;
    }

    public string Render(IReadOnlyDictionary<string, string> variables)
    {
        var text = Body;
        foreach (var (k, v) in variables)
        {
            text = text.Replace("{{" + k + "}}", v, StringComparison.OrdinalIgnoreCase);
        }
        return text;
    }
}

/// <summary>
/// Mensagem de notificação enviada ou enfileirada.
/// </summary>
public sealed class NotificationMessage : AggregateRoot<Guid>
{
    private NotificationMessage()
    {
    }

    public NotificationMessage(
        Guid tenantId,
        NotificationChannel channel,
        string recipient,
        string? subject,
        string body,
        string? referenceType = null,
        Guid? referenceId = null,
        DateTimeOffset? scheduledFor = null)
        : base(Ids.New(), tenantId)
    {
        Channel = channel;
        Recipient = recipient.Trim();
        Subject = subject;
        Body = body;
        ReferenceType = referenceType;
        ReferenceId = referenceId;
        Status = NotificationStatus.Queued;
        ScheduledFor = scheduledFor;
        Attempts = 0;
        Cost = 0m;
    }

    public NotificationChannel Channel { get; private set; }
    public string Recipient { get; private set; } = string.Empty;
    public string? Subject { get; private set; }
    public string Body { get; private set; } = string.Empty;
    public string? ReferenceType { get; private set; }
    public Guid? ReferenceId { get; private set; }
    public NotificationStatus Status { get; private set; }
    public int Attempts { get; private set; }
    public string? LastError { get; private set; }
    public DateTimeOffset? SentAt { get; private set; }
    public DateTimeOffset? ScheduledFor { get; private set; }
    public decimal Cost { get; private set; }

    public void MarkSent(DateTimeOffset now, decimal cost = 0m)
    {
        Status = NotificationStatus.Sent;
        SentAt = now;
        Cost = cost;
        LastError = null;
    }

    public void MarkFailed(string error)
    {
        Attempts++;
        LastError = error;
        if (Attempts >= 3)
        {
            Status = NotificationStatus.Failed;
        }
    }

    public void Cancel()
    {
        if (Status == NotificationStatus.Queued)
        {
            Status = NotificationStatus.Canceled;
        }
    }
}

/// <summary>
/// Registro de opt-out (ex.: envio da palavra-chave 'SAIR' pelo destinatário).
/// </summary>
public sealed class NotificationOptOut : AggregateRoot<Guid>
{
    private NotificationOptOut()
    {
    }

    public NotificationOptOut(
        Guid tenantId,
        NotificationChannel channel,
        string recipient,
        string reason,
        DateTimeOffset optedOutAt)
        : base(Ids.New(), tenantId)
    {
        Channel = channel;
        Recipient = recipient.Trim();
        Reason = reason;
        OptedOutAt = optedOutAt;
    }

    public NotificationChannel Channel { get; private set; }
    public string Recipient { get; private set; } = string.Empty;
    public string Reason { get; private set; } = string.Empty;
    public DateTimeOffset OptedOutAt { get; private set; }
}

/// <summary>
/// Preferências e regras de notificação do tenant (horário de silêncio e canais ativos).
/// </summary>
public sealed class NotificationPreference : AggregateRoot<Guid>
{
    private NotificationPreference()
    {
    }

    public NotificationPreference(
        Guid tenantId,
        TimeSpan quietHoursStart,
        TimeSpan quietHoursEnd,
        bool whatsAppEnabled = true,
        bool emailEnabled = true)
        : base(Ids.New(), tenantId)
    {
        QuietHoursStart = quietHoursStart;
        QuietHoursEnd = quietHoursEnd;
        WhatsAppEnabled = whatsAppEnabled;
        EmailEnabled = emailEnabled;
    }

    public TimeSpan QuietHoursStart { get; private set; } = new(21, 0, 0); // 21h
    public TimeSpan QuietHoursEnd { get; private set; } = new(8, 0, 0);   // 8h
    public bool WhatsAppEnabled { get; private set; } = true;
    public bool EmailEnabled { get; private set; } = true;

    public void Update(TimeSpan quietHoursStart, TimeSpan quietHoursEnd, bool whatsAppEnabled, bool emailEnabled)
    {
        QuietHoursStart = quietHoursStart;
        QuietHoursEnd = quietHoursEnd;
        WhatsAppEnabled = whatsAppEnabled;
        EmailEnabled = emailEnabled;
    }

    public bool IsQuietHour(DateTimeOffset now)
    {
        var time = now.TimeOfDay;
        if (QuietHoursStart > QuietHoursEnd)
        {
            return time >= QuietHoursStart || time < QuietHoursEnd;
        }
        return time >= QuietHoursStart && time <= QuietHoursEnd;
    }

    public static NotificationPreference DefaultFor(Guid tenantId) =>
        new(tenantId, new TimeSpan(21, 0, 0), new TimeSpan(8, 0, 0), true, true);
}
