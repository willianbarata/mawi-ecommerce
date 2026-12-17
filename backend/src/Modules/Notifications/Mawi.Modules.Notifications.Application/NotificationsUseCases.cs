using Mawi.Application.Abstractions;
using Mawi.Application.Events;
using Mawi.Application.Messaging;
using Mawi.Modules.Notifications.Contracts;
using Mawi.Modules.Notifications.Domain;
using Mawi.Modules.Payments.Contracts;
using Mawi.Modules.Sales.Contracts;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.Time;

namespace Mawi.Modules.Notifications.Application;

// ---------- Repositories and Sender Ports ----------

public sealed record SendChannelResult(bool Success, string? Error = null, decimal Cost = 0m);

public interface INotificationChannelSender
{
    NotificationChannel Channel { get; }

    Task<SendChannelResult> SendAsync(NotificationMessage message, CancellationToken cancellationToken);
}

public interface INotificationTemplateRepository
{
    Task<NotificationTemplate?> GetByCodeAsync(string code, NotificationChannel channel, CancellationToken cancellationToken);

    Task<IReadOnlyList<NotificationTemplate>> ListAsync(CancellationToken cancellationToken);

    void Add(NotificationTemplate template);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public interface INotificationMessageRepository
{
    Task<NotificationMessage?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<NotificationMessage>> GetPendingQueuedAsync(int limit, CancellationToken cancellationToken);

    Task<IReadOnlyList<NotificationMessage>> ListAsync(int take, CancellationToken cancellationToken);

    void Add(NotificationMessage message);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public interface INotificationOptOutRepository
{
    Task<bool> IsOptedOutAsync(NotificationChannel channel, string recipient, CancellationToken cancellationToken);

    void Add(NotificationOptOut optOut);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public interface INotificationPreferenceRepository
{
    Task<NotificationPreference?> GetAsync(CancellationToken cancellationToken);

    void Add(NotificationPreference preference);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

// ---------- DTOs ----------

public sealed record NotificationTemplateDto(
    Guid Id,
    string Code,
    string Channel,
    string? Subject,
    string Body,
    bool IsActive);

public sealed record NotificationMessageDto(
    Guid Id,
    string Channel,
    string Recipient,
    string? Subject,
    string Body,
    string? ReferenceType,
    Guid? ReferenceId,
    string Status,
    int Attempts,
    string? LastError,
    DateTimeOffset? SentAt,
    decimal Cost,
    DateTimeOffset CreatedAt);

public sealed record NotificationPreferenceDto(
    string QuietHoursStart,
    string QuietHoursEnd,
    bool WhatsAppEnabled,
    bool EmailEnabled);

// ---------- Commands & Queries ----------

public sealed record EnqueueNotificationCommand(
    string Channel,
    string Recipient,
    string? Subject,
    string Body,
    string? ReferenceType = null,
    Guid? ReferenceId = null) : ICommand<Guid>;

public sealed record ProcessNotificationQueueCommand(int BatchSize = 20) : ICommand<int>;

public sealed record RegisterOptOutCommand(
    string Channel,
    string Recipient,
    string Reason,
    Guid? TenantId = null) : ICommand<bool>;

public sealed record GetNotificationTemplateQuery(string Code, string Channel) : IQuery<NotificationTemplateDto>;

public sealed record ListNotificationTemplatesQuery : IQuery<IReadOnlyList<NotificationTemplateDto>>;

public sealed record SaveNotificationTemplateCommand(
    string Code,
    string Channel,
    string? Subject,
    string Body,
    bool IsActive) : ICommand<NotificationTemplateDto>;

public sealed record ListNotificationMessagesQuery(int Take = 50) : IQuery<IReadOnlyList<NotificationMessageDto>>;

public sealed record GetNotificationPreferenceQuery : IQuery<NotificationPreferenceDto>;

public sealed record SaveNotificationPreferenceCommand(
    string QuietHoursStart,
    string QuietHoursEnd,
    bool WhatsAppEnabled,
    bool EmailEnabled) : ICommand<NotificationPreferenceDto>;

// ---------- Handlers ----------

internal sealed class EnqueueNotificationHandler(
    INotificationMessageRepository messageRepo,
    INotificationOptOutRepository optOutRepo,
    INotificationPreferenceRepository prefRepo,
    ITenantContext tenantContext) : ICommandHandler<EnqueueNotificationCommand, Guid>
{
    public async Task<Result<Guid>> Handle(EnqueueNotificationCommand r, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.TenantId;
        if (!tenantId.HasValue)
        {
            return Error.Unauthorized("notifications.tenant_required", "Tenant não identificado.");
        }

        if (!Enum.TryParse<NotificationChannel>(r.Channel, true, out var channel))
        {
            return Error.Validation("notifications.invalid_channel", $"Canal inválido: {r.Channel}");
        }

        // Verifica opt-out
        if (await optOutRepo.IsOptedOutAsync(channel, r.Recipient, cancellationToken))
        {
            return Error.Conflict("notifications.recipient_opted_out", "Destinatário realizou opt-out deste canal.");
        }

        // Verifica se o canal está ativo nas preferências
        var pref = await prefRepo.GetAsync(cancellationToken) ?? NotificationPreference.DefaultFor(tenantId.Value);
        if (channel == NotificationChannel.WhatsApp && !pref.WhatsAppEnabled)
        {
            return Error.Conflict("notifications.channel_disabled", "Canal WhatsApp desativado nas preferências.");
        }
        if (channel == NotificationChannel.Email && !pref.EmailEnabled)
        {
            return Error.Conflict("notifications.channel_disabled", "Canal E-mail desativado nas preferências.");
        }

        var message = new NotificationMessage(
            tenantId.Value,
            channel,
            r.Recipient,
            r.Subject,
            r.Body,
            r.ReferenceType,
            r.ReferenceId);

        messageRepo.Add(message);
        await messageRepo.SaveChangesAsync(cancellationToken);

        return message.Id;
    }
}

internal sealed class ProcessNotificationQueueHandler(
    INotificationMessageRepository messageRepo,
    INotificationPreferenceRepository prefRepo,
    IEnumerable<INotificationChannelSender> senders,
    IClock clock) : ICommandHandler<ProcessNotificationQueueCommand, int>
{
    public async Task<Result<int>> Handle(ProcessNotificationQueueCommand r, CancellationToken cancellationToken)
    {
        var messages = await messageRepo.GetPendingQueuedAsync(r.BatchSize, cancellationToken);
        if (messages.Count == 0)
        {
            return 0;
        }

        var pref = await prefRepo.GetAsync(cancellationToken);
        var now = clock.UtcNow;
        var processed = 0;

        foreach (var msg in messages)
        {
            // Se for horário de silêncio e mensagem não for transacional crítica, pode pausar
            if (pref is not null && pref.IsQuietHour(now) && msg.ReferenceType is null)
            {
                continue;
            }

            var sender = senders.FirstOrDefault(s => s.Channel == msg.Channel);
            if (sender is null)
            {
                msg.MarkFailed($"Nenhum remetente configurado para o canal {msg.Channel}");
                continue;
            }

            var sendResult = await sender.SendAsync(msg, cancellationToken);
            if (sendResult.Success)
            {
                msg.MarkSent(now, sendResult.Cost);
                processed++;
            }
            else
            {
                msg.MarkFailed(sendResult.Error ?? "Falha no envio.");
            }
        }

        await messageRepo.SaveChangesAsync(cancellationToken);
        return processed;
    }
}

internal sealed class RegisterOptOutHandler(
    INotificationOptOutRepository optOutRepo,
    ITenantContext tenantContext,
    ITenantContextSetter tenantContextSetter,
    IClock clock) : ICommandHandler<RegisterOptOutCommand, bool>
{
    public async Task<Result<bool>> Handle(RegisterOptOutCommand r, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.TenantId ?? r.TenantId;
        if (!tenantId.HasValue) return Error.Unauthorized("notifications.tenant_required", "Tenant não identificado.");

        if (!tenantContext.TenantId.HasValue)
        {
            tenantContextSetter.SetTenant(tenantId.Value);
        }

        if (!Enum.TryParse<NotificationChannel>(r.Channel, true, out var channel))
        {
            return Error.Validation("notifications.invalid_channel", $"Canal inválido: {r.Channel}");
        }

        var optOut = new NotificationOptOut(tenantId.Value, channel, r.Recipient, r.Reason, clock.UtcNow);
        optOutRepo.Add(optOut);
        await optOutRepo.SaveChangesAsync(cancellationToken);
        return true;
    }
}

internal sealed class TemplateHandlers(
    INotificationTemplateRepository templateRepo,
    ITenantContext tenantContext) :
    IQueryHandler<GetNotificationTemplateQuery, NotificationTemplateDto>,
    IQueryHandler<ListNotificationTemplatesQuery, IReadOnlyList<NotificationTemplateDto>>,
    ICommandHandler<SaveNotificationTemplateCommand, NotificationTemplateDto>
{
    public async Task<Result<NotificationTemplateDto>> Handle(GetNotificationTemplateQuery r, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<NotificationChannel>(r.Channel, true, out var channel))
            return Error.Validation("notifications.invalid_channel", $"Canal inválido: {r.Channel}");

        var t = await templateRepo.GetByCodeAsync(r.Code, channel, cancellationToken);
        if (t is null) return Error.NotFound("notifications.template_not_found", $"Modelo '{r.Code}' não encontrado.");

        return new NotificationTemplateDto(t.Id, t.Code, t.Channel.ToString(), t.Subject, t.Body, t.IsActive);
    }

    public async Task<Result<IReadOnlyList<NotificationTemplateDto>>> Handle(ListNotificationTemplatesQuery r, CancellationToken cancellationToken)
    {
        var list = await templateRepo.ListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<NotificationTemplateDto>>(list.Select(t => new NotificationTemplateDto(t.Id, t.Code, t.Channel.ToString(), t.Subject, t.Body, t.IsActive)).ToList());
    }

    public async Task<Result<NotificationTemplateDto>> Handle(SaveNotificationTemplateCommand r, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.TenantId;
        if (!tenantId.HasValue) return Error.Unauthorized("notifications.tenant_required", "Tenant não identificado.");

        if (!Enum.TryParse<NotificationChannel>(r.Channel, true, out var channel))
            return Error.Validation("notifications.invalid_channel", $"Canal inválido: {r.Channel}");

        var existing = await templateRepo.GetByCodeAsync(r.Code, channel, cancellationToken);
        if (existing is not null)
        {
            existing.Update(r.Subject, r.Body, r.IsActive);
            await templateRepo.SaveChangesAsync(cancellationToken);
            return new NotificationTemplateDto(existing.Id, existing.Code, existing.Channel.ToString(), existing.Subject, existing.Body, existing.IsActive);
        }

        var created = new NotificationTemplate(tenantId.Value, r.Code, channel, r.Subject, r.Body, r.IsActive);
        templateRepo.Add(created);
        await templateRepo.SaveChangesAsync(cancellationToken);
        return new NotificationTemplateDto(created.Id, created.Code, created.Channel.ToString(), created.Subject, created.Body, created.IsActive);
    }
}

internal sealed class ListNotificationMessagesHandler(
    INotificationMessageRepository messageRepo) : IQueryHandler<ListNotificationMessagesQuery, IReadOnlyList<NotificationMessageDto>>
{
    public async Task<Result<IReadOnlyList<NotificationMessageDto>>> Handle(ListNotificationMessagesQuery r, CancellationToken cancellationToken)
    {
        var list = await messageRepo.ListAsync(r.Take, cancellationToken);
        return Result.Success<IReadOnlyList<NotificationMessageDto>>(list.Select(m => new NotificationMessageDto(
            m.Id,
            m.Channel.ToString(),
            m.Recipient,
            m.Subject,
            m.Body,
            m.ReferenceType,
            m.ReferenceId,
            m.Status.ToString(),
            m.Attempts,
            m.LastError,
            m.SentAt,
            m.Cost,
            DateTimeOffset.UtcNow)).ToList());
    }
}

internal sealed class NotificationPreferenceHandlers(
    INotificationPreferenceRepository prefRepo,
    ITenantContext tenantContext) :
    IQueryHandler<GetNotificationPreferenceQuery, NotificationPreferenceDto>,
    ICommandHandler<SaveNotificationPreferenceCommand, NotificationPreferenceDto>
{
    public async Task<Result<NotificationPreferenceDto>> Handle(GetNotificationPreferenceQuery r, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.TenantId ?? Guid.Empty;
        var pref = await prefRepo.GetAsync(cancellationToken) ?? NotificationPreference.DefaultFor(tenantId);
        return new NotificationPreferenceDto(
            pref.QuietHoursStart.ToString(@"hh\:mm"),
            pref.QuietHoursEnd.ToString(@"hh\:mm"),
            pref.WhatsAppEnabled,
            pref.EmailEnabled);
    }

    public async Task<Result<NotificationPreferenceDto>> Handle(SaveNotificationPreferenceCommand r, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.TenantId;
        if (!tenantId.HasValue) return Error.Unauthorized("notifications.tenant_required", "Tenant não identificado.");

        if (!TimeSpan.TryParse(r.QuietHoursStart, out var start) || !TimeSpan.TryParse(r.QuietHoursEnd, out var end))
        {
            return Error.Validation("notifications.invalid_hours", "Horário de silêncio inválido. Use formato HH:mm.");
        }

        var pref = await prefRepo.GetAsync(cancellationToken);
        if (pref is not null)
        {
            pref.Update(start, end, r.WhatsAppEnabled, r.EmailEnabled);
            await prefRepo.SaveChangesAsync(cancellationToken);
            return new NotificationPreferenceDto(start.ToString(@"hh\:mm"), end.ToString(@"hh\:mm"), pref.WhatsAppEnabled, pref.EmailEnabled);
        }

        var created = new NotificationPreference(tenantId.Value, start, end, r.WhatsAppEnabled, r.EmailEnabled);
        prefRepo.Add(created);
        await prefRepo.SaveChangesAsync(cancellationToken);
        return new NotificationPreferenceDto(start.ToString(@"hh\:mm"), end.ToString(@"hh\:mm"), created.WhatsAppEnabled, created.EmailEnabled);
    }
}

// ---------- Service Implementation ----------

public sealed class NotificationsService(IDispatcher dispatcher) : INotificationsService
{
    public Task<Result<Guid>> EnqueueAsync(SendNotificationRequest request, CancellationToken cancellationToken) =>
        dispatcher.Send(new EnqueueNotificationCommand(request.Channel, request.Recipient, request.Subject, request.Body, request.ReferenceType, request.ReferenceId), cancellationToken);

    public Task<Result<bool>> OptOutAsync(string channel, string recipient, string reason, CancellationToken cancellationToken) =>
        dispatcher.Send(new RegisterOptOutCommand(channel, recipient, reason), cancellationToken);

    public Task<Result<int>> ProcessPendingQueueAsync(CancellationToken cancellationToken) =>
        dispatcher.Send(new ProcessNotificationQueueCommand(20), cancellationToken);
}

// ---------- F3-BE-12: Event Consumers (Notificações Transacionais) ----------

public sealed class OrderPlacedNotificationConsumer(
    INotificationsService notifications,
    INotificationTemplateRepository templateRepo) : IIntegrationEventHandler<OrderPlacedIntegrationEvent>
{
    public async Task Handle(OrderPlacedIntegrationEvent e, CancellationToken cancellationToken)
    {
        var template = await templateRepo.GetByCodeAsync("order_placed", NotificationChannel.WhatsApp, cancellationToken);
        var body = template?.IsActive == true
            ? template.Render(new Dictionary<string, string>
            {
                ["order_id"] = e.OrderId.ToString(),
                ["number"] = e.Number.ToString(),
                ["channel"] = e.Channel,
                ["total"] = e.Total.ToString("C")
            })
            : $"Olá! Seu pedido #{e.Number} no valor de {e.Total:C} foi recebido com sucesso.";

        await notifications.EnqueueAsync(new SendNotificationRequest(
            "WhatsApp",
            "+5511999999999",
            null,
            body,
            "Order",
            e.OrderId), cancellationToken);
    }
}

public sealed class PaymentConfirmedNotificationConsumer(
    INotificationsService notifications,
    INotificationTemplateRepository templateRepo) : IIntegrationEventHandler<PaymentConfirmedIntegrationEvent>
{
    public async Task Handle(PaymentConfirmedIntegrationEvent e, CancellationToken cancellationToken)
    {
        var template = await templateRepo.GetByCodeAsync("payment_confirmed", NotificationChannel.WhatsApp, cancellationToken);
        var body = template?.IsActive == true
            ? template.Render(new Dictionary<string, string>
            {
                ["order_id"] = e.OrderId.ToString(),
                ["method"] = e.Method,
                ["amount"] = e.Amount.ToString("C")
            })
            : $"Seu pagamento de {e.Amount:C} via {e.Method} foi confirmado!";

        await notifications.EnqueueAsync(new SendNotificationRequest(
            "WhatsApp",
            "+5511999999999",
            null,
            body,
            "Order",
            e.OrderId), cancellationToken);
    }
}

public sealed class OrderCanceledNotificationConsumer(
    INotificationsService notifications,
    INotificationTemplateRepository templateRepo) : IIntegrationEventHandler<OrderCanceledIntegrationEvent>
{
    public async Task Handle(OrderCanceledIntegrationEvent e, CancellationToken cancellationToken)
    {
        var template = await templateRepo.GetByCodeAsync("order_canceled", NotificationChannel.WhatsApp, cancellationToken);
        var body = template?.IsActive == true
            ? template.Render(new Dictionary<string, string>
            {
                ["order_id"] = e.OrderId.ToString(),
                ["reason"] = e.Reason
            })
            : $"Seu pedido foi cancelado. Motivo: {e.Reason}";

        await notifications.EnqueueAsync(new SendNotificationRequest(
            "WhatsApp",
            "+5511999999999",
            null,
            body,
            "Order",
            e.OrderId), cancellationToken);
    }
}
