using System.Text.Json;
using Orbe.Application.Abstractions;
using Orbe.Application.Messaging;
using Orbe.Modules.Files.Contracts;
using Orbe.Modules.Scheduling.Domain;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.Time;

namespace Orbe.Modules.Scheduling.Application;

// ============================================================
// Fichas/anamnese e evolução — dados sensíveis (F9-BE-10)
// Respostas e anotações ficam cifradas em coluna (AES-GCM, contexto = empresa); toda leitura no painel é auditada.
// ============================================================

public interface IRecordsRepository
{
    Task<IReadOnlyList<FormTemplate>> ListTemplatesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<FormResponse>> ListResponsesAsync(Guid? appointmentId, string? phone, CancellationToken cancellationToken);

    Task<IReadOnlyList<ServiceRecord>> ListRecordsAsync(Guid? appointmentId, string? phone, CancellationToken cancellationToken);

    void Add<T>(T entity)
        where T : class;

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public sealed record FormTemplateDto(Guid Id, string Name, bool Sensitive, string? ConsentText, bool IsActive, IReadOnlyList<FormQuestion> Questions, IReadOnlyList<Guid> ServiceItemIds);

public sealed record FormResponseDto(Guid Id, Guid TemplateId, string TemplateName, Guid? AppointmentId, string CustomerName, DateTimeOffset SubmittedAt, string Source, bool Sensitive, DateTimeOffset? ConsentAt, IReadOnlyDictionary<string, string> Answers);

public sealed record RecordPhotoDto(Guid FileId, Uri? Url, Uri? ThumbUrl);

public sealed record ServiceRecordDto(Guid Id, Guid AppointmentId, Guid ProfessionalId, string CustomerName, DateTimeOffset RecordedAt, string Notes, IReadOnlyList<RecordPhotoDto> Photos);

public sealed record AppointmentFormsDto(IReadOnlyList<FormTemplateDto> Pending, IReadOnlyList<FormResponseDto> Responses);

public sealed record CustomerRecordsDto(IReadOnlyList<FormResponseDto> Responses, IReadOnlyList<ServiceRecordDto> Records);

public sealed record PublicFormDto(Guid TemplateId, string Name, bool Sensitive, string? ConsentText, IReadOnlyList<FormQuestion> Questions, bool Answered);

/// <summary>Cifra/decifra com o contexto da empresa e registra cada leitura na auditoria.</summary>
internal sealed class SensitiveRecords(ISensitiveDataProtector protector, ITenantContext tenant, IAuditLog audit, IFileQueries files)
{
    private string Context => $"scheduling:{tenant.RequireTenantId()}";

    public string Seal(string plaintext) => protector.Protect(plaintext, Context);

    public string Open(string sealedValue) => protector.Unprotect(sealedValue, Context) ?? string.Empty;

    public FormResponseDto ToDto(FormResponse r) =>
        new(r.Id, r.TemplateId, r.TemplateName, r.AppointmentId, r.CustomerName, r.SubmittedAt, r.Source, r.Sensitive, r.ConsentAt,
            JsonSerializer.Deserialize<Dictionary<string, string>>(Open(r.AnswersProtected) is { Length: > 0 } json ? json : "{}") ?? []);

    /// <summary>Evoluções decifradas com os links das fotos (assinados e temporários).</summary>
    public async Task<IReadOnlyList<ServiceRecordDto>> ToDtosAsync(IEnumerable<ServiceRecord> records, CancellationToken cancellationToken)
    {
        var list = records.ToList();
        var photos = (await files.GetAsync(list.SelectMany(r => r.PhotoFileIds), cancellationToken)).ToDictionary(f => f.Id);
        return list.Select(r => new ServiceRecordDto(r.Id, r.AppointmentId, r.ProfessionalId, r.CustomerName, r.RecordedAt, Open(r.NotesProtected),
            r.PhotoFileIds.Where(photos.ContainsKey).Select(id => new RecordPhotoDto(id, photos[id].Url, photos[id].Variants.OrderBy(v => v.Width).FirstOrDefault()?.Url ?? photos[id].Url)).ToList())).ToList();
    }

    /// <summary>Fotos aceitas na evolução: arquivos prontos da finalidade "clinical_photo" desta empresa (até 10).</summary>
    public async Task<bool> ValidPhotosAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return true;
        }

        if (ids.Count > 10)
        {
            return false;
        }

