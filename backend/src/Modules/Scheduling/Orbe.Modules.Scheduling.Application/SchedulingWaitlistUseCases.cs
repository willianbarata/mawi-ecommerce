using Orbe.Application.Abstractions;
using Orbe.Application.Messaging;
using Orbe.Modules.Notifications.Contracts;
using Orbe.Modules.Scheduling.Domain;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.Time;

namespace Orbe.Modules.Scheduling.Application;

// ============================================================
// Recorrência e lista de espera (F9-BE-06)
// ============================================================

public interface IWaitlistRepository
{
    Task<IReadOnlyList<WaitlistEntry>> ListAsync(DateOnly? date, CancellationToken cancellationToken);

    Task<WaitlistEntry?> GetAsync(Guid id, CancellationToken cancellationToken);

    void Add(WaitlistEntry entry);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public sealed record WaitlistEntryDto(Guid Id, string CustomerName, string CustomerPhone, Guid ServiceItemId, Guid? ProfessionalId, DateOnly Date, string Status, DateTimeOffset RequestedAt, DateTimeOffset? NotifiedAt);

public sealed record RecurringResultDto(IReadOnlyList<AppointmentDto> Created, IReadOnlyList<DateTimeOffset> Skipped);

internal static class WaitlistMapping
{
    public static WaitlistEntryDto ToDto(WaitlistEntry e) => new(e.Id, e.CustomerName, e.CustomerPhone, e.ServiceItemId, e.ProfessionalId, e.Date, e.Status.ToString(), e.RequestedAt, e.NotifiedAt);
}

/// <summary>Quando um horário abre (cancelamento/expiração), avisa quem está na fila daquele dia e serviço, se agora cabe.</summary>
internal sealed class WaitlistNotifier(IWaitlistRepository waitlist, ISchedulingRepository repository, SlotFinder finder, INotificationsService notifications, IClock clock)
{
    public async Task NotifyAsync(DateOnly date, CancellationToken cancellationToken)
    {
        var waiting = (await waitlist.ListAsync(date, cancellationToken)).Where(e => e.Status == WaitlistStatus.Waiting).OrderBy(e => e.RequestedAt).ToList();
        if (waiting.Count == 0)
        {
            return;
        }

        var services = await repository.ListServicesAsync(cancellationToken);
        foreach (var entry in waiting)
        {
            var service = services.FirstOrDefault(s => s.ItemId == entry.ServiceItemId);
            if (service is null)
            {
                continue;
            }

            var slots = await finder.FindAsync(service, entry.ProfessionalId, date, online: service.OnlineBooking, cancellationToken);
            if (slots.Count == 0)
            {
                continue;
            }

            var first = SchedulingSettings.ToLocal(slots[0].Start);
            var recipient = entry.CustomerPhone.Length <= 11 ? "+55" + entry.CustomerPhone : "+" + entry.CustomerPhone;
            var sent = await notifications.EnqueueAsync(new SendNotificationRequest("WhatsApp", recipient, null,
                $"Olá, {entry.CustomerName.Split(' ')[0]}! Abriu um horário em {first:dd/MM} a partir das {first:HH:mm}. Responda para reservar ou agende pelo nosso site.",
                "waitlist", entry.Id), cancellationToken);
            if (sent.IsSuccess)
            {
                entry.Notify(clock.UtcNow);
            }
        }

        await waitlist.SaveChangesAsync(cancellationToken);
    }
}

public sealed record ListWaitlistQuery(DateOnly? Date) : IQuery<IReadOnlyList<WaitlistEntryDto>>;

internal sealed class ListWaitlistHandler(IWaitlistRepository repository) : IQueryHandler<ListWaitlistQuery, IReadOnlyList<WaitlistEntryDto>>
{
    public async Task<Result<IReadOnlyList<WaitlistEntryDto>>> Handle(ListWaitlistQuery r, CancellationToken cancellationToken) =>
        Result.Success<IReadOnlyList<WaitlistEntryDto>>((await repository.ListAsync(r.Date, cancellationToken)).Where(e => e.Status != WaitlistStatus.Removed).OrderBy(e => e.Date).ThenBy(e => e.RequestedAt).Select(WaitlistMapping.ToDto).ToList());
}

public sealed record AddToWaitlistCommand(string CustomerName, string CustomerPhone, Guid ServiceItemId, Guid? ProfessionalId, DateOnly Date, bool Online = false) : ICommand<WaitlistEntryDto>;

internal sealed class AddToWaitlistHandler(IWaitlistRepository repository, ISchedulingRepository scheduling, ITenantContext tenant, IClock clock) : ICommandHandler<AddToWaitlistCommand, WaitlistEntryDto>
{
    public async Task<Result<WaitlistEntryDto>> Handle(AddToWaitlistCommand r, CancellationToken cancellationToken)
    {
        if (!tenant.HasTenant
            || (await scheduling.ListServicesAsync(cancellationToken)).All(s => s.ItemId != r.ServiceItemId || (r.Online && !s.OnlineBooking))
            || (r.ProfessionalId is { } p && (await scheduling.ListProfessionalsAsync(cancellationToken)).All(x => x.Id != p)))
        {
            return SchedulingErrors.NotFound;
        }

        if (r.Date < DateOnly.FromDateTime(SchedulingSettings.ToLocal(clock.UtcNow)))
        {
            return SchedulingErrors.SlotUnavailable;
        }

        var created = WaitlistEntry.Create(tenant.RequireTenantId(), r.CustomerName, r.CustomerPhone, r.ServiceItemId, r.ProfessionalId, r.Date, clock.UtcNow);
        if (created.IsFailure)
        {
            return created.Error;
        }

        repository.Add(created.Value);
        await repository.SaveChangesAsync(cancellationToken);
        return WaitlistMapping.ToDto(created.Value);
    }
}

public sealed record RemoveFromWaitlistCommand(Guid Id) : ICommand;

internal sealed class RemoveFromWaitlistHandler(IWaitlistRepository repository) : ICommandHandler<RemoveFromWaitlistCommand>
{
    public async Task<Result> Handle(RemoveFromWaitlistCommand r, CancellationToken cancellationToken)
    {
        var entry = await repository.GetAsync(r.Id, cancellationToken);
        if (entry is null)
        {
            return SchedulingErrors.NotFound;
        }

        entry.Remove();
        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

/// <summary>Agendamento recorrente (toda terça 10h por 10 semanas): cria os que cabem e devolve os que bateram com outro horário.</summary>
public sealed record CreateRecurringAppointmentsCommand(Guid ServiceItemId, Guid ProfessionalId, DateTimeOffset StartAt, int IntervalDays, int Count, string CustomerName, string CustomerPhone, string? Notes, string? Address = null, Guid? VariantId = null) : ICommand<RecurringResultDto>;

internal sealed class CreateRecurringAppointmentsHandler(Booker booker) : ICommandHandler<CreateRecurringAppointmentsCommand, RecurringResultDto>
{
    public async Task<Result<RecurringResultDto>> Handle(CreateRecurringAppointmentsCommand r, CancellationToken cancellationToken)
    {
        if (r.Count is < 2 or > 52 || r.IntervalDays is < 1 or > 60)
        {
            return Error.Validation("scheduling.invalid_recurrence", "Recorrência de 2 a 52 vezes, a cada 1 a 60 dias.");
        }

        var created = new List<AppointmentDto>();
        var skipped = new List<DateTimeOffset>();
        for (var i = 0; i < r.Count; i++)
        {
            // Mesmo horário local a cada repetição (o fuso pode mudar o deslocamento em UTC).
            var local = SchedulingSettings.ToLocal(r.StartAt).AddDays(r.IntervalDays * i);
            var start = SchedulingSettings.FromLocal(local);
            var booked = await booker.BookAsync(r.ServiceItemId, r.ProfessionalId, start, r.CustomerName, r.CustomerPhone, null, r.Notes, online: false, overbook: false, cancellationToken, r.Address, r.VariantId);
            if (booked.IsSuccess)
            {
                created.Add(SchedulingMapping.ToDto(booked.Value));
            }
            else if (booked.Error.Code is "scheduling.slot_taken" or "scheduling.slot_unavailable")
            {
                skipped.Add(start);
            }
            else
            {
                return booked.Error;
            }
        }

        return new RecurringResultDto(created, skipped);
    }
}
