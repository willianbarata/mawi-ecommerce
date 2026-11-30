using Orbe.Application.Abstractions;
using Orbe.Application.Messaging;
using Orbe.Modules.Files.Contracts;
using Orbe.Modules.Organization.Contracts;
using Orbe.Modules.ServiceOrders.Domain;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.Time;

namespace Orbe.Modules.ServiceOrders.Application;

// ============================================================
// Portas e DTOs do campo (F10-BE-09/11, F10-FE-06/07)
// ============================================================

public interface IServiceVisitRepository
{
    Task<IReadOnlyList<ServiceVisit>> ListAsync(DateTimeOffset from, DateTimeOffset to, Guid? technicianUserId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ServiceVisit>> ListByOrderAsync(Guid orderId, CancellationToken cancellationToken);

    Task<ServiceVisit?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> HasVisitAsync(Guid orderId, Guid technicianUserId, CancellationToken cancellationToken);

    void Add(ServiceVisit visit);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

/// <summary>PDFs da OS (gerador próprio, sem dependências): comprovante de entrada e relatório técnico.</summary>
public interface IServiceOrderDocuments
{
    byte[] Receipt(ServiceOrder order, CompanyProfile? company, IReadOnlyList<ChecklistTemplate> templates);

    byte[] TechnicalReport(ServiceOrder order, IReadOnlyList<ServiceVisit> visits, CompanyProfile? company, IReadOnlyList<ChecklistTemplate> templates);
}

public sealed record ServiceVisitDto(Guid Id, Guid OrderId, long OrderNumber, string CustomerName, string? CustomerPhone, string? AssetLabel, string? Address, Guid TechnicianUserId,
    DateTimeOffset StartAt, DateTimeOffset EndAt, string Status, DateTimeOffset? CheckInAt, double? CheckInLatitude, double? CheckInLongitude,
    DateTimeOffset? CheckOutAt, double? CheckOutLatitude, double? CheckOutLongitude, string? Notes, string? SignedBy);

public sealed record ServiceOrderProofDto(Guid Id, int Version, Guid FileId, string? Note, string Status, DateTimeOffset SentAt, string? DecidedBy, string? Comment, DateTimeOffset? DecidedAt, string? Token);

public sealed record PublicProofDto(long Number, string CustomerName, int Version, string? Note, Uri? FileUrl, string ContentType, string Status);

public sealed record MyAgendaDto(IReadOnlyList<ServiceVisitDto> Visits, IReadOnlyList<ServiceOrderSummaryDto> Orders);

public sealed record TechnicianReportDto(Guid UserId, int Completed, int WorkedMinutes, int Visits);

public sealed record ServiceOrdersReportDto(int Opened, int Completed, int Delivered, int Canceled, int QuotesDecided, int QuotesApproved, decimal ApprovalRate, double AvgHoursToComplete,
    int WarrantyClaims, decimal WarrantyRate, decimal Revenue, IReadOnlyList<TechnicianReportDto> ByTechnician);

public sealed record ServiceOrderPdf(byte[] Content, string FileName);

internal static class FieldMapping
{
    public static ServiceVisitDto ToDto(ServiceVisit v) =>
        new(v.Id, v.OrderId, v.OrderNumber, v.CustomerName, v.CustomerPhone, v.AssetLabel, v.Address, v.TechnicianUserId, v.StartAt, v.EndAt, v.Status.ToString(),
            v.CheckInAt, v.CheckInLatitude, v.CheckInLongitude, v.CheckOutAt, v.CheckOutLatitude, v.CheckOutLongitude, v.Notes, v.SignedBy);

    public static ServiceOrderProofDto ToDto(ServiceOrderProof p) =>
        new(p.Id, p.Version, p.FileId, p.Note, p.Status.ToString(), p.SentAt, p.DecidedBy, p.Comment, p.DecidedAt, p.Status == ProofStatus.Pending ? p.Token : null);
}

/// <summary>Acesso do técnico (papel Técnico: serviceorders.own.*): OS em que é o responsável ou tem visita.</summary>
internal sealed class MyOrders(IServiceOrderRepository orders, IServiceVisitRepository visits, ICurrentUser user)
{
    public async Task<ServiceOrder?> GetAsync(Guid orderId, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } me)
        {
            return null;
        }

        var order = await orders.GetAsync(orderId, cancellationToken);
        return order is not null && (order.TechnicianUserId == me || await visits.HasVisitAsync(order.Id, me, cancellationToken)) ? order : null;
    }
}

// ============================================================
// Visitas (F10-BE-09)
// ============================================================