        var found = await files.GetAsync(ids, cancellationToken);
        return ids.Distinct().All(id => found.Any(f => f.Id == id && f.Ready && f.Purpose == "clinical_photo"));
    }

    public Task AuditReadAsync(string entityType, string entityId, string customerName, CancellationToken cancellationToken) =>
        audit.RecordAsync("scheduling.records.view", entityType, entityId, $"Leitura de ficha/evolução de {customerName}", null, cancellationToken);
}

internal static class FormMapping
{
    public static FormTemplateDto ToDto(FormTemplate t) => new(t.Id, t.Name, t.Sensitive, t.ConsentText, t.IsActive, t.Questions, t.ServiceItemIds);
}

/// <summary>Grava (ou substitui) a resposta da ficha de um agendamento — painel ou link do cliente.</summary>
internal sealed class FormSubmitter(IRecordsRepository records, SensitiveRecords sensitive, ITenantContext tenant, IClock clock)
{
    public async Task<Result> SubmitAsync(Appointment appointment, Guid templateId, IReadOnlyDictionary<string, string>? answers, bool consentAccepted, string source, CancellationToken cancellationToken)
    {
        var template = (await records.ListTemplatesAsync(cancellationToken)).FirstOrDefault(t => t.Id == templateId);
        if (template is null || !template.AppliesTo(appointment.ServiceItemId))
        {
            return SchedulingErrors.NotFound;
        }

        if (template.Sensitive && !consentAccepted)
        {
            return SchedulingErrors.ConsentRequired;
        }

        var clean = template.Validate(answers);
        if (clean.IsFailure)
        {
            return clean.Error;
        }

        var sealedAnswers = sensitive.Seal(JsonSerializer.Serialize(clean.Value));
        var existing = (await records.ListResponsesAsync(appointment.Id, null, cancellationToken)).FirstOrDefault(r => r.TemplateId == template.Id);
        if (existing is null)
        {
            records.Add(FormResponse.Create(tenant.RequireTenantId(), template, appointment.Id, appointment.CustomerName, appointment.CustomerPhone, sealedAnswers, consentAccepted, source, clock.UtcNow));
        }
        else
        {
            existing.Replace(template, sealedAnswers, consentAccepted, source, clock.UtcNow);
        }

        await records.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed record ListFormTemplatesQuery : IQuery<IReadOnlyList<FormTemplateDto>>;

internal sealed class ListFormTemplatesHandler(IRecordsRepository records) : IQueryHandler<ListFormTemplatesQuery, IReadOnlyList<FormTemplateDto>>
{
    public async Task<Result<IReadOnlyList<FormTemplateDto>>> Handle(ListFormTemplatesQuery r, CancellationToken cancellationToken) =>
        Result.Success<IReadOnlyList<FormTemplateDto>>((await records.ListTemplatesAsync(cancellationToken)).OrderBy(t => t.Name).Select(FormMapping.ToDto).ToList());
}

public sealed record SaveFormTemplateCommand(Guid? Id, string Name, bool Sensitive, string? ConsentText, IReadOnlyList<FormQuestion> Questions, IReadOnlyList<Guid>? ServiceItemIds, bool IsActive = true) : ICommand<FormTemplateDto>;

internal sealed class SaveFormTemplateHandler(IRecordsRepository records, ISchedulingRepository scheduling, ITenantContext tenant) : ICommandHandler<SaveFormTemplateCommand, FormTemplateDto>
{
    public async Task<Result<FormTemplateDto>> Handle(SaveFormTemplateCommand r, CancellationToken cancellationToken)
    {
        var services = r.ServiceItemIds ?? [];
        var known = (await scheduling.ListServicesAsync(cancellationToken)).Select(s => s.ItemId).ToHashSet();
        if (services.Any(id => !known.Contains(id)))
        {
            return SchedulingErrors.NotFound;
        }

        FormTemplate template;
        if (r.Id is { } id)
        {
            var found = (await records.ListTemplatesAsync(cancellationToken)).FirstOrDefault(t => t.Id == id);
            if (found is null)
            {
                return SchedulingErrors.NotFound;
            }

            var updated = found.Update(r.Name, r.Sensitive, r.ConsentText, r.Questions ?? [], services, r.IsActive);
            if (updated.IsFailure)
            {
                return updated.Error;
            }

            template = found;
        }
        else
        {
            var created = FormTemplate.Create(tenant.RequireTenantId(), r.Name, r.Sensitive, r.ConsentText, r.Questions ?? [], services);
            if (created.IsFailure)
            {
                return created.Error;
            }

            template = created.Value;
            records.Add(template);
        }

        await records.SaveChangesAsync(cancellationToken);
        return FormMapping.ToDto(template);
    }
}

/// <summary>Fichas do agendamento: as pendentes (do serviço, sem resposta) e as respondidas, decifradas. Leitura auditada.</summary>
public sealed record GetAppointmentFormsQuery(Guid AppointmentId) : IQuery<AppointmentFormsDto>;

internal sealed class GetAppointmentFormsHandler(ISchedulingRepository scheduling, IRecordsRepository records, SensitiveRecords sensitive) : IQueryHandler<GetAppointmentFormsQuery, AppointmentFormsDto>
{
    public async Task<Result<AppointmentFormsDto>> Handle(GetAppointmentFormsQuery r, CancellationToken cancellationToken)
    {
        var appointment = await scheduling.GetAppointmentAsync(r.AppointmentId, cancellationToken);
        if (appointment is null)
        {
            return SchedulingErrors.NotFound;
        }

        var responses = await records.ListResponsesAsync(appointment.Id, null, cancellationToken);
        var pending = (await records.ListTemplatesAsync(cancellationToken)).Where(t => t.AppliesTo(appointment.ServiceItemId) && responses.All(x => x.TemplateId != t.Id)).Select(FormMapping.ToDto).ToList();
        if (responses.Count > 0)
        {
            await sensitive.AuditReadAsync("Appointment", appointment.Id.ToString(), appointment.CustomerName, cancellationToken);
        }

        return new AppointmentFormsDto(pending, responses.OrderBy(x => x.SubmittedAt).Select(sensitive.ToDto).ToList());
    }
}

public sealed record SubmitAppointmentFormCommand(Guid AppointmentId, Guid TemplateId, IReadOnlyDictionary<string, string>? Answers, bool ConsentAccepted) : ICommand;

internal sealed class SubmitAppointmentFormHandler(ISchedulingRepository scheduling, FormSubmitter submitter) : ICommandHandler<SubmitAppointmentFormCommand>
{
    public async Task<Result> Handle(SubmitAppointmentFormCommand r, CancellationToken cancellationToken)
    {
        var appointment = await scheduling.GetAppointmentAsync(r.AppointmentId, cancellationToken);
        return appointment is null ? SchedulingErrors.NotFound : await submitter.SubmitAsync(appointment, r.TemplateId, r.Answers, r.ConsentAccepted, "panel", cancellationToken);
    }
}

public sealed record ListServiceRecordsQuery(Guid AppointmentId) : IQuery<IReadOnlyList<ServiceRecordDto>>;

internal sealed class ListServiceRecordsHandler(ISchedulingRepository scheduling, IRecordsRepository records, SensitiveRecords sensitive) : IQueryHandler<ListServiceRecordsQuery, IReadOnlyList<ServiceRecordDto>>
{
    public async Task<Result<IReadOnlyList<ServiceRecordDto>>> Handle(ListServiceRecordsQuery r, CancellationToken cancellationToken)
    {
        var appointment = await scheduling.GetAppointmentAsync(r.AppointmentId, cancellationToken);
        if (appointment is null)
        {
            return SchedulingErrors.NotFound;
        }

        var list = await records.ListRecordsAsync(appointment.Id, null, cancellationToken);
        if (list.Count > 0)
        {
            await sensitive.AuditReadAsync("Appointment", appointment.Id.ToString(), appointment.CustomerName, cancellationToken);
        }

        return Result.Success(await sensitive.ToDtosAsync(list.OrderBy(x => x.RecordedAt), cancellationToken));
    }
}

public sealed record AddServiceRecordCommand(Guid AppointmentId, string? Notes, IReadOnlyList<Guid>? PhotoFileIds = null) : ICommand<ServiceRecordDto>;

internal sealed class AddServiceRecordHandler(ISchedulingRepository scheduling, IRecordsRepository records, SensitiveRecords sensitive, ICurrentUser user, ITenantContext tenant, IClock clock) : ICommandHandler<AddServiceRecordCommand, ServiceRecordDto>
{
    public async Task<Result<ServiceRecordDto>> Handle(AddServiceRecordCommand r, CancellationToken cancellationToken)
    {
        var appointment = await scheduling.GetAppointmentAsync(r.AppointmentId, cancellationToken);
        if (appointment is null)
        {
            return SchedulingErrors.NotFound;
        }

        var photos = r.PhotoFileIds ?? [];
        var notes = r.Notes?.Trim() ?? string.Empty;
        if ((notes.Length == 0 && photos.Count == 0) || notes.Length > 5000)
        {
            return Error.Validation("scheduling.invalid_record", "Escreva a evolução (até 5.000 caracteres) ou envie fotos.");
        }

        if (!await sensitive.ValidPhotosAsync(photos, cancellationToken))
        {
            return Error.Validation("scheduling.invalid_photos", "Envie até 10 fotos pela própria ficha (fotos clínicas).");
        }

        var record = ServiceRecord.Create(tenant.RequireTenantId(), appointment, sensitive.Seal(notes), user.UserId, clock.UtcNow, photos);
        records.Add(record);
        await records.SaveChangesAsync(cancellationToken);
        return (await sensitive.ToDtosAsync([record], cancellationToken))[0];
    }
}

/// <summary>Histórico do cliente (todas as fichas e evoluções pelo celular). Leitura auditada.</summary>
public sealed record GetCustomerRecordsQuery(string Phone) : IQuery<CustomerRecordsDto>;

internal sealed class GetCustomerRecordsHandler(IRecordsRepository records, SensitiveRecords sensitive) : IQueryHandler<GetCustomerRecordsQuery, CustomerRecordsDto>
{
    public async Task<Result<CustomerRecordsDto>> Handle(GetCustomerRecordsQuery r, CancellationToken cancellationToken)
    {
        var phone = new string((r.Phone ?? string.Empty).Where(char.IsDigit).ToArray());
        if (phone.Length < 10)
        {
            return SchedulingErrors.CustomerRequired;
        }

        var responses = await records.ListResponsesAsync(null, phone, cancellationToken);
        var notes = await records.ListRecordsAsync(null, phone, cancellationToken);
        if (responses.Count + notes.Count > 0)
        {
            await sensitive.AuditReadAsync("Customer", phone, responses.FirstOrDefault()?.CustomerName ?? notes[0].CustomerName, cancellationToken);
        }

        return new CustomerRecordsDto(
            responses.OrderByDescending(x => x.SubmittedAt).Select(sensitive.ToDto).ToList(),
            await sensitive.ToDtosAsync(notes.OrderByDescending(x => x.RecordedAt), cancellationToken));
    }
}

// --- público: ficha pré-atendimento pelo link da reserva (nunca devolve respostas) ---

public sealed record GetPublicAppointmentFormsQuery(string Token) : IQuery<IReadOnlyList<PublicFormDto>>;

internal sealed class GetPublicAppointmentFormsHandler(ISchedulingRepository scheduling, IRecordsRepository records) : IQueryHandler<GetPublicAppointmentFormsQuery, IReadOnlyList<PublicFormDto>>
{
    public async Task<Result<IReadOnlyList<PublicFormDto>>> Handle(GetPublicAppointmentFormsQuery r, CancellationToken cancellationToken)
    {
        var appointment = string.IsNullOrWhiteSpace(r.Token) || r.Token.Length != 32 ? null : await scheduling.GetAppointmentByTokenAsync(r.Token.ToLowerInvariant(), cancellationToken);
        if (appointment is null)
        {
            return SchedulingErrors.NotFound;
        }

        var answered = (await records.ListResponsesAsync(appointment.Id, null, cancellationToken)).Select(x => x.TemplateId).ToHashSet();
        IReadOnlyList<PublicFormDto> list = (await records.ListTemplatesAsync(cancellationToken)).Where(t => t.AppliesTo(appointment.ServiceItemId))
            .OrderBy(t => t.Name).Select(t => new PublicFormDto(t.Id, t.Name, t.Sensitive, t.ConsentText, t.Questions, answered.Contains(t.Id))).ToList();
        return Result.Success(list);
    }
}

public sealed record SubmitPublicFormCommand(string Token, Guid TemplateId, IReadOnlyDictionary<string, string>? Answers, bool ConsentAccepted) : ICommand;

internal sealed class SubmitPublicFormHandler(ISchedulingRepository scheduling, FormSubmitter submitter) : ICommandHandler<SubmitPublicFormCommand>
{
    public async Task<Result> Handle(SubmitPublicFormCommand r, CancellationToken cancellationToken)
    {
        var appointment = string.IsNullOrWhiteSpace(r.Token) || r.Token.Length != 32 ? null : await scheduling.GetAppointmentByTokenAsync(r.Token.ToLowerInvariant(), cancellationToken);
        if (appointment is null)
        {
            return SchedulingErrors.NotFound;
        }

        if (appointment.Status is not (AppointmentStatus.Pending or AppointmentStatus.Scheduled or AppointmentStatus.Confirmed or AppointmentStatus.CheckedIn))
        {
            return SchedulingErrors.InvalidTransition;
        }

        return await submitter.SubmitAsync(appointment, r.TemplateId, r.Answers, r.ConsentAccepted, "online", cancellationToken);
    }
}
