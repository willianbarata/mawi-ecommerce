using Orbe.Application.Abstractions;
using Orbe.Application.Events;
using Orbe.Application.Messaging;
using Orbe.Modules.Customers.Contracts;
using Orbe.Modules.Files.Contracts;
using Orbe.Modules.Inventory.Contracts;
using Orbe.Modules.ServiceOrders.Domain;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.Time;

namespace Orbe.Modules.ServiceOrders.Application;

// ============================================================
// Garantia (F10-BE-07, RN-SO-03)
// ============================================================

/// <summary>Abre a OS de garantia vinculada à original (garantia vigente): sem orçamento a aprovar e itens cobertos sem custo.</summary>
public sealed record OpenWarrantyClaimCommand(Guid OrderId, string Report) : ICommand<ServiceOrderDto>;

internal sealed class OpenWarrantyClaimHandler(IServiceOrderRepository repository, ITenantContext tenant, ICurrentUser user, IClock clock, IDispatcher dispatcher) : ICommandHandler<OpenWarrantyClaimCommand, ServiceOrderDto>
{
    public async Task<Result<ServiceOrderDto>> Handle(OpenWarrantyClaimCommand r, CancellationToken cancellationToken)
    {
        var original = await repository.GetAsync(r.OrderId, cancellationToken);
        if (original is null)
        {
            return ServiceOrderErrors.NotFound;
        }

        var now = clock.UtcNow;
        if (!original.UnderWarranty(now))
        {
            return ServiceOrderErrors.NotUnderWarranty;
        }

        var type = (await repository.ListTypesAsync(cancellationToken)).FirstOrDefault(t => t.Id == original.TypeId)
            ?? (await repository.ListTypesAsync(cancellationToken)).First();
        var number = await repository.NextNumberAsync(cancellationToken);
        var opened = ServiceOrder.Open(tenant.RequireTenantId(), number, type, original.CustomerId, original.CustomerName, original.CustomerPhone, original.AssetId, original.AssetLabel,
            r.Report, ServiceOrderPriority.High, null, original.TechnicianUserId, user.UserId, now, new ServiceOrderOrigin("warranty", original.Id, original.Number));
        if (opened.IsFailure)
        {
            return opened.Error;
        }

        repository.Add(opened.Value);
        await repository.SaveChangesAsync(cancellationToken);
        return await dispatcher.Send(new GetServiceOrderQuery(opened.Value.Id), cancellationToken);
    }
}

// ============================================================
// Apontamento de horas (F10-BE-06)
// ============================================================

public sealed record ServiceOrderTimerCommand(Guid OrderId, bool Start) : ICommand<ServiceOrderDto>;

internal sealed class ServiceOrderTimerHandler(IServiceOrderRepository repository, ICurrentUser user, IClock clock, IDispatcher dispatcher) : ICommandHandler<ServiceOrderTimerCommand, ServiceOrderDto>
{
    public async Task<Result<ServiceOrderDto>> Handle(ServiceOrderTimerCommand r, CancellationToken cancellationToken)
    {
        var order = await repository.GetAsync(r.OrderId, cancellationToken);
        if (order is null || user.UserId is not { } userId)
        {
            return ServiceOrderErrors.NotFound;
        }

        var result = r.Start ? order.StartTimer(userId, clock.UtcNow) : order.StopTimer(userId, clock.UtcNow);
        if (result.IsFailure)
        {
            return result.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return await dispatcher.Send(new GetServiceOrderQuery(order.Id), cancellationToken);
    }
}

// ============================================================
// Checklists (F10-BE-03)
// ============================================================

public sealed record ListChecklistTemplatesQuery : IQuery<IReadOnlyList<ChecklistTemplateDto>>;

internal sealed class ListChecklistTemplatesHandler(IServiceOrderRepository repository) : IQueryHandler<ListChecklistTemplatesQuery, IReadOnlyList<ChecklistTemplateDto>>
{
    public async Task<Result<IReadOnlyList<ChecklistTemplateDto>>> Handle(ListChecklistTemplatesQuery r, CancellationToken cancellationToken) =>
        Result.Success<IReadOnlyList<ChecklistTemplateDto>>((await repository.ListChecklistTemplatesAsync(cancellationToken)).OrderBy(t => t.Stage).ThenBy(t => t.Name).Select(ServiceOrderMapping.ToDto).ToList());
}

public sealed record SaveChecklistTemplateCommand(Guid? Id, string Name, string Stage, IReadOnlyList<ChecklistFieldDto> Fields, IReadOnlyList<Guid>? TypeIds, bool IsActive = true) : ICommand<ChecklistTemplateDto>;

internal sealed class SaveChecklistTemplateHandler(IServiceOrderRepository repository, ITenantContext tenant) : ICommandHandler<SaveChecklistTemplateCommand, ChecklistTemplateDto>
{
    public async Task<Result<ChecklistTemplateDto>> Handle(SaveChecklistTemplateCommand r, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<ChecklistStage>(r.Stage, true, out var stage))
        {
            return ServiceOrderErrors.InvalidChecklist;
        }

