using Orbe.Application.Abstractions;
using Orbe.Application.Messaging;
using Orbe.Modules.Catalog.Contracts;
using Orbe.Modules.Customers.Contracts;
using Orbe.Modules.Files.Contracts;
using Orbe.Modules.Fiscal.Contracts;
using Orbe.Modules.Inventory.Contracts;
using Orbe.Modules.Notifications.Contracts;
using Orbe.Modules.Organization.Contracts;
using Orbe.Modules.Sales.Contracts;
using Orbe.Modules.ServiceOrders.Domain;
using Orbe.Modules.Storefront.Contracts;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.Time;

namespace Orbe.Modules.ServiceOrders.Application;

// ============================================================
// Porta
// ============================================================

public interface IServiceOrderRepository
{
    Task<IReadOnlyList<ServiceOrderType>> ListTypesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<ServiceOrder>> SearchAsync(ServiceOrderStatus? status, Guid? technicianUserId, Guid? customerId, Guid? assetId, string? text, int take, CancellationToken cancellationToken);

    Task<ServiceOrder?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<ServiceOrder?> GetByQuoteTokenAsync(string token, CancellationToken cancellationToken);

    Task<ServiceOrder?> GetByTrackingTokenAsync(string token, CancellationToken cancellationToken);

    Task<ServiceOrder?> GetByProofTokenAsync(string token, CancellationToken cancellationToken);

    /// <summary>OS abertas no período (relatórios).</summary>
    Task<IReadOnlyList<ServiceOrder>> ListOpenedBetweenAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    /// <summary>Próximo número sequencial da empresa (RN-SO-08), à prova de concorrência.</summary>
    Task<long> NextNumberAsync(CancellationToken cancellationToken);

    Task<ServiceOrdersSettings?> GetSettingsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<ChecklistTemplate>> ListChecklistTemplatesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<MaintenanceContract>> ListContractsAsync(CancellationToken cancellationToken);

    /// <summary>OS aguardando peça com essa peça aprovada e ainda não aplicada.</summary>
    Task<IReadOnlyList<ServiceOrder>> ListWaitingForPartAsync(Guid itemId, CancellationToken cancellationToken);

    /// <summary>Chamados públicos abertos pelo mesmo celular desde a data (anti-spam).</summary>
    Task<int> CountPublicRequestsAsync(string phone, DateTimeOffset since, CancellationToken cancellationToken);

    void Add<T>(T entity)
        where T : class;

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

// ============================================================
// DTOs
// ============================================================

public sealed record ServiceOrderTypeDto(Guid Id, string Name, bool RequiresApproval, int DefaultDueDays, int WarrantyDays, bool IsActive);

public sealed record ServiceOrderItemDto(Guid Id, string Kind, Guid ItemId, Guid? VariantId, string Description, decimal Quantity, decimal UnitPrice, decimal Total, string? OptionGroup, string Status, bool Applied, bool Reserved, bool Covered, bool Complementary);

public sealed record ServiceOrderTimeEntryDto(Guid Id, Guid UserId, DateTimeOffset StartedAt, DateTimeOffset? EndedAt, int Minutes);

public sealed record ServiceOrderChecklistDto(Guid TemplateId, string Name, string Stage, IReadOnlyDictionary<string, string> Answers, string? SignedBy, DateTimeOffset CompletedAt);

public sealed record ChecklistFieldDto(string Key, string Label, string Type, bool Required);

public sealed record ChecklistTemplateDto(Guid Id, string Name, string Stage, bool IsActive, IReadOnlyList<ChecklistFieldDto> Fields, IReadOnlyList<Guid> TypeIds);

public sealed record ServiceOrdersSettingsDto(int StorageGraceDays, decimal StorageFeePerDay, bool ReadyNotice, bool PublicRequests);

public sealed record MaintenanceContractDto(Guid Id, string Name, Guid CustomerId, string CustomerName, Guid? AssetId, string? AssetLabel, Guid TypeId, string Services, int IntervalMonths, DateOnly StartDate, DateOnly? EndDate, int LeadDays, decimal Value, bool IsActive, int Generated, DateOnly NextDueDate);

public sealed record ChecklistPhotoDto(Guid Id, Uri? Url, Uri? Thumbnail);

public sealed record ServiceOrderHistoryDto(string Status, DateTimeOffset At, string? Note);

/// <summary>RN-SO-05: o ativo está na garantia de outra OS.</summary>
public sealed record WarrantyAlertDto(Guid OrderId, long Number, DateTimeOffset WarrantyUntil);

public sealed record ServiceOrderSummaryDto(Guid Id, long Number, string TypeName, string CustomerName, string? AssetLabel, string Status, string Priority, DateTimeOffset? DueAt, Guid? TechnicianUserId, decimal Total, DateTimeOffset OpenedAt, bool IsWarranty, bool PartsArrived);

public sealed record ServiceOrderDto(
    Guid Id,
    long Number,
    Guid TypeId,
    string TypeName,
    Guid? CustomerId,
    string CustomerName,
    string? CustomerPhone,
    Guid? AssetId,
    string? AssetLabel,
    string Report,
    string? Diagnosis,
    string Priority,
    DateTimeOffset? DueAt,
    Guid? TechnicianUserId,
    string Status,
    bool RequiresApproval,
    int QuoteVersion,
    string? QuoteToken,
    DateTimeOffset? QuoteExpiresAt,
    string? ApprovedBy,
    DateTimeOffset? DecidedAt,
    string TrackingToken,
    Guid? OrderId,
    DateTimeOffset OpenedAt,
    DateTimeOffset? DeliveredAt,
    DateTimeOffset? WarrantyUntil,
    string? CancelReason,
    decimal Total,
    IReadOnlyList<ServiceOrderItemDto> Items,
    IReadOnlyList<ServiceOrderHistoryDto> History,
    WarrantyAlertDto? WarrantyAlert,
    string? ResumeStatus,
    string Source,
    Guid? WarrantyOfId,
    long? WarrantyOfNumber,
    Guid? ContractId,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? PartsArrivedAt,
    decimal StorageFee,
    decimal StorageFeeDue,
    int WorkedMinutes,
    IReadOnlyList<ServiceOrderTimeEntryDto> TimeEntries,
    IReadOnlyList<ServiceOrderChecklistDto> Checklists,
    IReadOnlyDictionary<Guid, ChecklistPhotoDto> Files,
    string? ServiceAddress,
    IReadOnlyList<ServiceOrderProofDto> Proofs,
    IReadOnlyList<ServiceVisitDto> Visits);

public sealed record PublicQuoteItemDto(Guid Id, string Kind, string Description, decimal Quantity, decimal UnitPrice, decimal Total, string? OptionGroup);

/// <param name="Complementary">Orçamento complementar: só os itens novos; <paramref name="AlreadyApproved"/> é o total já aprovado.</param>
public sealed record PublicQuoteDto(long Number, string CustomerName, string? AssetLabel, int Version, DateTimeOffset? ExpiresAt, int WarrantyDays, IReadOnlyList<PublicQuoteItemDto> Items, bool Complementary, decimal AlreadyApproved);

public sealed record PublicTrackingDto(long Number, string? AssetLabel, string Status, DateTimeOffset? DueAt, decimal Total, IReadOnlyList<ServiceOrderHistoryDto> History);

public sealed record ServiceOrderPayment(string Method, decimal Amount, decimal? Received, string? Reference);

public sealed record PublicServiceRequestResultDto(long Number, string TrackingToken);

internal static class ServiceOrderMapping
{
    public static ServiceOrderTypeDto ToDto(ServiceOrderType t) => new(t.Id, t.Name, t.RequiresApproval, t.DefaultDueDays, t.WarrantyDays, t.IsActive);