public sealed record ScheduleVisitCommand(Guid OrderId, Guid TechnicianUserId, DateTimeOffset StartAt, int DurationMinutes, string? Address) : ICommand<ServiceVisitDto>;

internal sealed class ScheduleVisitHandler(IServiceOrderRepository orders, IServiceVisitRepository visits, ITenantContext tenant) : ICommandHandler<ScheduleVisitCommand, ServiceVisitDto>
{
    public async Task<Result<ServiceVisitDto>> Handle(ScheduleVisitCommand r, CancellationToken cancellationToken)
    {
        var order = await orders.GetAsync(r.OrderId, cancellationToken);
        if (order is null)
        {
            return ServiceOrderErrors.NotFound;
        }

        var visit = ServiceVisit.Schedule(tenant.RequireTenantId(), order, r.TechnicianUserId, r.StartAt.ToUniversalTime(), r.DurationMinutes, r.Address);
        if (visit.IsFailure)
        {
            return visit.Error;
        }

        var sameDay = await visits.ListAsync(visit.Value.StartAt.AddHours(-12), visit.Value.EndAt.AddHours(12), r.TechnicianUserId, cancellationToken);
        if (sameDay.Any(v => v.Overlaps(visit.Value.StartAt, visit.Value.EndAt)))
        {
            return ServiceOrderErrors.VisitConflict;
        }

        visits.Add(visit.Value);
        await visits.SaveChangesAsync(cancellationToken);
        return FieldMapping.ToDto(visit.Value);
    }
}

public sealed record ListVisitsQuery(DateTimeOffset From, DateTimeOffset To, Guid? TechnicianUserId) : IQuery<IReadOnlyList<ServiceVisitDto>>;

internal sealed class ListVisitsHandler(IServiceVisitRepository visits) : IQueryHandler<ListVisitsQuery, IReadOnlyList<ServiceVisitDto>>
{
    public async Task<Result<IReadOnlyList<ServiceVisitDto>>> Handle(ListVisitsQuery r, CancellationToken cancellationToken)
    {
        if (r.To <= r.From || r.To - r.From > TimeSpan.FromDays(62))
        {
            return ServiceOrderErrors.InvalidVisit;
        }

        return Result.Success<IReadOnlyList<ServiceVisitDto>>((await visits.ListAsync(r.From, r.To, r.TechnicianUserId, cancellationToken)).OrderBy(v => v.StartAt).Select(FieldMapping.ToDto).ToList());
    }
}

/// <param name="Own">Pelo app do técnico: só a própria visita.</param>
public sealed record VisitCheckInCommand(Guid VisitId, double? Latitude, double? Longitude, bool Own = false) : ICommand<ServiceVisitDto>;

internal sealed class VisitCheckInHandler(IServiceVisitRepository visits, IServiceOrderRepository orders, ICurrentUser user, IClock clock) : ICommandHandler<VisitCheckInCommand, ServiceVisitDto>
{
    public async Task<Result<ServiceVisitDto>> Handle(VisitCheckInCommand r, CancellationToken cancellationToken)
    {
        var visit = await visits.GetAsync(r.VisitId, cancellationToken);
        if (visit is null || (r.Own && visit.TechnicianUserId != user.UserId))
        {
            return ServiceOrderErrors.NotFound;
        }

        var result = visit.CheckIn(r.Latitude, r.Longitude, clock.UtcNow);
        if (result.IsFailure)
        {
            return result.Error;
        }

        // Chegada ao cliente: OS liberada para execução entra em andamento.
        var order = await orders.GetAsync(visit.OrderId, cancellationToken);
        if (order is not null && (order.Status == ServiceOrderStatus.Approved || (!order.RequiresApproval && order.Status is ServiceOrderStatus.Open or ServiceOrderStatus.Diagnosing)))
        {
            order.ChangeStage(ServiceOrderStatus.InProgress, $"Check-in na visita de {visit.StartAt.ToOffset(TimeSpan.FromHours(-3)):dd/MM HH:mm}", clock.UtcNow, user.UserId);
            await orders.SaveChangesAsync(cancellationToken);
        }

        await visits.SaveChangesAsync(cancellationToken);
        return FieldMapping.ToDto(visit);
    }
}

public sealed record VisitCheckOutCommand(Guid VisitId, double? Latitude, double? Longitude, string? Notes, string? SignedBy, Guid? SignatureFileId, bool Own = false) : ICommand<ServiceVisitDto>;

