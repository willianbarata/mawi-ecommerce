using Orbe.Application.Abstractions;
using Orbe.Application.Messaging;
using Orbe.Modules.Notifications.Contracts;
using Orbe.Modules.Scheduling.Domain;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.Time;

namespace Orbe.Modules.Scheduling.Application;

// ============================================================
// Turmas / aulas coletivas (F9-BE-11)
// ============================================================

public interface IClassRepository
{
    Task<IReadOnlyList<ClassSession>> ListSessionsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    Task<ClassSession?> GetSessionAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<ClassBooking>> ListBookingsAsync(Guid sessionId, CancellationToken cancellationToken);

    Task<ClassBooking?> GetBookingAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Quantos estão na lista de espera de cada aula.</summary>
    Task<IReadOnlyDictionary<Guid, int>> CountWaitlistedAsync(IReadOnlyCollection<Guid> sessionIds, CancellationToken cancellationToken);

    void Add<T>(T entity)
        where T : class;

    /// <summary>Grava; false quando outra reserva mudou a aula no meio (concorrência otimista) ou repetiu o celular.</summary>
    Task<bool> TrySaveAsync(CancellationToken cancellationToken);
}

public sealed record ClassSessionDto(Guid Id, Guid ServiceItemId, string Name, Guid ProfessionalId, Guid? ResourceId, DateTimeOffset StartAt, DateTimeOffset EndAt, int Capacity, int Booked, int Waitlisted, string Status);

public sealed record ClassBookingDto(Guid Id, Guid ClassSessionId, string CustomerName, string CustomerPhone, string Status, DateTimeOffset BookedAt, DateTimeOffset? CheckedInAt, Guid? PackageBalanceId);

public sealed record CreatedClassesDto(IReadOnlyList<ClassSessionDto> Created, IReadOnlyList<DateTimeOffset> Skipped);

public sealed record PublicClassDto(Guid Id, string Name, string ProfessionalName, DateTimeOffset StartAt, DateTimeOffset EndAt, int SpotsLeft);

public sealed record PublicClassBookingDto(string Status);

internal static class ClassMapping
{
    public static ClassSessionDto ToDto(ClassSession s, int waitlisted) =>
        new(s.Id, s.ServiceItemId, s.Name, s.ProfessionalId, s.ResourceId, s.StartAt, s.EndAt, s.Capacity, s.BookedCount, waitlisted, s.Status.ToString());

    public static ClassBookingDto ToDto(ClassBooking b) => new(b.Id, b.ClassSessionId, b.CustomerName, b.CustomerPhone, b.Status.ToString(), b.BookedAt, b.CheckedInAt, b.PackageBalanceId);
}

/// <summary>Reserva de vaga: ocupa vaga se houver, senão entra na lista de espera. Repete quando outra reserva ganhou a corrida.</summary>
internal sealed class ClassBooker(IClassRepository classes, ITenantContext tenant, IClock clock)
{
    public async Task<Result<ClassBooking>> BookAsync(Guid sessionId, string customerName, string customerPhone, string source, CancellationToken cancellationToken)
    {
        if (!tenant.HasTenant)
        {
            return SchedulingErrors.NotFound;
        }

        for (var attempt = 0; attempt < 5; attempt++)
        {
            var session = await classes.GetSessionAsync(sessionId, cancellationToken);
            if (session is null)
            {
                return SchedulingErrors.NotFound;
            }

            if (session.Status != ClassSessionStatus.Scheduled || session.StartAt <= clock.UtcNow)
            {
                return SchedulingErrors.ClassStarted;
            }

            var phone = ClassBooking.Digits(customerPhone);
            if ((await classes.ListBookingsAsync(sessionId, cancellationToken)).Any(b => b.CustomerPhone == phone && b.Status != ClassBookingStatus.Canceled))
            {
                return SchedulingErrors.AlreadyBooked;
            }

            var created = ClassBooking.Create(tenant.RequireTenantId(), sessionId, customerName, customerPhone, session.TakeSpot(), source, clock.UtcNow);
            if (created.IsFailure)
            {
                return created.Error;
            }

            classes.Add(created.Value);
            if (await classes.TrySaveAsync(cancellationToken))
            {
                return created.Value;
            }
        }

        return SchedulingErrors.SlotTaken;
    }
}

