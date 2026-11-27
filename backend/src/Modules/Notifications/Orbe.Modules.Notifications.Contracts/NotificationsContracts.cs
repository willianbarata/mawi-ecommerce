using Orbe.SharedKernel.Events;
using Orbe.SharedKernel.Results;

namespace Orbe.Modules.Notifications.Contracts;

public static class NotificationsModuleInfo
{
    public const string Code = "notifications";
    public const string Schema = "notifications";
}

public static class NotificationsPermissions
{
    public const string MessagesRead = "notifications.messages.read";
    public const string MessagesWrite = "notifications.messages.write";
    public const string TemplatesRead = "notifications.templates.read";
    public const string TemplatesWrite = "notifications.templates.write";
    public const string PreferencesRead = "notifications.preferences.read";
    public const string PreferencesWrite = "notifications.preferences.write";
}

public sealed record SendNotificationRequest(
    string Channel,
    string Recipient,
    string? Subject,
    string Body,
    string? ReferenceType = null,
    Guid? ReferenceId = null);

public interface INotificationsService
{
    Task<Result<Guid>> EnqueueAsync(SendNotificationRequest request, CancellationToken cancellationToken);

    Task<Result<bool>> OptOutAsync(string channel, string recipient, string reason, CancellationToken cancellationToken);

    Task<Result<int>> ProcessPendingQueueAsync(CancellationToken cancellationToken);
}