internal sealed class VisitCheckOutHandler(IServiceVisitRepository visits, IFileQueries files, ICurrentUser user, IClock clock) : ICommandHandler<VisitCheckOutCommand, ServiceVisitDto>
{
    public async Task<Result<ServiceVisitDto>> Handle(VisitCheckOutCommand r, CancellationToken cancellationToken)
    {
        var visit = await visits.GetAsync(r.VisitId, cancellationToken);
        if (visit is null || (r.Own && visit.TechnicianUserId != user.UserId))
        {
            return ServiceOrderErrors.NotFound;
        }

        if (r.SignatureFileId is { } sig && !(await files.GetAsync([sig], cancellationToken)).Any(f => f.Id == sig && f.Purpose == "service_order_photo"))
        {
            return ServiceOrderErrors.ChecklistIncomplete;
        }

        var result = visit.CheckOut(r.Latitude, r.Longitude, r.Notes, r.SignedBy, r.SignatureFileId, clock.UtcNow);
        if (result.IsFailure)
        {
            return result.Error;
        }

        await visits.SaveChangesAsync(cancellationToken);
        return FieldMapping.ToDto(visit);
    }
}

public sealed record CancelVisitCommand(Guid VisitId) : ICommand<ServiceVisitDto>;

internal sealed class CancelVisitHandler(IServiceVisitRepository visits) : ICommandHandler<CancelVisitCommand, ServiceVisitDto>
{
    public async Task<Result<ServiceVisitDto>> Handle(CancelVisitCommand r, CancellationToken cancellationToken)
    {
        var visit = await visits.GetAsync(r.VisitId, cancellationToken);
        if (visit is null)
        {
            return ServiceOrderErrors.NotFound;
        }

        var result = visit.Cancel();
        if (result.IsFailure)
        {
            return result.Error;
        }

        await visits.SaveChangesAsync(cancellationToken);
        return FieldMapping.ToDto(visit);
    }
}

// ============================================================
// Arte/prova (projetos — F10-BE-11)
// ============================================================

public sealed record SendProofCommand(Guid OrderId, Guid FileId, string? Note) : ICommand<ServiceOrderDto>;

internal sealed class SendProofHandler(IServiceOrderRepository orders, IFileQueries files, CustomerNotices notices, IClock clock, IDispatcher dispatcher) : ICommandHandler<SendProofCommand, ServiceOrderDto>
{
    public async Task<Result<ServiceOrderDto>> Handle(SendProofCommand r, CancellationToken cancellationToken)
    {
        var order = await orders.GetAsync(r.OrderId, cancellationToken);
        var file = (await files.GetAsync([r.FileId], cancellationToken)).FirstOrDefault(f => f.Id == r.FileId);
        if (order is null || file is null || file.Purpose is not ("attachment" or "service_order_photo" or "document"))
        {
            return ServiceOrderErrors.NotFound;
        }

        var sent = order.SendProof(file.Id, r.Note, clock.UtcNow);
        if (sent.IsFailure)
        {
            return sent.Error;
        }

        await orders.SaveChangesAsync(cancellationToken);
        await notices.SendAsync(order, "service_order_proof", baseUrl =>
            $"Olá, {CustomerNotices.FirstName(order)}! A arte/prova v{sent.Value.Version} da OS {order.Number} está pronta para sua aprovação: {baseUrl}/arte/{sent.Value.Token}", cancellationToken);
        return await dispatcher.Send(new GetServiceOrderQuery(order.Id), cancellationToken);
    }
}

public sealed record GetPublicProofQuery(string Token) : IQuery<PublicProofDto>;

internal sealed class GetPublicProofHandler(IServiceOrderRepository orders, IFileQueries files) : IQueryHandler<GetPublicProofQuery, PublicProofDto>
{
    public async Task<Result<PublicProofDto>> Handle(GetPublicProofQuery r, CancellationToken cancellationToken)
    {
        var order = string.IsNullOrWhiteSpace(r.Token) || r.Token.Length != 32 ? null : await orders.GetByProofTokenAsync(r.Token.ToLowerInvariant(), cancellationToken);
        var proof = order?.ProofByToken(r.Token.ToLowerInvariant());
        if (order is null || proof is null)
        {
            return ServiceOrderErrors.NotFound;
        }

        var file = (await files.GetAsync([proof.FileId], cancellationToken)).FirstOrDefault();
        return new PublicProofDto(order.Number, CustomerNotices.FirstName(order), proof.Version, proof.Note, file?.Url, file?.ContentType ?? "application/octet-stream", proof.Status.ToString());
    }
}

public sealed record DecidePublicProofCommand(string Token, bool Approve, string Name, string? Comment) : ICommand;