/// <summary>Libera a vaga e passa para o primeiro da lista de espera, avisando por WhatsApp.</summary>
internal sealed class ClassSpotReleaser(IClassRepository classes, INotificationsService notifications)
{
    public async Task<Result> ReleaseAsync(ClassSession session, CancellationToken cancellationToken)
    {
        session.ReleaseSpot();
        var next = (await classes.ListBookingsAsync(session.Id, cancellationToken)).Where(b => b.Status == ClassBookingStatus.Waitlisted).OrderBy(b => b.BookedAt).FirstOrDefault();
        if (next is not null && session.TakeSpot())
        {
            next.Promote();
        }

        if (!await classes.TrySaveAsync(cancellationToken))
        {
            return Error.Conflict("scheduling.class_busy", "A aula acabou de mudar. Tente de novo.");
        }

        if (next is { Status: ClassBookingStatus.Booked })
        {
            var local = SchedulingSettings.ToLocal(session.StartAt);
            var recipient = next.CustomerPhone.Length <= 11 ? "+55" + next.CustomerPhone : "+" + next.CustomerPhone;
            await notifications.EnqueueAsync(new SendNotificationRequest("WhatsApp", recipient, null,
                $"Olá, {next.CustomerName.Split(' ')[0]}! Abriu uma vaga e ela é sua: {session.Name} em {local:dd/MM} às {local:HH:mm}.", "class_booking", next.Id), cancellationToken);
        }

        return Result.Success();
    }
}

public sealed record ListClassSessionsQuery(DateTimeOffset From, DateTimeOffset To) : IQuery<IReadOnlyList<ClassSessionDto>>;

internal sealed class ListClassSessionsHandler(IClassRepository classes) : IQueryHandler<ListClassSessionsQuery, IReadOnlyList<ClassSessionDto>>
{
    public async Task<Result<IReadOnlyList<ClassSessionDto>>> Handle(ListClassSessionsQuery r, CancellationToken cancellationToken)
    {
        var to = r.To > r.From.AddDays(62) ? r.From.AddDays(62) : r.To;
        var sessions = await classes.ListSessionsAsync(r.From, to, cancellationToken);
        var waiting = await classes.CountWaitlistedAsync(sessions.Select(s => s.Id).ToList(), cancellationToken);
        return Result.Success<IReadOnlyList<ClassSessionDto>>(sessions.OrderBy(s => s.StartAt).Select(s => ClassMapping.ToDto(s, waiting.GetValueOrDefault(s.Id))).ToList());
    }
}

/// <summary>Cria a aula e, com <c>RepeatWeeks</c>, a grade semanal (mesmo horário local). Pula semanas em que o instrutor já está ocupado.</summary>
public sealed record CreateClassSessionsCommand(Guid ServiceItemId, Guid ProfessionalId, Guid? ResourceId, DateTimeOffset StartAt, int DurationMinutes, int Capacity, int RepeatWeeks = 1) : ICommand<CreatedClassesDto>;

internal sealed class CreateClassSessionsHandler(IClassRepository classes, ISchedulingRepository scheduling, ServicePricing pricing, ITenantContext tenant) : ICommandHandler<CreateClassSessionsCommand, CreatedClassesDto>
{
    public async Task<Result<CreatedClassesDto>> Handle(CreateClassSessionsCommand r, CancellationToken cancellationToken)
    {
        if (r.RepeatWeeks is < 1 or > 26)
        {
            return Error.Validation("scheduling.invalid_recurrence", "Repita a aula de 1 a 26 semanas.");
        }

        if ((await scheduling.ListProfessionalsAsync(cancellationToken)).All(p => p.Id != r.ProfessionalId)
            || (r.ResourceId is { } res && (await scheduling.ListResourcesAsync(cancellationToken)).All(x => x.Id != res)))
        {
            return SchedulingErrors.NotFound;
        }

        var item = await pricing.PriceAsync(r.ServiceItemId, cancellationToken);
        if (item.IsFailure)
        {
            return item.Error;
        }

        var created = new List<ClassSession>();
        var skipped = new List<DateTimeOffset>();
        for (var week = 0; week < r.RepeatWeeks; week++)
        {
            var start = SchedulingSettings.FromLocal(SchedulingSettings.ToLocal(r.StartAt).AddDays(7 * week));
            var session = ClassSession.Create(tenant.RequireTenantId(), r.ServiceItemId, item.Value.Name, r.ProfessionalId, r.ResourceId, start, r.DurationMinutes, r.Capacity);
            if (session.IsFailure)
            {
                return session.Error;
            }

            var end = session.Value.EndAt;
            var appointmentClash = (await scheduling.ListAppointmentsAsync(start.AddHours(-12), end, cancellationToken))
                .Any(a => a.Active && (a.ProfessionalId == r.ProfessionalId || (r.ResourceId is not null && a.ResourceId == r.ResourceId)) && a.StartAt < end && a.BlockedUntil > start);
            var classClash = (await classes.ListSessionsAsync(start.AddHours(-12), end, cancellationToken))
                .Any(c => c.Status == ClassSessionStatus.Scheduled && (c.ProfessionalId == r.ProfessionalId || (r.ResourceId is not null && c.ResourceId == r.ResourceId)) && c.StartAt < end && c.EndAt > start)
                || created.Any(c => c.StartAt < end && c.EndAt > start);
            if (appointmentClash || classClash)
            {
                skipped.Add(start);
                continue;
            }

            classes.Add(session.Value);
            created.Add(session.Value);
        }

        await classes.TrySaveAsync(cancellationToken);
        return new CreatedClassesDto(created.Select(c => ClassMapping.ToDto(c, 0)).ToList(), skipped);
    }
}