    public static ServiceOrderItemDto ToDto(ServiceOrderItem i) =>
        new(i.Id, i.Kind.ToString(), i.ItemId, i.VariantId, i.Description, i.Quantity, i.UnitPrice, i.Total, i.OptionGroup, i.Status.ToString(), i.Applied, i.Reserved, i.Covered, i.Complementary);

    public static ServiceOrderSummaryDto ToSummary(ServiceOrder o) =>
        new(o.Id, o.Number, o.TypeName, o.CustomerName, o.AssetLabel, o.Status.ToString(), o.Priority.ToString(), o.DueAt, o.TechnicianUserId, o.Total, o.OpenedAt, o.IsWarranty, o.PartsArrivedAt is not null);

    public static ChecklistTemplateDto ToDto(ChecklistTemplate t) =>
        new(t.Id, t.Name, t.Stage.ToString(), t.IsActive, t.Fields.Select(f => new ChecklistFieldDto(f.Key, f.Label, f.Type.ToString(), f.Required)).ToList(), t.TypeIds);

    public static ServiceOrdersSettingsDto ToDto(ServiceOrdersSettings s) => new(s.StorageGraceDays, s.StorageFeePerDay, s.ReadyNotice, s.PublicRequests);

    public static MaintenanceContractDto ToDto(MaintenanceContract c) =>
        new(c.Id, c.Name, c.CustomerId, c.CustomerName, c.AssetId, c.AssetLabel, c.TypeId, c.Services, c.IntervalMonths, c.StartDate, c.EndDate, c.LeadDays, c.Value, c.IsActive, c.Generated, c.NextDueDate);

    public static ServiceOrderDto ToDto(ServiceOrder o, WarrantyAlertDto? alert, decimal storageDue, DateTimeOffset now, IReadOnlyDictionary<Guid, ChecklistPhotoDto> files, IReadOnlyList<ServiceVisit> visits) =>
        new(o.Id, o.Number, o.TypeId, o.TypeName, o.CustomerId, o.CustomerName, o.CustomerPhone, o.AssetId, o.AssetLabel, o.Report, o.Diagnosis, o.Priority.ToString(), o.DueAt,
            o.TechnicianUserId, o.Status.ToString(), o.RequiresApproval, o.QuoteVersion, o.QuoteToken, o.QuoteExpiresAt, o.ApprovedBy, o.DecidedAt, o.TrackingToken, o.OrderId,
            o.OpenedAt, o.DeliveredAt, o.WarrantyUntil, o.CancelReason, o.Total, o.Items.Select(ToDto).ToList(),
            o.History.Select(h => new ServiceOrderHistoryDto(h.Status.ToString(), h.At, h.Note)).ToList(), alert,
            o.ResumeStatus?.ToString(), o.Source, o.WarrantyOfId, o.WarrantyOfNumber, o.ContractId, o.CompletedAt, o.PartsArrivedAt, o.StorageFee, storageDue,
            o.WorkedMinutes(now), o.TimeEntries.Select(t => new ServiceOrderTimeEntryDto(t.Id, t.UserId, t.StartedAt, t.EndedAt, t.Minutes(now))).ToList(),
            o.Checklists.Select(c => new ServiceOrderChecklistDto(c.TemplateId, c.Name, c.Stage.ToString(), c.Answers, c.SignedBy, c.CompletedAt)).ToList(), files,
            o.ServiceAddress, o.Proofs.Select(FieldMapping.ToDto).ToList(), visits.OrderBy(v => v.StartAt).Select(FieldMapping.ToDto).ToList());

