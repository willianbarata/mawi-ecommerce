using Orbe.Application.Abstractions;
using Orbe.Application.Messaging;
using Orbe.Modules.Scheduling.Domain;
using Orbe.SharedKernel.Results;

namespace Orbe.Modules.Scheduling.Application;

// ============================================================
// App do profissional (F9-FE-07): só a própria agenda, ficha/evolução dos próprios atendimentos e as próprias comissões.
// O profissional é o cadastro vinculado ao usuário logado (Professional.UserId). Agendamento de outro → 404.
// ============================================================

public sealed record MyProfessionalDto(Guid Id, string Name, decimal CommissionPercent);

/// <summary>Resolve o profissional do usuário logado e confere se o agendamento é dele.</summary>
internal sealed class MyProfessional(ISchedulingRepository repository, ICurrentUser user)
{
    public async Task<Professional?> GetAsync(CancellationToken cancellationToken) =>
        user.UserId is { } id ? (await repository.ListProfessionalsAsync(cancellationToken)).FirstOrDefault(p => p.UserId == id && p.IsActive) : null;

    public async Task<Result<Appointment>> OwnAppointmentAsync(Guid appointmentId, CancellationToken cancellationToken)
    {
        var me = await GetAsync(cancellationToken);
        var appointment = me is null ? null : await repository.GetAppointmentAsync(appointmentId, cancellationToken);
        return appointment is null || appointment.ProfessionalId != me!.Id ? SchedulingErrors.NotFound : appointment;
    }
}

public sealed record GetMyProfessionalQuery : IQuery<MyProfessionalDto>;

internal sealed class GetMyProfessionalHandler(MyProfessional mine) : IQueryHandler<GetMyProfessionalQuery, MyProfessionalDto>
{
    public async Task<Result<MyProfessionalDto>> Handle(GetMyProfessionalQuery r, CancellationToken cancellationToken) =>
        await mine.GetAsync(cancellationToken) is { } p ? new MyProfessionalDto(p.Id, p.Name, p.CommissionPercent) : SchedulingErrors.NotFound;
}

public sealed record GetMyCalendarQuery(DateTimeOffset From, DateTimeOffset To) : IQuery<IReadOnlyList<AppointmentDto>>;

internal sealed class GetMyCalendarHandler(MyProfessional mine, IDispatcher dispatcher) : IQueryHandler<GetMyCalendarQuery, IReadOnlyList<AppointmentDto>>
{
    public async Task<Result<IReadOnlyList<AppointmentDto>>> Handle(GetMyCalendarQuery r, CancellationToken cancellationToken) =>
        await mine.GetAsync(cancellationToken) is { } p ? await dispatcher.Send(new GetCalendarQuery(r.From, r.To, p.Id), cancellationToken) : SchedulingErrors.NotFound;
}

/// <summary>O profissional marca chegada e início do próprio atendimento (concluir/cobrar continua com a recepção).</summary>
public sealed record ChangeMyAppointmentStatusCommand(Guid Id, string Action) : ICommand<AppointmentDto>;

internal sealed class ChangeMyAppointmentStatusHandler(MyProfessional mine, IDispatcher dispatcher) : ICommandHandler<ChangeMyAppointmentStatusCommand, AppointmentDto>
{
    public async Task<Result<AppointmentDto>> Handle(ChangeMyAppointmentStatusCommand r, CancellationToken cancellationToken)
    {
        if (r.Action is not ("check-in" or "start"))
        {
            return SchedulingErrors.InvalidTransition;
        }

        var own = await mine.OwnAppointmentAsync(r.Id, cancellationToken);
        return own.IsFailure ? own.Error : await dispatcher.Send(new ChangeAppointmentStatusCommand(r.Id, r.Action, null), cancellationToken);
    }
}

public sealed record GetMyAppointmentFormsQuery(Guid AppointmentId) : IQuery<AppointmentFormsDto>;

internal sealed class GetMyAppointmentFormsHandler(MyProfessional mine, IDispatcher dispatcher) : IQueryHandler<GetMyAppointmentFormsQuery, AppointmentFormsDto>
{
    public async Task<Result<AppointmentFormsDto>> Handle(GetMyAppointmentFormsQuery r, CancellationToken cancellationToken)
    {
        var own = await mine.OwnAppointmentAsync(r.AppointmentId, cancellationToken);
        return own.IsFailure ? own.Error : await dispatcher.Send(new GetAppointmentFormsQuery(r.AppointmentId), cancellationToken);
    }
}

public sealed record ListMyServiceRecordsQuery(Guid AppointmentId) : IQuery<IReadOnlyList<ServiceRecordDto>>;

internal sealed class ListMyServiceRecordsHandler(MyProfessional mine, IDispatcher dispatcher) : IQueryHandler<ListMyServiceRecordsQuery, IReadOnlyList<ServiceRecordDto>>
{
    public async Task<Result<IReadOnlyList<ServiceRecordDto>>> Handle(ListMyServiceRecordsQuery r, CancellationToken cancellationToken)
    {
        var own = await mine.OwnAppointmentAsync(r.AppointmentId, cancellationToken);
        return own.IsFailure ? own.Error : await dispatcher.Send(new ListServiceRecordsQuery(r.AppointmentId), cancellationToken);
    }
}

public sealed record AddMyServiceRecordCommand(Guid AppointmentId, string? Notes, IReadOnlyList<Guid>? PhotoFileIds = null) : ICommand<ServiceRecordDto>;

internal sealed class AddMyServiceRecordHandler(MyProfessional mine, IDispatcher dispatcher) : ICommandHandler<AddMyServiceRecordCommand, ServiceRecordDto>
{
    public async Task<Result<ServiceRecordDto>> Handle(AddMyServiceRecordCommand r, CancellationToken cancellationToken)
    {
        var own = await mine.OwnAppointmentAsync(r.AppointmentId, cancellationToken);
        return own.IsFailure ? own.Error : await dispatcher.Send(new AddServiceRecordCommand(r.AppointmentId, r.Notes, r.PhotoFileIds), cancellationToken);
    }
}

public sealed record GetMyCommissionsQuery(DateOnly From, DateOnly To) : IQuery<CommissionStatementDto>;

internal sealed class GetMyCommissionsHandler(MyProfessional mine, IDispatcher dispatcher) : IQueryHandler<GetMyCommissionsQuery, CommissionStatementDto>
{
    public async Task<Result<CommissionStatementDto>> Handle(GetMyCommissionsQuery r, CancellationToken cancellationToken) =>
        await mine.GetAsync(cancellationToken) is { } p ? await dispatcher.Send(new GetCommissionStatementQuery(p.Id, r.From, r.To), cancellationToken) : SchedulingErrors.NotFound;
}