public sealed record CancelClassSessionCommand(Guid Id) : ICommand<ClassSessionDto>;

internal sealed class CancelClassSessionHandler(IClassRepository classes) : ICommandHandler<CancelClassSessionCommand, ClassSessionDto>
{
    public async Task<Result<ClassSessionDto>> Handle(CancelClassSessionCommand r, CancellationToken cancellationToken)
    {
        var session = await classes.GetSessionAsync(r.Id, cancellationToken);
        if (session is null)
        {
            return SchedulingErrors.NotFound;
        }

        var canceled = session.Cancel();
        if (canceled.IsFailure)
        {
            return canceled.Error;
        }

        foreach (var booking in (await classes.ListBookingsAsync(session.Id, cancellationToken)).Where(b => b.Status is ClassBookingStatus.Booked or ClassBookingStatus.Waitlisted))
        {
            booking.Cancel();
        }

        return await classes.TrySaveAsync(cancellationToken) ? ClassMapping.ToDto(session, 0) : Error.Conflict("scheduling.class_busy", "A aula acabou de mudar. Tente de novo.");
    }
}

public sealed record ListClassBookingsQuery(Guid SessionId) : IQuery<IReadOnlyList<ClassBookingDto>>;

internal sealed class ListClassBookingsHandler(IClassRepository classes) : IQueryHandler<ListClassBookingsQuery, IReadOnlyList<ClassBookingDto>>
{
    public async Task<Result<IReadOnlyList<ClassBookingDto>>> Handle(ListClassBookingsQuery r, CancellationToken cancellationToken)
    {
        if (await classes.GetSessionAsync(r.SessionId, cancellationToken) is null)
        {
            return SchedulingErrors.NotFound;
        }

        return Result.Success<IReadOnlyList<ClassBookingDto>>((await classes.ListBookingsAsync(r.SessionId, cancellationToken)).OrderBy(b => b.Status == ClassBookingStatus.Canceled).ThenBy(b => b.BookedAt).Select(ClassMapping.ToDto).ToList());
    }
}

public sealed record BookClassCommand(Guid SessionId, string CustomerName, string CustomerPhone) : ICommand<ClassBookingDto>;

internal sealed class BookClassHandler(ClassBooker booker) : ICommandHandler<BookClassCommand, ClassBookingDto>
{
    public async Task<Result<ClassBookingDto>> Handle(BookClassCommand r, CancellationToken cancellationToken)
    {
        var booked = await booker.BookAsync(r.SessionId, r.CustomerName, r.CustomerPhone, "panel", cancellationToken);
        return booked.IsFailure ? booked.Error : ClassMapping.ToDto(booked.Value);
    }
}

/// <summary>Check-in: com pacote do serviço da aula, consome 1 crédito.</summary>
public sealed record CheckInClassBookingCommand(Guid BookingId) : ICommand<ClassBookingDto>;