    public static StockRequestLine Line(ServiceOrderItem i) => new(i.ItemId, i.VariantId, i.Quantity);
}

// ============================================================
// Serviços de apoio
// ============================================================

/// <summary>RN-SO-05: outra OS do mesmo ativo ainda na garantia.</summary>
internal sealed class WarrantyCheck(IServiceOrderRepository repository, IClock clock)
{
    public async Task<WarrantyAlertDto?> FindAsync(Guid? assetId, Guid? exceptOrderId, CancellationToken cancellationToken)
    {
        if (assetId is null)
        {
            return null;
        }

        var now = clock.UtcNow;
        var covering = (await repository.SearchAsync(null, null, null, assetId, null, 50, cancellationToken))
            .Where(o => o.Id != exceptOrderId && o.UnderWarranty(now)).OrderByDescending(o => o.WarrantyUntil).FirstOrDefault();
        return covering is null ? null : new WarrantyAlertDto(covering.Id, covering.Number, covering.WarrantyUntil!.Value);
    }
}

/// <summary>
/// Reserva das peças aprovadas (uma a uma: a que não tem saldo fica sem reserva e a OS pode ir para "aguardando peça")
/// e liberação só do que foi de fato reservado.
/// </summary>
internal sealed class PartsReservation(IInventoryService inventory)
{
    /// <summary>Reserva as peças aprovadas pendentes; devolve se alguma foi marcada (para salvar a OS).</summary>
    public async Task<bool> ReserveAsync(ServiceOrder order, CancellationToken cancellationToken)
    {
        var changed = false;
        var pending = order.PendingParts().Where(p => !p.Reserved).ToList();
        if (pending.Count == 0)
        {
            return false;
        }

        // Só reserva o que tem saldo disponível; o resto espera a peça chegar (aviso em F10-BE-05).
        var levels = await inventory.GetLevelsAsync(pending.Select(p => (p.ItemId, p.VariantId)), null, cancellationToken);
        foreach (var part in pending)
        {
            var available = levels.Where(l => l.ItemId == part.ItemId && l.VariantId == part.VariantId).Sum(l => l.Available);
            if (available >= part.Quantity && (await inventory.ReserveAsync(null, [ServiceOrderMapping.Line(part)], cancellationToken)).IsSuccess)
            {
                part.MarkReserved(true);
                changed = true;
            }
        }

        return changed;
    }

    public async Task ReleaseAsync(IReadOnlyList<ServiceOrderItem> parts, CancellationToken cancellationToken)
    {
        var reserved = parts.Where(p => p.Reserved).ToList();
        if (reserved.Count > 0)
        {
            await inventory.ReleaseAsync(null, reserved.Select(ServiceOrderMapping.Line).ToList(), cancellationToken);
            reserved.ForEach(p => p.MarkReserved(false));
        }
    }
}

/// <summary>Configurações da empresa (cria as padrão na primeira leitura).</summary>
internal sealed class ServiceOrdersSettingsProvider(IServiceOrderRepository repository, ITenantContext tenant)
{
    public async Task<ServiceOrdersSettings> GetAsync(CancellationToken cancellationToken)
    {
        var settings = await repository.GetSettingsAsync(cancellationToken);
        if (settings is null)
        {
            settings = ServiceOrdersSettings.CreateDefault(tenant.RequireTenantId());
            repository.Add(settings);
        }

        return settings;
    }
}

/// <summary>Avisos ao cliente por WhatsApp (fila de notificações; provedor simulado).</summary>
internal sealed class CustomerNotices(INotificationsService notifications, IStorefrontLinks links)
{
    public async Task SendAsync(ServiceOrder order, string reference, Func<string, string> body, CancellationToken cancellationToken)
    {
        if (order.CustomerPhone is not { Length: >= 10 } phone)
        {
            return;
        }

        var baseUrl = await links.GetPublicBaseUrlAsync(cancellationToken) ?? string.Empty;
        var recipient = phone.Length <= 11 ? "+55" + phone : "+" + phone;
        await notifications.EnqueueAsync(new SendNotificationRequest("WhatsApp", recipient, null, body(baseUrl), reference, order.Id), cancellationToken);
    }