        var fields = new List<ChecklistField>();
        foreach (var f in r.Fields ?? [])
        {
            if (!Enum.TryParse<ChecklistFieldType>(f.Type, true, out var type))
            {
                return ServiceOrderErrors.InvalidChecklist;
            }

            fields.Add(new ChecklistField(f.Key ?? string.Empty, f.Label ?? string.Empty, type, f.Required));
        }

        var types = await repository.ListTypesAsync(cancellationToken);
        if ((r.TypeIds ?? []).Any(id => types.All(t => t.Id != id)))
        {
            return ServiceOrderErrors.NotFound;
        }

        ChecklistTemplate template;
        if (r.Id is { } id)
        {
            var found = (await repository.ListChecklistTemplatesAsync(cancellationToken)).FirstOrDefault(t => t.Id == id);
            if (found is null)
            {
                return ServiceOrderErrors.NotFound;
            }

            var updated = found.Update(r.Name, stage, fields, r.TypeIds, r.IsActive);
            if (updated.IsFailure)
            {
                return updated.Error;
            }

            template = found;
        }
        else
        {
            var created = ChecklistTemplate.Create(tenant.RequireTenantId(), r.Name, stage, fields, r.TypeIds);
            if (created.IsFailure)
            {
                return created.Error;
            }

            template = created.Value;
            repository.Add(template);
        }

        await repository.SaveChangesAsync(cancellationToken);
        return ServiceOrderMapping.ToDto(template);
    }
}

/// <summary>Preenche o checklist na OS; fotos e assinatura são arquivos "service_order_photo" desta empresa.</summary>
public sealed record SaveServiceOrderChecklistCommand(Guid OrderId, Guid TemplateId, IReadOnlyDictionary<string, string>? Answers, string? SignedBy) : ICommand<ServiceOrderDto>;