internal sealed class CheckInClassBookingHandler(IClassRepository classes, ISchedulingRepository scheduling, IClock clock) : ICommandHandler<CheckInClassBookingCommand, ClassBookingDto>
{
    public async Task<Result<ClassBookingDto>> Handle(CheckInClassBookingCommand r, CancellationToken cancellationToken)
    {
        var booking = await classes.GetBookingAsync(r.BookingId, cancellationToken);
        var session = booking is null ? null : await classes.GetSessionAsync(booking.ClassSessionId, cancellationToken);
        if (booking is null || session is null)
        {
            return SchedulingErrors.NotFound;
        }

        var today = DateOnly.FromDateTime(SchedulingSettings.ToLocal(clock.UtcNow));
        var package = (await scheduling.ListPackagesAsync(booking.CustomerPhone, cancellationToken)).Where(p => p.Covers(session.ServiceItemId, today)).OrderBy(p => p.ExpiresOn ?? DateOnly.MaxValue).FirstOrDefault();
        var checkedIn = booking.CheckIn(clock.UtcNow, package?.Id);
        if (checkedIn.IsFailure)
        {
            return checkedIn.Error;
        }

        package?.Consume();
        await scheduling.SaveChangesAsync(cancellationToken);
        await classes.TrySaveAsync(cancellationToken);
        return ClassMapping.ToDto(booking);
    }
}

public sealed record CancelClassBookingCommand(Guid BookingId) : ICommand<ClassBookingDto>;

internal sealed class CancelClassBookingHandler(IClassRepository classes, ClassSpotReleaser releaser) : ICommandHandler<CancelClassBookingCommand, ClassBookingDto>
{
    public async Task<Result<ClassBookingDto>> Handle(CancelClassBookingCommand r, CancellationToken cancellationToken)
    {
        var booking = await classes.GetBookingAsync(r.BookingId, cancellationToken);
        var session = booking is null ? null : await classes.GetSessionAsync(booking.ClassSessionId, cancellationToken);
        if (booking is null || session is null)
        {
            return SchedulingErrors.NotFound;
        }

        var held = booking.Status == ClassBookingStatus.Booked;
        var canceled = booking.Cancel();
        if (canceled.IsFailure)
        {
            return canceled.Error;
        }

        var saved = held ? await releaser.ReleaseAsync(session, cancellationToken) : await classes.TrySaveAsync(cancellationToken) ? Result.Success() : Error.Conflict("scheduling.class_busy", "A aula acabou de mudar. Tente de novo.");
        return saved.IsFailure ? saved.Error : ClassMapping.ToDto(booking);
    }
}

// --- público (loja): grade das próximas aulas e reserva de vaga; empresa pelo domínio ---

public sealed record GetPublicClassesQuery : IQuery<IReadOnlyList<PublicClassDto>>;

internal sealed class GetPublicClassesHandler(IClassRepository classes, ISchedulingRepository scheduling, ITenantContext tenant, IClock clock) : IQueryHandler<GetPublicClassesQuery, IReadOnlyList<PublicClassDto>>
{
    public async Task<Result<IReadOnlyList<PublicClassDto>>> Handle(GetPublicClassesQuery r, CancellationToken cancellationToken)
    {
        if (!tenant.HasTenant)
        {
            return SchedulingErrors.NotFound;
        }

        var now = clock.UtcNow;
        var professionals = (await scheduling.ListProfessionalsAsync(cancellationToken)).ToDictionary(p => p.Id, p => p.Name);
        IReadOnlyList<PublicClassDto> list = (await classes.ListSessionsAsync(now, now.AddDays(14), cancellationToken))
            .Where(s => s.Status == ClassSessionStatus.Scheduled && s.StartAt > now)
            .OrderBy(s => s.StartAt)
            .Select(s => new PublicClassDto(s.Id, s.Name, professionals.GetValueOrDefault(s.ProfessionalId, string.Empty), s.StartAt, s.EndAt, s.SpotsLeft))
            .ToList();
        return Result.Success(list);
    }
}

public sealed record BookPublicClassCommand(Guid SessionId, string CustomerName, string CustomerPhone) : ICommand<PublicClassBookingDto>;

internal sealed class BookPublicClassHandler(ClassBooker booker) : ICommandHandler<BookPublicClassCommand, PublicClassBookingDto>
{
    public async Task<Result<PublicClassBookingDto>> Handle(BookPublicClassCommand r, CancellationToken cancellationToken)
    {
        var booked = await booker.BookAsync(r.SessionId, r.CustomerName, r.CustomerPhone, "online", cancellationToken);
        return booked.IsFailure ? booked.Error : new PublicClassBookingDto(booked.Value.Status.ToString());
    }
}
