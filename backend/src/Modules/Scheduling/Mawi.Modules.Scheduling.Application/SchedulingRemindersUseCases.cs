using Mawi.Application.Messaging;
using Mawi.Modules.Notifications.Contracts;
using Mawi.Modules.Scheduling.Domain;
using Mawi.Modules.Storefront.Contracts;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.Time;

namespace Mawi.Modules.Scheduling.Application;

// ============================================================
// Lembretes por WhatsApp (F9-BE-09, CA-SCH-05): mensagem com o link da reserva, onde o cliente confirma ou cancela.
// Envio pela fila de notificações (provedor simulado até a conta oficial do WhatsApp); um lembrete por agendamento.
// ============================================================

public sealed record RemindersResultDto(int Sent, int Skipped);

/// <summary>Envia os lembretes dos agendamentos ativos do dia (o painel usa para "amanhã"; o Worker poderá agendar).</summary>
public sealed record SendRemindersCommand(DateOnly Date) : ICommand<RemindersResultDto>;

internal sealed class SendRemindersHandler(ISchedulingRepository repository, INotificationsService notifications, IStorefrontLinks links, IClock clock) : ICommandHandler<SendRemindersCommand, RemindersResultDto>
{
    public async Task<Result<RemindersResultDto>> Handle(SendRemindersCommand r, CancellationToken cancellationToken)
    {
        var from = SchedulingSettings.FromLocal(r.Date.ToDateTime(TimeOnly.MinValue));
        var due = (await repository.ListAppointmentsAsync(from, from.AddDays(1), cancellationToken))
            .Where(a => a.StartAt >= from && a.StartAt < from.AddDays(1) && a.StartAt > clock.UtcNow
                && a.Status is AppointmentStatus.Scheduled or AppointmentStatus.Confirmed && a.ReminderSentAt is null)
            .OrderBy(a => a.StartAt).ToList();
        if (due.Count == 0)
        {
            return new RemindersResultDto(0, 0);
        }

        var baseUrl = await links.GetPublicBaseUrlAsync(cancellationToken);
        var professionals = (await repository.ListProfessionalsAsync(cancellationToken)).ToDictionary(p => p.Id, p => p.Name);
        int sent = 0, skipped = 0;
        foreach (var a in due)
        {
            var local = SchedulingSettings.ToLocal(a.StartAt);
            var link = baseUrl is null ? string.Empty : $" Confirme ou cancele: {baseUrl}/reserva/{a.Token}";
            var with = professionals.TryGetValue(a.ProfessionalId, out var name) ? $" com {name}" : string.Empty;
            var recipient = a.CustomerPhone.Length <= 11 ? "+55" + a.CustomerPhone : "+" + a.CustomerPhone;
            var queued = await notifications.EnqueueAsync(new SendNotificationRequest("WhatsApp", recipient, null,
                $"Olá, {a.CustomerName.Split(' ')[0]}! Lembrete: {a.ServiceName}{with} em {local:dd/MM} às {local:HH:mm}.{link}", "appointment_reminder", a.Id), cancellationToken);
            if (queued.IsSuccess)
            {
                a.MarkReminded(clock.UtcNow);
                sent++;
            }
            else
            {
                skipped++; // ex.: cliente pediu para não receber (opt-out)
            }
        }

        await repository.SaveChangesAsync(cancellationToken);
        return new RemindersResultDto(sent, skipped);
    }
}