    public static string FirstName(ServiceOrder o) => o.CustomerName.Split(' ')[0];
}

/// <summary>Monta o detalhe: alerta de garantia, armazenagem devida e links das fotos/assinaturas dos checklists.</summary>
internal sealed class ServiceOrderDetails(WarrantyCheck warranty, ServiceOrdersSettingsProvider settings, IServiceVisitRepository visits, IFileQueries files, IClock clock)
{
    public async Task<ServiceOrderDto> BuildAsync(ServiceOrder order, CancellationToken cancellationToken)
    {
        var s = await settings.GetAsync(cancellationToken);
        var orderVisits = await visits.ListByOrderAsync(order.Id, cancellationToken);
        var checklistIds = order.Checklists.SelectMany(c => c.Answers.Values).SelectMany(v => v.Split(',')).Select(v => Guid.TryParse(v, out var id) ? id : Guid.Empty).Where(id => id != Guid.Empty);
        var fileIds = checklistIds.Concat(order.Proofs.Select(p => p.FileId)).Concat(orderVisits.Where(v => v.SignatureFileId is not null).Select(v => v.SignatureFileId!.Value)).Distinct().ToList();
        var found = fileIds.Count == 0 ? [] : await files.GetAsync(fileIds, cancellationToken);
        var proofFiles = order.Proofs.Select(p => p.FileId).ToHashSet();
        var map = found.Where(f => f.Purpose == "service_order_photo" || proofFiles.Contains(f.Id))
            .ToDictionary(f => f.Id, f => new ChecklistPhotoDto(f.Id, f.Url, f.Variants.OrderBy(v => v.Width).FirstOrDefault()?.Url ?? f.Url));
        var now = clock.UtcNow;
        return ServiceOrderMapping.ToDto(order, await warranty.FindAsync(order.AssetId, order.Id, cancellationToken), order.StorageFeeAt(now, s.StorageGraceDays, s.StorageFeePerDay), now, map, orderVisits);
    }
}

// ============================================================
// Tipos de OS (F10-BE-01)
// ============================================================

public sealed record ListServiceOrderTypesQuery : IQuery<IReadOnlyList<ServiceOrderTypeDto>>;

internal sealed class ListServiceOrderTypesHandler(IServiceOrderRepository repository) : IQueryHandler<ListServiceOrderTypesQuery, IReadOnlyList<ServiceOrderTypeDto>>
{
    public async Task<Result<IReadOnlyList<ServiceOrderTypeDto>>> Handle(ListServiceOrderTypesQuery r, CancellationToken cancellationToken) =>
        Result.Success<IReadOnlyList<ServiceOrderTypeDto>>((await repository.ListTypesAsync(cancellationToken)).OrderBy(t => t.Name).Select(ServiceOrderMapping.ToDto).ToList());
}

public sealed record SaveServiceOrderTypeCommand(Guid? Id, string Name, bool RequiresApproval, int DefaultDueDays, int WarrantyDays, bool IsActive = true) : ICommand<ServiceOrderTypeDto>;

internal sealed class SaveServiceOrderTypeHandler(IServiceOrderRepository repository, ITenantContext tenant) : ICommandHandler<SaveServiceOrderTypeCommand, ServiceOrderTypeDto>
{
    public async Task<Result<ServiceOrderTypeDto>> Handle(SaveServiceOrderTypeCommand r, CancellationToken cancellationToken)
    {
        ServiceOrderType type;
        if (r.Id is { } id)
        {
            var found = (await repository.ListTypesAsync(cancellationToken)).FirstOrDefault(t => t.Id == id);
            if (found is null)
            {
                return ServiceOrderErrors.NotFound;
            }

            var updated = found.Update(r.Name, r.RequiresApproval, r.DefaultDueDays, r.WarrantyDays, r.IsActive);
            if (updated.IsFailure)
            {
                return updated.Error;
            }

            type = found;
        }
        else
        {
            var created = ServiceOrderType.Create(tenant.RequireTenantId(), r.Name, r.RequiresApproval, r.DefaultDueDays, r.WarrantyDays);
            if (created.IsFailure)
            {
                return created.Error;
            }

            type = created.Value;
            repository.Add(type);
        }

        await repository.SaveChangesAsync(cancellationToken);
        return ServiceOrderMapping.ToDto(type);
    }
}

// ============================================================
// Abertura, consulta e etapas (F10-BE-02)
// ============================================================

/// <summary>
/// Abre a OS: cliente existente ou cadastro rápido (nome + celular), ativo do cliente (validado no módulo de clientes),
/// relato, prioridade, prazo e técnico. Sem tipo informado, usa (ou cria) "Manutenção corretiva".
/// </summary>
public sealed record OpenServiceOrderCommand(Guid? TypeId, Guid? CustomerId, string? CustomerName, string? CustomerPhone, Guid? AssetId, string Report, string? Priority, DateTimeOffset? DueAt, Guid? TechnicianUserId) : ICommand<ServiceOrderDto>;

internal sealed class OpenServiceOrderHandler(IServiceOrderRepository repository, ICustomerQueries customers, ServiceOrderDetails details, ITenantContext tenant, ICurrentUser user, IClock clock) : ICommandHandler<OpenServiceOrderCommand, ServiceOrderDto>
{
    public async Task<Result<ServiceOrderDto>> Handle(OpenServiceOrderCommand r, CancellationToken cancellationToken)
    {
        var types = await repository.ListTypesAsync(cancellationToken);
        var type = r.TypeId is { } typeId ? types.FirstOrDefault(t => t.Id == typeId && t.IsActive) : types.FirstOrDefault(t => t.IsActive);
        if (r.TypeId is not null && type is null)
        {
            return ServiceOrderErrors.NotFound;
        }

        if (type is null)
        {
            type = ServiceOrderType.Create(tenant.RequireTenantId(), "Manutenção corretiva", requiresApproval: true, dueDays: 3, warrantyDays: 90).Value;
            repository.Add(type);
        }

        CustomerSummary? customer;
        if (r.CustomerId is { } customerId)
        {
            customer = await customers.GetAsync(customerId, cancellationToken);
            if (customer is null)
            {
                return ServiceOrderErrors.NotFound;
            }
        }
        else
        {
            var phone = new string((r.CustomerPhone ?? string.Empty).Where(char.IsDigit).ToArray());
            if (string.IsNullOrWhiteSpace(r.CustomerName) || phone.Length is < 10 or > 13)
            {
                return ServiceOrderErrors.InvalidOrder;
            }

            var id = await customers.GetOrCreateCustomerAsync(r.CustomerName.Trim(), null, phone, null, cancellationToken);
            customer = new CustomerSummary(id, r.CustomerName.Trim(), null, phone, null);
        }

        CustomerAssetSummary? asset = null;
        if (r.AssetId is { } assetId)
        {
            asset = await customers.GetAssetAsync(customer.Id, assetId, cancellationToken);
            if (asset is null)
            {
                return ServiceOrderErrors.NotFound;
            }
        }

        var priority = Enum.TryParse<ServiceOrderPriority>(r.Priority, true, out var p) && Enum.IsDefined(p) ? p : ServiceOrderPriority.Normal;
        var number = await repository.NextNumberAsync(cancellationToken);
        var opened = ServiceOrder.Open(tenant.RequireTenantId(), number, type, customer.Id, customer.Name, customer.Phone, asset?.Id, asset?.Label, r.Report, priority, r.DueAt, r.TechnicianUserId, user.UserId, clock.UtcNow);
        if (opened.IsFailure)
        {
            return opened.Error;
        }

        repository.Add(opened.Value);
        await repository.SaveChangesAsync(cancellationToken);
        return await details.BuildAsync(opened.Value, cancellationToken);
    }
}

public sealed record SearchServiceOrdersQuery(string? Status, Guid? TechnicianUserId, Guid? CustomerId, Guid? AssetId, string? Q) : IQuery<IReadOnlyList<ServiceOrderSummaryDto>>;

internal sealed class SearchServiceOrdersHandler(IServiceOrderRepository repository) : IQueryHandler<SearchServiceOrdersQuery, IReadOnlyList<ServiceOrderSummaryDto>>
{
    public async Task<Result<IReadOnlyList<ServiceOrderSummaryDto>>> Handle(SearchServiceOrdersQuery r, CancellationToken cancellationToken)
    {
        ServiceOrderStatus? status = Enum.TryParse<ServiceOrderStatus>(r.Status, true, out var s) ? s : null;
        var list = await repository.SearchAsync(status, r.TechnicianUserId, r.CustomerId, r.AssetId, r.Q, 300, cancellationToken);
        return Result.Success<IReadOnlyList<ServiceOrderSummaryDto>>(list.OrderByDescending(o => o.Number).Select(ServiceOrderMapping.ToSummary).ToList());
    }
}

public sealed record GetServiceOrderQuery(Guid Id) : IQuery<ServiceOrderDto>;

internal sealed class GetServiceOrderHandler(IServiceOrderRepository repository, ServiceOrderDetails details) : IQueryHandler<GetServiceOrderQuery, ServiceOrderDto>
{
    public async Task<Result<ServiceOrderDto>> Handle(GetServiceOrderQuery r, CancellationToken cancellationToken)
    {
        var order = await repository.GetAsync(r.Id, cancellationToken);
        return order is null ? ServiceOrderErrors.NotFound : await details.BuildAsync(order, cancellationToken);
    }
}

public sealed record UpdateServiceOrderCommand(Guid Id, string? Diagnosis, Guid? TechnicianUserId, string? Priority, DateTimeOffset? DueAt, string? ServiceAddress = null) : ICommand<ServiceOrderDto>;

internal sealed class UpdateServiceOrderHandler(IServiceOrderRepository repository, IDispatcher dispatcher) : ICommandHandler<UpdateServiceOrderCommand, ServiceOrderDto>
{
    public async Task<Result<ServiceOrderDto>> Handle(UpdateServiceOrderCommand r, CancellationToken cancellationToken)
    {
        var order = await repository.GetAsync(r.Id, cancellationToken);
        if (order is null)
        {
            return ServiceOrderErrors.NotFound;
        }

        if (order.IsFinal)
        {
            return ServiceOrderErrors.InvalidTransition;
        }

        var diagnosis = order.SetDiagnosis(r.Diagnosis);
        if (diagnosis.IsFailure)
        {
            return diagnosis.Error;
        }

        order.Assign(r.TechnicianUserId, Enum.TryParse<ServiceOrderPriority>(r.Priority, true, out var p) && Enum.IsDefined(p) ? p : order.Priority, r.DueAt, r.ServiceAddress);
        await repository.SaveChangesAsync(cancellationToken);
        return await dispatcher.Send(new GetServiceOrderQuery(order.Id), cancellationToken);
    }
}

public sealed record ChangeServiceOrderStageCommand(Guid Id, string Status, string? Note) : ICommand<ServiceOrderDto>;

internal sealed class ChangeServiceOrderStageHandler(IServiceOrderRepository repository, ServiceOrdersSettingsProvider settings, CustomerNotices notices, ICurrentUser user, IClock clock, IDispatcher dispatcher) : ICommandHandler<ChangeServiceOrderStageCommand, ServiceOrderDto>
{
    public async Task<Result<ServiceOrderDto>> Handle(ChangeServiceOrderStageCommand r, CancellationToken cancellationToken)
    {
        var order = await repository.GetAsync(r.Id, cancellationToken);
        if (order is null)
        {
            return ServiceOrderErrors.NotFound;
        }

        if (!Enum.TryParse<ServiceOrderStatus>(r.Status, true, out var target) || !Enum.IsDefined(target))
        {
            return ServiceOrderErrors.InvalidTransition;
        }

        var changed = order.ChangeStage(target, string.IsNullOrWhiteSpace(r.Note) ? null : r.Note.Trim()[..Math.Min(r.Note.Trim().Length, 300)], clock.UtcNow, user.UserId);
        if (changed.IsFailure)
        {
            return changed.Error;
        }

        var s = await settings.GetAsync(cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        if (target == ServiceOrderStatus.Completed && s.ReadyNotice)
        {
            // "Pronto para retirada" com o valor a pagar (docs/34 — Conclusão e entrega).
            await notices.SendAsync(order, "service_order_ready", baseUrl =>
                $"Olá, {CustomerNotices.FirstName(order)}! Sua OS {order.Number}{(order.AssetLabel is null ? string.Empty : $" ({order.AssetLabel})")} está pronta para retirada."
                + (order.Total > 0 ? $" Valor: R$ {order.Total:N2}." : string.Empty) + (baseUrl.Length > 0 ? $" Acompanhe: {baseUrl}/os/{order.TrackingToken}" : string.Empty), cancellationToken);
        }
        return await dispatcher.Send(new GetServiceOrderQuery(order.Id), cancellationToken);
    }
}

// ============================================================
// Itens e orçamento (F10-BE-04) — preço do catálogo no servidor
// ============================================================

public sealed record AddServiceOrderItemCommand(Guid OrderId, Guid ItemId, Guid? VariantId, decimal Quantity, string? OptionGroup, bool? Covered = null) : ICommand<ServiceOrderDto>;

internal sealed class AddServiceOrderItemHandler(IServiceOrderRepository repository, ISalesTableService sales, ICatalogQueries catalog, PartsReservation parts, ICurrentUser user, IClock clock, IDispatcher dispatcher) : ICommandHandler<AddServiceOrderItemCommand, ServiceOrderDto>
{
    public async Task<Result<ServiceOrderDto>> Handle(AddServiceOrderItemCommand r, CancellationToken cancellationToken)
    {
        var order = await repository.GetAsync(r.OrderId, cancellationToken);
        var item = (await catalog.GetCostsAsync([r.ItemId], cancellationToken)).FirstOrDefault();
        if (order is null || item is null)
        {
            return ServiceOrderErrors.NotFound;
        }

        // Preço e nome do catálogo (canal OS, com variação); peça = produto, mão de obra = serviço.
        var priced = await sales.PriceAsync([new StorefrontOrderLineDraft(r.ItemId, r.VariantId, 1m)], cancellationToken, SalesChannels.ServiceOrders);
        var (name, price) = priced.IsSuccess && priced.Value.Count == 1 ? (priced.Value[0].Name, priced.Value[0].UnitPrice) : (item.Name, item.Price);
        if (r.VariantId is not null && priced.IsFailure)
        {
            return ServiceOrderErrors.NotFound;
        }

        var kind = item.Type == "Service" ? ServiceOrderItemKind.Labor : ServiceOrderItemKind.Part;
        var added = order.AddItem(kind, r.ItemId, r.VariantId, name, decimal.Round(r.Quantity, 3), price, r.OptionGroup, clock.UtcNow, user.UserId, r.Covered);
        if (added.IsFailure)
        {
            return added.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        if (!order.RequiresApproval && await parts.ReserveAsync(order, cancellationToken))
        {
            await repository.SaveChangesAsync(cancellationToken); // sem aprovação: a peça é reservada ao entrar na OS
        }
        return await dispatcher.Send(new GetServiceOrderQuery(order.Id), cancellationToken);
    }
}

public sealed record RemoveServiceOrderItemCommand(Guid OrderId, Guid ItemId) : ICommand<ServiceOrderDto>;

internal sealed class RemoveServiceOrderItemHandler(IServiceOrderRepository repository, PartsReservation parts, ICurrentUser user, IClock clock, IDispatcher dispatcher) : ICommandHandler<RemoveServiceOrderItemCommand, ServiceOrderDto>
{
    public async Task<Result<ServiceOrderDto>> Handle(RemoveServiceOrderItemCommand r, CancellationToken cancellationToken)
    {
        var order = await repository.GetAsync(r.OrderId, cancellationToken);
        if (order is null)
        {
            return ServiceOrderErrors.NotFound;
        }

        var item = order.Items.FirstOrDefault(i => i.Id == r.ItemId);
        var removed = order.RemoveItem(r.ItemId, clock.UtcNow, user.UserId);
        if (removed.IsFailure)
        {
            return removed.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        if (item is { Reserved: true })
        {
            await parts.ReleaseAsync([item], cancellationToken);
        }
        return await dispatcher.Send(new GetServiceOrderQuery(order.Id), cancellationToken);
    }
}

/// <summary>Envia o orçamento (nova versão + link público) e avisa o cliente por WhatsApp (fila; provedor simulado).</summary>
public sealed record SendServiceOrderQuoteCommand(Guid OrderId) : ICommand<ServiceOrderDto>;

internal sealed class SendServiceOrderQuoteHandler(IServiceOrderRepository repository, CustomerNotices notices, ICurrentUser user, IClock clock, IDispatcher dispatcher) : ICommandHandler<SendServiceOrderQuoteCommand, ServiceOrderDto>
{
    public async Task<Result<ServiceOrderDto>> Handle(SendServiceOrderQuoteCommand r, CancellationToken cancellationToken)
    {
        var order = await repository.GetAsync(r.OrderId, cancellationToken);
        if (order is null)
        {
            return ServiceOrderErrors.NotFound;
        }

        var sent = order.SendQuote(clock.UtcNow, user.UserId);
        if (sent.IsFailure)
        {
            return sent.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        var what = order.ResumeStatus is null ? "O orçamento" : "Um orçamento complementar";
        await notices.SendAsync(order, "service_order_quote", baseUrl =>
            $"Olá, {CustomerNotices.FirstName(order)}! {what} da OS {order.Number}{(order.AssetLabel is null ? string.Empty : $" ({order.AssetLabel})")} está pronto. Veja e aprove: {baseUrl}/orcamento/{order.QuoteToken}", cancellationToken);

        return await dispatcher.Send(new GetServiceOrderQuery(order.Id), cancellationToken);
    }
}

/// <summary>Aprovação presencial/telefone registrada com quem aprovou (mesma regra do link: item a item, versão atual).</summary>
public sealed record DecideServiceOrderQuoteCommand(Guid OrderId, IReadOnlyList<Guid> ApprovedItemIds, string ApprovedBy) : ICommand<ServiceOrderDto>;

internal sealed class DecideServiceOrderQuoteHandler(IServiceOrderRepository repository, PartsReservation parts, ICurrentUser user, IClock clock, IDispatcher dispatcher) : ICommandHandler<DecideServiceOrderQuoteCommand, ServiceOrderDto>
{
    public async Task<Result<ServiceOrderDto>> Handle(DecideServiceOrderQuoteCommand r, CancellationToken cancellationToken)
    {
        var order = await repository.GetAsync(r.OrderId, cancellationToken);
        if (order is null)
        {
            return ServiceOrderErrors.NotFound;
        }

        var decided = order.Decide(r.ApprovedItemIds ?? [], r.ApprovedBy, order.QuoteVersion, clock.UtcNow, user.UserId);
        if (decided.IsFailure)
        {
            return decided.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        if (await parts.ReserveAsync(order, cancellationToken))
        {
            await repository.SaveChangesAsync(cancellationToken);
        }

        return await dispatcher.Send(new GetServiceOrderQuery(order.Id), cancellationToken);
    }
}

// ============================================================
// Execução: peças (F10-BE-05, CA-SO-03)
// ============================================================

public sealed record ApplyServiceOrderPartCommand(Guid OrderId, Guid ItemId) : ICommand<ServiceOrderDto>;

internal sealed class ApplyServiceOrderPartHandler(IServiceOrderRepository repository, IInventoryService inventory, IClock clock, IDispatcher dispatcher) : ICommandHandler<ApplyServiceOrderPartCommand, ServiceOrderDto>
{
    public async Task<Result<ServiceOrderDto>> Handle(ApplyServiceOrderPartCommand r, CancellationToken cancellationToken)
    {
        var order = await repository.GetAsync(r.OrderId, cancellationToken);
        if (order is null)
        {
            return ServiceOrderErrors.NotFound;
        }

        var applied = order.ApplyPart(r.ItemId, clock.UtcNow);
        if (applied.IsFailure)
        {
            return applied.Error;
        }

        // Baixa vinculada à OS (movimento com o documento "service_order") e libera a reserva da aprovação.
        var line = ServiceOrderMapping.Line(applied.Value);
        var issued = await inventory.IssueAsync(null, [line], StockDocumentTypes.ServiceOrder, order.Id, cancellationToken);
        if (issued.IsFailure)
        {
            return issued.Error;
        }

        if (applied.Value.Reserved)
        {
            await inventory.ReleaseAsync(null, [line], cancellationToken);
            applied.Value.MarkReserved(false);
        }

        await repository.SaveChangesAsync(cancellationToken);
        return await dispatcher.Send(new GetServiceOrderQuery(order.Id), cancellationToken);
    }
}

// ============================================================
// Entrega, pagamento, fechamento e cancelamento (F10-BE-07/08)
// ============================================================

/// <summary>
/// Entrega: com valor a pagar, gera a venda do núcleo (canal OS) com os preços do orçamento aprovado e os pagamentos
/// informados — peças já baixadas não baixam de novo; depois inicia a garantia. OS reprovada é devolvida sem cobrança.
/// </summary>
/// <param name="IssueInvoices">Emitir as notas ao pagar: peças em NF-e (com CPF/CNPJ) ou NFC-e, serviços em NFS-e (CA-SO-06).</param>
public sealed record DeliverServiceOrderCommand(Guid OrderId, IReadOnlyList<ServiceOrderPayment>? Payments, bool IssueInvoices = false, string? RecipientDocument = null) : ICommand<ServiceOrderDto>;

internal sealed class DeliverServiceOrderHandler(IServiceOrderRepository repository, ISalesTableService sales, IFiscalService fiscal, ServiceOrdersSettingsProvider settings, ICurrentUser user, IClock clock, IDispatcher dispatcher) : ICommandHandler<DeliverServiceOrderCommand, ServiceOrderDto>
{
    public async Task<Result<ServiceOrderDto>> Handle(DeliverServiceOrderCommand r, CancellationToken cancellationToken)
    {
        var order = await repository.GetAsync(r.OrderId, cancellationToken);
        if (order is null)
        {
            return ServiceOrderErrors.NotFound;
        }

        if (order.Status is not (ServiceOrderStatus.Completed or ServiceOrderStatus.Rejected))
        {
            return ServiceOrderErrors.InvalidTransition;
        }

        var s = await settings.GetAsync(cancellationToken);
        var storage = order.StorageFeeAt(clock.UtcNow, s.StorageGraceDays, s.StorageFeePerDay);
        var due = order.Total + storage;
        Guid? saleId = null;
        if (order.Status == ServiceOrderStatus.Completed && due > 0)
        {
            var payments = (r.Payments ?? []).Select(p => new PosPaymentRequest(p.Method, p.Amount, p.Received, p.Reference)).ToList();
            if (payments.Sum(p => p.Amount) != due)
            {
                return Error.Validation(ServiceOrderErrors.PaymentRequired.Code, $"{ServiceOrderErrors.PaymentRequired.Message} Total: {due:0.00}.");
            }

            // Itens cobertos pela garantia (preço zero) não entram na venda.
            var lines = order.Items.Where(i => i.Status == ServiceOrderItemStatus.Approved && !i.Covered)
                .Select(i => new StorefrontOrderLineDraft(i.ItemId, i.VariantId, i.Quantity, null, null, i.UnitPrice)).ToList();
            var closed = await sales.CloseAsync(new TableCloseRequest($"OS {order.Number}", order.CustomerId, order.CustomerName, lines, 0m, 0m, payments, order.AssetLabel, "ServiceOrder", storage, "Armazenagem"), cancellationToken);
            if (closed.IsFailure)
            {
                return closed.Error;
            }

            saleId = closed.Value.OrderId;
        }

        var delivered = order.Deliver(saleId, clock.UtcNow, user.UserId, storage);
        if (delivered.IsFailure)
        {
            return delivered.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        if (r.IssueInvoices && saleId is { } sale && order.Total > 0)
        {
            // Notas da venda (homologação): a falha fiscal não desfaz a entrega — a nota fica para reemitir no Fiscal.
            var document = new string((r.RecipientDocument ?? string.Empty).Where(char.IsDigit).ToArray());
            await fiscal.IssueForOrderAsync(sale, document.Length > 0 ? document : null, cancellationToken, fullInvoice: document.Length > 0);
        }
        return await dispatcher.Send(new GetServiceOrderQuery(order.Id), cancellationToken);
    }
}

public sealed record CloseServiceOrderCommand(Guid OrderId) : ICommand<ServiceOrderDto>;

internal sealed class CloseServiceOrderHandler(IServiceOrderRepository repository, ICurrentUser user, IClock clock, IDispatcher dispatcher) : ICommandHandler<CloseServiceOrderCommand, ServiceOrderDto>
{
    public async Task<Result<ServiceOrderDto>> Handle(CloseServiceOrderCommand r, CancellationToken cancellationToken)
    {
        var order = await repository.GetAsync(r.OrderId, cancellationToken);
        if (order is null)
        {
            return ServiceOrderErrors.NotFound;
        }

        var closed = order.Close(clock.UtcNow, user.UserId);
        if (closed.IsFailure)
        {
            return closed.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return await dispatcher.Send(new GetServiceOrderQuery(order.Id), cancellationToken);
    }
}

public sealed record CancelServiceOrderCommand(Guid OrderId, string Reason) : ICommand<ServiceOrderDto>;

internal sealed class CancelServiceOrderHandler(IServiceOrderRepository repository, PartsReservation parts, ICurrentUser user, IClock clock, IDispatcher dispatcher) : ICommandHandler<CancelServiceOrderCommand, ServiceOrderDto>
{
    public async Task<Result<ServiceOrderDto>> Handle(CancelServiceOrderCommand r, CancellationToken cancellationToken)
    {
        var order = await repository.GetAsync(r.OrderId, cancellationToken);
        if (order is null)
        {
            return ServiceOrderErrors.NotFound;
        }

        var canceled = order.Cancel(r.Reason, clock.UtcNow, user.UserId);
        if (canceled.IsFailure)
        {
            return canceled.Error;
        }

        await parts.ReleaseAsync(order.ReservedParts(), cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        return await dispatcher.Send(new GetServiceOrderQuery(order.Id), cancellationToken);
    }
}

// ============================================================
// Público: orçamento (aprovação item a item) e acompanhamento — empresa pelo domínio
// ============================================================

public sealed record GetPublicQuoteQuery(string Token) : IQuery<PublicQuoteDto>;

internal sealed class GetPublicQuoteHandler(IServiceOrderRepository repository, IClock clock) : IQueryHandler<GetPublicQuoteQuery, PublicQuoteDto>
{
    public async Task<Result<PublicQuoteDto>> Handle(GetPublicQuoteQuery r, CancellationToken cancellationToken)
    {
        var order = string.IsNullOrWhiteSpace(r.Token) || r.Token.Length != 32 ? null : await repository.GetByQuoteTokenAsync(r.Token.ToLowerInvariant(), cancellationToken);
        if (order is null || order.Status != ServiceOrderStatus.QuoteSent)
        {
            return ServiceOrderErrors.NotFound;
        }

        if (order.QuoteExpiresAt is { } expires && clock.UtcNow > expires)
        {
            return ServiceOrderErrors.QuoteExpired;
        }

        return new PublicQuoteDto(order.Number, order.CustomerName.Split(' ')[0], order.AssetLabel, order.QuoteVersion, order.QuoteExpiresAt, order.WarrantyDays,
            order.QuoteItems().Select(i => new PublicQuoteItemDto(i.Id, i.Kind.ToString(), i.Description, i.Quantity, i.UnitPrice, i.Total, i.OptionGroup)).ToList(),
            order.ResumeStatus is not null, order.Items.Where(i => i.Status == ServiceOrderItemStatus.Approved).Sum(i => i.Total));
    }
}

public sealed record DecidePublicQuoteCommand(string Token, int Version, IReadOnlyList<Guid> ApprovedItemIds, string ApproverName) : ICommand;

internal sealed class DecidePublicQuoteHandler(IServiceOrderRepository repository, PartsReservation parts, IClock clock) : ICommandHandler<DecidePublicQuoteCommand>
{
    public async Task<Result> Handle(DecidePublicQuoteCommand r, CancellationToken cancellationToken)
    {
        var order = string.IsNullOrWhiteSpace(r.Token) || r.Token.Length != 32 ? null : await repository.GetByQuoteTokenAsync(r.Token.ToLowerInvariant(), cancellationToken);
        if (order is null)
        {
            return ServiceOrderErrors.NotFound;
        }

        if (string.IsNullOrWhiteSpace(r.ApproverName))
        {
            return ServiceOrderErrors.InvalidOrder;
        }

        var decided = order.Decide(r.ApprovedItemIds ?? [], $"{r.ApproverName.Trim()} (link)", r.Version, clock.UtcNow, null);
        if (decided.IsFailure)
        {
            return decided.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        if (await parts.ReserveAsync(order, cancellationToken))
        {
            await repository.SaveChangesAsync(cancellationToken);
        }

        return Result.Success();
    }
}

public sealed record GetPublicTrackingQuery(string Token) : IQuery<PublicTrackingDto>;

internal sealed class GetPublicTrackingHandler(IServiceOrderRepository repository) : IQueryHandler<GetPublicTrackingQuery, PublicTrackingDto>
{
    public async Task<Result<PublicTrackingDto>> Handle(GetPublicTrackingQuery r, CancellationToken cancellationToken)
    {
        var order = string.IsNullOrWhiteSpace(r.Token) || r.Token.Length != 32 ? null : await repository.GetByTrackingTokenAsync(r.Token.ToLowerInvariant(), cancellationToken);
        return order is null
            ? ServiceOrderErrors.NotFound
            : new PublicTrackingDto(order.Number, order.AssetLabel, order.Status.ToString(), order.DueAt, order.Total,
                order.History.Select(h => new ServiceOrderHistoryDto(h.Status.ToString(), h.At, null)).ToList()); // notas internas não saem
    }
}