internal sealed class SaveServiceOrderChecklistHandler(IServiceOrderRepository repository, IFileQueries files, ICurrentUser user, IClock clock, IDispatcher dispatcher) : ICommandHandler<SaveServiceOrderChecklistCommand, ServiceOrderDto>
{
    public async Task<Result<ServiceOrderDto>> Handle(SaveServiceOrderChecklistCommand r, CancellationToken cancellationToken)
    {
        var order = await repository.GetAsync(r.OrderId, cancellationToken);
        var template = (await repository.ListChecklistTemplatesAsync(cancellationToken)).FirstOrDefault(t => t.Id == r.TemplateId);
        if (order is null || template is null || !template.AppliesTo(order.TypeId))
        {
            return ServiceOrderErrors.NotFound;
        }

        var answers = r.Answers ?? new Dictionary<string, string>();
        var fileIds = template.FileIds(answers);
        if (fileIds.Count > 0)
        {
            var found = await files.GetAsync(fileIds, cancellationToken);
            if (!fileIds.All(id => found.Any(f => f.Id == id && f.Purpose == "service_order_photo")))
            {
                return ServiceOrderErrors.ChecklistIncomplete;
            }
        }

        var saved = order.SaveChecklist(template, answers, r.SignedBy, clock.UtcNow, user.UserId);
        if (saved.IsFailure)
        {
            return saved.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return await dispatcher.Send(new GetServiceOrderQuery(order.Id), cancellationToken);
    }
}

// ============================================================
// Configurações (armazenagem, avisos, chamados)
// ============================================================

public sealed record GetServiceOrdersSettingsQuery : IQuery<ServiceOrdersSettingsDto>;

internal sealed class GetServiceOrdersSettingsHandler(ServiceOrdersSettingsProvider settings, IServiceOrderRepository repository) : IQueryHandler<GetServiceOrdersSettingsQuery, ServiceOrdersSettingsDto>
{
    public async Task<Result<ServiceOrdersSettingsDto>> Handle(GetServiceOrdersSettingsQuery r, CancellationToken cancellationToken)
    {
        var s = await settings.GetAsync(cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        return ServiceOrderMapping.ToDto(s);
    }
}

public sealed record UpdateServiceOrdersSettingsCommand(int StorageGraceDays, decimal StorageFeePerDay, bool ReadyNotice, bool PublicRequests) : ICommand<ServiceOrdersSettingsDto>;

internal sealed class UpdateServiceOrdersSettingsHandler(ServiceOrdersSettingsProvider settings, IServiceOrderRepository repository) : ICommandHandler<UpdateServiceOrdersSettingsCommand, ServiceOrdersSettingsDto>
{
    public async Task<Result<ServiceOrdersSettingsDto>> Handle(UpdateServiceOrdersSettingsCommand r, CancellationToken cancellationToken)
    {
        var s = await settings.GetAsync(cancellationToken);
        var updated = s.Update(r.StorageGraceDays, r.StorageFeePerDay, r.ReadyNotice, r.PublicRequests);
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return ServiceOrderMapping.ToDto(s);
    }
}

/// <summary>Lembrete de retirada para OS concluídas há mais que a carência (aviso de armazenagem — F10-BE-07).</summary>
/// <param name="OnlyDue">Pela rotina diária: avisa no dia em que vence a carência e depois a cada 7 dias (sem repetir todo dia).</param>
public sealed record SendStorageNoticesCommand(bool OnlyDue = false) : ICommand<int>;

internal sealed class SendStorageNoticesHandler(IServiceOrderRepository repository, ServiceOrdersSettingsProvider settings, CustomerNotices notices, IClock clock) : ICommandHandler<SendStorageNoticesCommand, int>
{
    public async Task<Result<int>> Handle(SendStorageNoticesCommand r, CancellationToken cancellationToken)
    {
        var s = await settings.GetAsync(cancellationToken);
        var now = clock.UtcNow;
        var waiting = (await repository.SearchAsync(ServiceOrderStatus.Completed, null, null, null, null, 500, cancellationToken))
            .Where(o => o.CompletedAt is { } done && (now - done).TotalDays >= s.StorageGraceDays
                && (!r.OnlyDue || ((int)Math.Floor((now - done).TotalDays) - s.StorageGraceDays) % 7 == 0)).ToList();
        foreach (var o in waiting)
        {
            var fee = o.StorageFeeAt(now, s.StorageGraceDays, s.StorageFeePerDay);
            await notices.SendAsync(o, "service_order_storage", _ =>
                $"Olá, {CustomerNotices.FirstName(o)}! Sua OS {o.Number}{(o.AssetLabel is null ? string.Empty : $" ({o.AssetLabel})")} está pronta desde {o.CompletedAt:dd/MM}. "
                + (s.StorageFeePerDay > 0 ? $"Após {s.StorageGraceDays} dias cobramos armazenagem de R$ {s.StorageFeePerDay:N2} por dia{(fee > 0 ? $" (hoje: R$ {fee:N2})" : string.Empty)}. " : string.Empty)
                + "Passe para retirar.", cancellationToken);
        }

        return waiting.Count;
    }
}

// ============================================================
// Contratos de manutenção (F10-BE-10, CA-SO-04)
// ============================================================

public sealed record ListMaintenanceContractsQuery : IQuery<IReadOnlyList<MaintenanceContractDto>>;

internal sealed class ListMaintenanceContractsHandler(IServiceOrderRepository repository) : IQueryHandler<ListMaintenanceContractsQuery, IReadOnlyList<MaintenanceContractDto>>
{
    public async Task<Result<IReadOnlyList<MaintenanceContractDto>>> Handle(ListMaintenanceContractsQuery r, CancellationToken cancellationToken) =>
        Result.Success<IReadOnlyList<MaintenanceContractDto>>((await repository.ListContractsAsync(cancellationToken)).OrderBy(c => c.NextDueDate).Select(ServiceOrderMapping.ToDto).ToList());
}

public sealed record SaveMaintenanceContractCommand(Guid? Id, string Name, Guid CustomerId, Guid? AssetId, Guid? TypeId, string? Services, int IntervalMonths, DateOnly StartDate, DateOnly? EndDate, int LeadDays = 7, decimal Value = 0m, bool IsActive = true) : ICommand<MaintenanceContractDto>;

internal sealed class SaveMaintenanceContractHandler(IServiceOrderRepository repository, ICustomerQueries customers, ITenantContext tenant) : ICommandHandler<SaveMaintenanceContractCommand, MaintenanceContractDto>
{
    public async Task<Result<MaintenanceContractDto>> Handle(SaveMaintenanceContractCommand r, CancellationToken cancellationToken)
    {
        var types = await repository.ListTypesAsync(cancellationToken);
        var type = r.TypeId is { } typeId ? types.FirstOrDefault(t => t.Id == typeId) : types.FirstOrDefault(t => t.IsActive);
        if (type is null)
        {
            if (r.TypeId is not null)
            {
                return ServiceOrderErrors.NotFound;
            }

            type = ServiceOrderType.Create(tenant.RequireTenantId(), "Manutenção preventiva", requiresApproval: false, dueDays: 0, warrantyDays: 90).Value;
            repository.Add(type);
        }

        MaintenanceContract contract;
        if (r.Id is { } id)
        {
            var found = (await repository.ListContractsAsync(cancellationToken)).FirstOrDefault(c => c.Id == id);
            if (found is null)
            {
                return ServiceOrderErrors.NotFound;
            }

            var updated = found.Update(r.Name, type.Id, r.Services ?? string.Empty, r.IntervalMonths, r.StartDate, r.EndDate, r.LeadDays, r.Value, r.IsActive);
            if (updated.IsFailure)
            {
                return updated.Error;
            }

            contract = found;
        }
        else
        {
            var customer = await customers.GetAsync(r.CustomerId, cancellationToken);
            if (customer is null)
            {
                return ServiceOrderErrors.NotFound;
            }

            CustomerAssetSummary? asset = null;
            if (r.AssetId is { } assetId && (asset = await customers.GetAssetAsync(customer.Id, assetId, cancellationToken)) is null)
            {
                return ServiceOrderErrors.NotFound;
            }

            var created = MaintenanceContract.Create(tenant.RequireTenantId(), r.Name, customer.Id, customer.Name, customer.Phone, asset?.Id, asset?.Label, type.Id,
                r.Services ?? string.Empty, r.IntervalMonths, r.StartDate, r.EndDate, r.LeadDays, r.Value);
            if (created.IsFailure)
            {
                return created.Error;
            }

            contract = created.Value;
            repository.Add(contract);
        }

        await repository.SaveChangesAsync(cancellationToken);
        return ServiceOrderMapping.ToDto(contract);
    }
}

/// <summary>
/// Gera as OS preventivas que já entraram na antecedência (CA-SO-04): prazo na data da visita e relato com os serviços do
/// contrato. Idempotente: cada visita é gerada uma vez (contador do contrato). Disparo pelo painel até o job da empresa.
/// </summary>
public sealed record GenerateContractOrdersCommand : ICommand<int>;

internal sealed class GenerateContractOrdersHandler(IServiceOrderRepository repository, ITenantContext tenant, ICurrentUser user, IClock clock) : ICommandHandler<GenerateContractOrdersCommand, int>
{
    public async Task<Result<int>> Handle(GenerateContractOrdersCommand r, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var today = DateOnly.FromDateTime(now.ToOffset(TimeSpan.FromHours(-3)).DateTime);
        var types = await repository.ListTypesAsync(cancellationToken);
        var created = 0;
        foreach (var contract in await repository.ListContractsAsync(cancellationToken))
        {
            var type = types.FirstOrDefault(t => t.Id == contract.TypeId);
            if (type is null)
            {
                continue;
            }

            foreach (var due in contract.DueUntil(today))
            {
                var dueAt = new DateTimeOffset(due.ToDateTime(new TimeOnly(18, 0)), TimeSpan.FromHours(-3)).ToUniversalTime();
                var opened = ServiceOrder.Open(tenant.RequireTenantId(), await repository.NextNumberAsync(cancellationToken), type, contract.CustomerId, contract.CustomerName, contract.CustomerPhone,
                    contract.AssetId, contract.AssetLabel, $"{contract.Services} (contrato {contract.Name} — visita de {due:dd/MM/yyyy})", ServiceOrderPriority.Normal, dueAt, null, user.UserId, now,
                    new ServiceOrderOrigin("contract", ContractId: contract.Id));
                if (opened.IsFailure)
                {
                    break;
                }

                repository.Add(opened.Value);
                contract.MarkGenerated();
                created++;
            }
        }

        await repository.SaveChangesAsync(cancellationToken);
        return created;
    }
}

// ============================================================
// Chamado público (F10-BE-12)
// ============================================================

/// <param name="Website">Campo isca (anti-spam): pessoas não preenchem.</param>
public sealed record PlacePublicServiceRequestCommand(string Name, string Phone, string? Asset, string Report, string? Website) : ICommand<PublicServiceRequestResultDto>;

internal sealed class PlacePublicServiceRequestHandler(IServiceOrderRepository repository, ServiceOrdersSettingsProvider settings, ICustomerQueries customers, ITenantContext tenant, IClock clock)
    : ICommandHandler<PlacePublicServiceRequestCommand, PublicServiceRequestResultDto>
{
    public async Task<Result<PublicServiceRequestResultDto>> Handle(PlacePublicServiceRequestCommand r, CancellationToken cancellationToken)
    {
        var phone = new string((r.Phone ?? string.Empty).Where(char.IsDigit).ToArray());
        if (!string.IsNullOrEmpty(r.Website) || string.IsNullOrWhiteSpace(r.Name) || r.Name.Trim().Length > 120 || phone.Length is < 10 or > 13
            || string.IsNullOrWhiteSpace(r.Report) || r.Report.Trim().Length > 2000 || (r.Asset ?? string.Empty).Length > 120)
        {
            return ServiceOrderErrors.InvalidOrder;
        }

        var s = await settings.GetAsync(cancellationToken);
        if (!s.PublicRequests)
        {
            return ServiceOrderErrors.NotFound;
        }

        var now = clock.UtcNow;
        if (await repository.CountPublicRequestsAsync(phone, now.AddDays(-1), cancellationToken) >= 3)
        {
            return ServiceOrderErrors.TooManyRequests;
        }

        var types = await repository.ListTypesAsync(cancellationToken);
        var type = types.FirstOrDefault(t => t.IsActive && t.RequiresApproval) ?? types.FirstOrDefault(t => t.IsActive);
        if (type is null)
        {
            type = ServiceOrderType.Create(tenant.RequireTenantId(), "Manutenção corretiva", requiresApproval: true, dueDays: 3, warrantyDays: 90).Value;
            repository.Add(type);
        }

        var customerId = await customers.GetOrCreateCustomerAsync(r.Name.Trim(), null, phone, null, cancellationToken);
        var report = string.IsNullOrWhiteSpace(r.Asset) ? r.Report.Trim() : $"[{r.Asset.Trim()}] {r.Report.Trim()}";
        var opened = ServiceOrder.Open(tenant.RequireTenantId(), await repository.NextNumberAsync(cancellationToken), type, customerId, r.Name.Trim(), phone, null, null,
            report[..Math.Min(report.Length, 2000)], ServiceOrderPriority.Normal, null, null, null, now, new ServiceOrderOrigin("public"));
        if (opened.IsFailure)
        {
            return opened.Error;
        }

        repository.Add(opened.Value);
        await repository.SaveChangesAsync(cancellationToken);
        return new PublicServiceRequestResultDto(opened.Value.Number, opened.Value.TrackingToken);
    }
}

// ============================================================
// Aviso de chegada da peça (F10-BE-05)
// ============================================================

/// <summary>Saldo disponível da peça subiu: as OS aguardando essa peça recebem o aviso na linha do tempo.</summary>
internal sealed class PartArrivedHandler(IServiceOrderRepository repository, IClock clock) : IIntegrationEventHandler<StockLevelChangedIntegrationEvent>
{
    public async Task Handle(StockLevelChangedIntegrationEvent e, CancellationToken cancellationToken)
    {
        if (e.Available <= 0)
        {
            return;
        }

        var waiting = await repository.ListWaitingForPartAsync(e.ItemId, cancellationToken);
        if (waiting.Count == 0)
        {
            return;
        }

        var changed = false;
        foreach (var order in waiting)
        {
            var part = order.PendingParts().FirstOrDefault(p => p.ItemId == e.ItemId && p.VariantId == e.VariantId);
            if (part is not null && part.Quantity <= e.Available)
            {
                changed |= order.NotifyPartArrived(part.Description, clock.UtcNow);
            }
        }

        if (changed)
        {
            await repository.SaveChangesAsync(cancellationToken);
        }
    }
}