internal sealed class DecidePublicProofHandler(IServiceOrderRepository orders, IClock clock) : ICommandHandler<DecidePublicProofCommand>
{
    public async Task<Result> Handle(DecidePublicProofCommand r, CancellationToken cancellationToken)
    {
        var token = (r.Token ?? string.Empty).ToLowerInvariant();
        var order = token.Length != 32 ? null : await orders.GetByProofTokenAsync(token, cancellationToken);
        if (order is null)
        {
            return ServiceOrderErrors.NotFound;
        }

        var decided = order.DecideProof(token, r.Approve, r.Name, r.Comment, clock.UtcNow);
        if (decided.IsFailure)
        {
            return decided.Error;
        }

        await orders.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

// ============================================================
// App do técnico (F10-FE-06): agenda, OS e ações só do que é dele
// ============================================================

public sealed record GetMyAgendaQuery(DateTimeOffset From, DateTimeOffset To) : IQuery<MyAgendaDto>;

internal sealed class GetMyAgendaHandler(IServiceOrderRepository orders, IServiceVisitRepository visits, ICurrentUser user) : IQueryHandler<GetMyAgendaQuery, MyAgendaDto>
{
    public async Task<Result<MyAgendaDto>> Handle(GetMyAgendaQuery r, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } me || r.To <= r.From || r.To - r.From > TimeSpan.FromDays(31))
        {
            return ServiceOrderErrors.InvalidVisit;
        }

        var myVisits = (await visits.ListAsync(r.From, r.To, me, cancellationToken)).OrderBy(v => v.StartAt).ToList();
        var assigned = (await orders.SearchAsync(null, me, null, null, null, 200, cancellationToken))
            .Where(o => o.Status is not (ServiceOrderStatus.Delivered or ServiceOrderStatus.Closed or ServiceOrderStatus.Canceled or ServiceOrderStatus.Rejected)).ToList();
        return new MyAgendaDto(myVisits.Select(FieldMapping.ToDto).ToList(), assigned.OrderBy(o => o.DueAt ?? DateTimeOffset.MaxValue).Select(ServiceOrderMapping.ToSummary).ToList());
    }
}

public sealed record GetMyServiceOrderQuery(Guid Id) : IQuery<ServiceOrderDto>;

internal sealed class GetMyServiceOrderHandler(MyOrders mine, ServiceOrderDetails details) : IQueryHandler<GetMyServiceOrderQuery, ServiceOrderDto>
{
    public async Task<Result<ServiceOrderDto>> Handle(GetMyServiceOrderQuery r, CancellationToken cancellationToken) =>
        await mine.GetAsync(r.Id, cancellationToken) is { } order ? await details.BuildAsync(order, cancellationToken) : ServiceOrderErrors.NotYours;
}

/// <summary>Ações do técnico na própria OS (checklist, peça usada, horas e etapa de execução) — reaproveita as regras do painel.</summary>
public sealed record MyServiceOrderActionCommand(Guid OrderId, string Action, Guid? TargetId, IReadOnlyDictionary<string, string>? Answers, string? SignedBy, string? Status) : ICommand<ServiceOrderDto>;

internal sealed class MyServiceOrderActionHandler(MyOrders mine, IDispatcher dispatcher) : ICommandHandler<MyServiceOrderActionCommand, ServiceOrderDto>
{
    private static readonly string[] TechnicianStages = [nameof(ServiceOrderStatus.InProgress), nameof(ServiceOrderStatus.WaitingParts), nameof(ServiceOrderStatus.Completed)];

    public async Task<Result<ServiceOrderDto>> Handle(MyServiceOrderActionCommand r, CancellationToken cancellationToken)
    {
        if (await mine.GetAsync(r.OrderId, cancellationToken) is null)
        {
            return ServiceOrderErrors.NotYours;
        }

        Result<ServiceOrderDto> result = r.Action switch
        {
            "checklist" when r.TargetId is { } template => await dispatcher.Send(new SaveServiceOrderChecklistCommand(r.OrderId, template, r.Answers, r.SignedBy), cancellationToken),
            "apply" when r.TargetId is { } item => await dispatcher.Send(new ApplyServiceOrderPartCommand(r.OrderId, item), cancellationToken),
            "timer-start" => await dispatcher.Send(new ServiceOrderTimerCommand(r.OrderId, true), cancellationToken),
            "timer-stop" => await dispatcher.Send(new ServiceOrderTimerCommand(r.OrderId, false), cancellationToken),
            "stage" when TechnicianStages.Contains(r.Status, StringComparer.OrdinalIgnoreCase) => await dispatcher.Send(new ChangeServiceOrderStageCommand(r.OrderId, r.Status!, null), cancellationToken),
            _ => ServiceOrderErrors.InvalidTransition,
        };
        return result;
    }
}

// ============================================================
// Relatórios (F10-FE-07) e PDFs (comprovante e relatório técnico)
// ============================================================

public sealed record ServiceOrdersReportQuery(DateOnly From, DateOnly To) : IQuery<ServiceOrdersReportDto>;

internal sealed class ServiceOrdersReportHandler(IServiceOrderRepository orders, IServiceVisitRepository visits, IClock clock) : IQueryHandler<ServiceOrdersReportQuery, ServiceOrdersReportDto>
{
    public async Task<Result<ServiceOrdersReportDto>> Handle(ServiceOrdersReportQuery r, CancellationToken cancellationToken)
    {
        if (r.To < r.From || r.To.DayNumber - r.From.DayNumber > 366)
        {
            return Error.Validation("serviceorders.invalid_period", "Período de até 1 ano.");
        }

        var from = new DateTimeOffset(r.From.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(-3)).ToUniversalTime();
        var to = new DateTimeOffset(r.To.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(-3)).ToUniversalTime();
        var list = await orders.ListOpenedBetweenAsync(from, to, cancellationToken);
        var now = clock.UtcNow;
        var completed = list.Where(o => o.CompletedAt is not null).ToList();
        var decided = list.Where(o => o.DecidedAt is not null && o.RequiresApproval).ToList();
        var approved = decided.Count(o => o.Items.Any(i => i.Status == ServiceOrderItemStatus.Approved));
        var original = list.Count(o => !o.IsWarranty);
        var claims = list.Count(o => o.IsWarranty);
        var fieldVisits = await visits.ListAsync(from, to, null, cancellationToken);
        var technicians = list.Where(o => o.TechnicianUserId is not null).Select(o => o.TechnicianUserId!.Value)
            .Concat(list.SelectMany(o => o.TimeEntries.Select(t => t.UserId))).Concat(fieldVisits.Select(v => v.TechnicianUserId)).Distinct();
        var byTech = technicians.Select(u => new TechnicianReportDto(u,
                completed.Count(o => o.TechnicianUserId == u),
                list.SelectMany(o => o.TimeEntries).Where(t => t.UserId == u).Sum(t => t.Minutes(now)),
                fieldVisits.Count(v => v.TechnicianUserId == u && v.Status == VisitStatus.Done)))
            .OrderByDescending(x => x.Completed).ToList();

        return new ServiceOrdersReportDto(
            list.Count, completed.Count, list.Count(o => o.DeliveredAt is not null), list.Count(o => o.Status == ServiceOrderStatus.Canceled),
            decided.Count, approved, decided.Count == 0 ? 0 : Math.Round(approved * 100m / decided.Count, 1),
            completed.Count == 0 ? 0 : Math.Round(completed.Average(o => (o.CompletedAt!.Value - o.OpenedAt).TotalHours), 1),
            claims, original == 0 ? 0 : Math.Round(claims * 100m / original, 1),
            list.Where(o => o.DeliveredAt is not null).Sum(o => o.Total + o.StorageFee), byTech);
    }
}

/// <param name="Kind">"receipt" (comprovante de entrada) ou "report" (relatório técnico).</param>
public sealed record ServiceOrderPdfQuery(Guid Id, string Kind, bool Own = false) : IQuery<ServiceOrderPdf>;

internal sealed class ServiceOrderPdfHandler(IServiceOrderRepository orders, IServiceVisitRepository visits, MyOrders mine, IServiceOrderDocuments documents, IOrganizationQueries organization, ITenantContext tenant)
    : IQueryHandler<ServiceOrderPdfQuery, ServiceOrderPdf>
{
    public async Task<Result<ServiceOrderPdf>> Handle(ServiceOrderPdfQuery r, CancellationToken cancellationToken)
    {
        var order = r.Own ? await mine.GetAsync(r.Id, cancellationToken) : await orders.GetAsync(r.Id, cancellationToken);
        if (order is null)
        {
            return ServiceOrderErrors.NotFound;
        }

        var company = await organization.GetCompanyProfileAsync(tenant.EstablishmentId, cancellationToken);
        var templates = await orders.ListChecklistTemplatesAsync(cancellationToken);
        return r.Kind == "report"
            ? new ServiceOrderPdf(documents.TechnicalReport(order, await visits.ListByOrderAsync(order.Id, cancellationToken), company, templates), $"relatorio-tecnico-os-{order.Number}.pdf")
            : new ServiceOrderPdf(documents.Receipt(order, company, templates), $"comprovante-os-{order.Number}.pdf");
    }
}
