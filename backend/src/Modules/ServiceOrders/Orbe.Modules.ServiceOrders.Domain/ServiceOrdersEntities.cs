using System.Security.Cryptography;
using Orbe.SharedKernel.Domain;
using Orbe.SharedKernel.Results;

namespace Orbe.Modules.ServiceOrders.Domain;

/// <summary>Fluxo padrão da OS (docs/34 §3): Aberta → Em diagnóstico → Orçamento enviado → Aprovada → Em execução (↔ Aguardando peça) → Concluída → Entregue → Fechada.</summary>
public enum ServiceOrderStatus
{
    Open = 0,
    Diagnosing = 1,
    QuoteSent = 2,
    Approved = 3,
    InProgress = 4,
    WaitingParts = 5,
    Completed = 6,
    Delivered = 7,
    Closed = 8,
    Rejected = 9,
    Canceled = 10,
}

public enum ServiceOrderPriority
{
    Low = 0,
    Normal = 1,
    High = 2,
    Urgent = 3,
}

public enum ServiceOrderItemKind
{
    Part = 0,
    Labor = 1,
}

public enum ServiceOrderItemStatus
{
    Proposed = 0,
    Approved = 1,
    Rejected = 2,
}

public sealed record ServiceOrderStatusChange(ServiceOrderStatus Status, DateTimeOffset At, string? Note, Guid? UserId);

/// <summary>Tipo de OS (F10-BE-01): exige aprovação de orçamento ou não (garantia, lava-rápido), prazo e garantia padrão.</summary>
public sealed class ServiceOrderType : AggregateRoot<Guid>
{
    private ServiceOrderType()
    {
    }

    private ServiceOrderType(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public string Name { get; private set; } = string.Empty;

    /// <summary>RN-SO-01: sem aprovação, a OS vai direto para execução.</summary>
    public bool RequiresApproval { get; private set; } = true;

    public int DefaultDueDays { get; private set; }

    /// <summary>Garantia em dias contados da entrega (padrão 90 — CDC art. 26).</summary>
    public int WarrantyDays { get; private set; } = 90;

    public bool IsActive { get; private set; } = true;

    public static Result<ServiceOrderType> Create(Guid tenantId, string name, bool requiresApproval, int dueDays, int warrantyDays)
    {
        var t = new ServiceOrderType(tenantId);
        var r = t.Update(name, requiresApproval, dueDays, warrantyDays, true);
        return r.IsFailure ? r.Error : t;
    }

    public Result Update(string name, bool requiresApproval, int dueDays, int warrantyDays, bool active)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 80 || dueDays is < 0 or > 365 || warrantyDays is < 0 or > 3650)
        {
            return ServiceOrderErrors.InvalidType;
        }

        Name = name.Trim();
        RequiresApproval = requiresApproval;
        DefaultDueDays = dueDays;
        WarrantyDays = warrantyDays;
        IsActive = active;
        return Result.Success();
    }
}

/// <summary>Contador da numeração sequencial da OS (RN-SO-08); concorrência pela versão da linha.</summary>
public sealed class ServiceOrderCounter : AggregateRoot<Guid>
{
    private ServiceOrderCounter()
    {
    }

    private ServiceOrderCounter(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public long Last { get; private set; }

    public static ServiceOrderCounter Create(Guid tenantId) => new(tenantId);

    public long Next() => ++Last;
}

/// <summary>Peça ou serviço da OS. Preço vem do catálogo no servidor; o cliente aprova ou reprova cada item (RN-SO-02).</summary>
public sealed class ServiceOrderItem : Entity<Guid>
{
    private ServiceOrderItem()
    {
    }

    internal ServiceOrderItem(ServiceOrderItemKind kind, Guid itemId, Guid? variantId, string description, decimal quantity, decimal unitPrice, string? optionGroup, bool approved)
        : base(Ids.New())
    {
        Kind = kind;
        ItemId = itemId;
        VariantId = variantId;
        Description = description;
        Quantity = quantity;
        UnitPrice = unitPrice;
        OptionGroup = string.IsNullOrWhiteSpace(optionGroup) ? null : optionGroup.Trim();
        Status = approved ? ServiceOrderItemStatus.Approved : ServiceOrderItemStatus.Proposed;
    }

    public ServiceOrderItemKind Kind { get; private set; }

    public Guid ItemId { get; private set; }

    public Guid? VariantId { get; private set; }

    public string Description { get; private set; } = string.Empty;

    public decimal Quantity { get; private set; }

    public decimal UnitPrice { get; private set; }

    /// <summary>Alternativas do orçamento ("peça original" × "paralela"): o cliente aprova no máximo uma do grupo.</summary>
    public string? OptionGroup { get; private set; }

    public ServiceOrderItemStatus Status { get; private set; }

    /// <summary>Peça aplicada (saiu do estoque — CA-SO-03).</summary>
    public bool Applied { get; private set; }

    public DateTimeOffset? AppliedAt { get; private set; }

    public decimal Total => decimal.Round(Quantity * UnitPrice, 2, MidpointRounding.AwayFromZero);

    internal void Decide(bool approved) => Status = approved ? ServiceOrderItemStatus.Approved : ServiceOrderItemStatus.Rejected;

    internal void ResetToProposed() => Status = ServiceOrderItemStatus.Proposed;

    internal void MarkApplied(DateTimeOffset now)
    {
        Applied = true;
        AppliedAt = now;
    }
}

/// <summary>Ordem de serviço (docs/34): cliente e ativo, relato, prazo, itens com orçamento versionado e aprovação, execução, entrega e garantia.</summary>
public sealed class ServiceOrder : AggregateRoot<Guid>
{
    private static readonly ServiceOrderStatus[] Editable = [ServiceOrderStatus.Open, ServiceOrderStatus.Diagnosing, ServiceOrderStatus.QuoteSent];

    private List<ServiceOrderItem> _items = [];

    private List<ServiceOrderStatusChange> _history = [];

    private ServiceOrder()
    {
    }

    private ServiceOrder(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public long Number { get; private set; }

    public Guid TypeId { get; private set; }

    public string TypeName { get; private set; } = string.Empty;

    public Guid? CustomerId { get; private set; }

    public string CustomerName { get; private set; } = string.Empty;

    public string? CustomerPhone { get; private set; }

    public Guid? AssetId { get; private set; }

    public string? AssetLabel { get; private set; }

    /// <summary>Relato do cliente na abertura.</summary>
    public string Report { get; private set; } = string.Empty;

    public string? Diagnosis { get; private set; }

    public ServiceOrderPriority Priority { get; private set; }

    public DateTimeOffset? DueAt { get; private set; }

    public Guid? TechnicianUserId { get; private set; }

    public ServiceOrderStatus Status { get; private set; }

    public bool RequiresApproval { get; private set; }

    public int WarrantyDays { get; private set; }

    /// <summary>Versão do orçamento: muda a cada envio; a aprovação vale para a versão (RN-SO-06).</summary>
    public int QuoteVersion { get; private set; }

    /// <summary>Link público de aprovação da versão atual (128 bits); nulo quando não há orçamento enviado.</summary>
    public string? QuoteToken { get; private set; }

    public DateTimeOffset? QuoteExpiresAt { get; private set; }

    public string? ApprovedBy { get; private set; }

    public DateTimeOffset? DecidedAt { get; private set; }

    /// <summary>Link público de acompanhamento (linha do tempo).</summary>
    public string TrackingToken { get; private set; } = string.Empty;

    /// <summary>Venda do núcleo gerada no pagamento.</summary>
    public Guid? OrderId { get; private set; }

    public DateTimeOffset OpenedAt { get; private set; }

    public DateTimeOffset? DeliveredAt { get; private set; }

    public DateTimeOffset? WarrantyUntil { get; private set; }

    public string? CancelReason { get; private set; }

    public IReadOnlyList<ServiceOrderItem> Items => _items;

    public IReadOnlyList<ServiceOrderStatusChange> History => _history;

    /// <summary>RN-SO-02: só itens aprovados contam no total (sem aprovação exigida, todos entram aprovados).</summary>
    public decimal Total => _items.Where(i => i.Status == ServiceOrderItemStatus.Approved).Sum(i => i.Total);

    public bool IsFinal => Status is ServiceOrderStatus.Closed or ServiceOrderStatus.Canceled;

    public static Result<ServiceOrder> Open(
        Guid tenantId, long number, ServiceOrderType type, Guid? customerId, string customerName, string? customerPhone, Guid? assetId, string? assetLabel,
        string report, ServiceOrderPriority priority, DateTimeOffset? dueAt, Guid? technicianUserId, Guid? userId, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(customerName) || customerName.Trim().Length > 120 || string.IsNullOrWhiteSpace(report) || report.Trim().Length > 2000)
        {
            return ServiceOrderErrors.InvalidOrder;
        }

        var order = new ServiceOrder(tenantId)
        {
            Number = number,
            TypeId = type.Id,
            TypeName = type.Name,
            CustomerId = customerId,
            CustomerName = customerName.Trim(),
            CustomerPhone = string.IsNullOrWhiteSpace(customerPhone) ? null : new string(customerPhone.Where(char.IsDigit).ToArray()),
            AssetId = assetId,
            AssetLabel = assetLabel,
            Report = report.Trim(),
            Priority = priority,
            DueAt = dueAt ?? (type.DefaultDueDays > 0 ? now.AddDays(type.DefaultDueDays) : null),
            TechnicianUserId = technicianUserId,
            Status = ServiceOrderStatus.Open,
            RequiresApproval = type.RequiresApproval,
            WarrantyDays = type.WarrantyDays,
            TrackingToken = NewToken(),
            OpenedAt = now,
        };
        order._history = [new ServiceOrderStatusChange(ServiceOrderStatus.Open, now, null, userId)];
        return order;
    }

    public Result AddItem(ServiceOrderItemKind kind, Guid itemId, Guid? variantId, string description, decimal quantity, decimal unitPrice, string? optionGroup, DateTimeOffset now, Guid? userId)
    {
        if (!Editable.Contains(Status) && !(Status is ServiceOrderStatus.Approved or ServiceOrderStatus.InProgress or ServiceOrderStatus.WaitingParts && !RequiresApproval))
        {
            return ServiceOrderErrors.NotEditable;
        }

        if (quantity is <= 0 or > 10000 || unitPrice < 0 || string.IsNullOrWhiteSpace(description))
        {
            return ServiceOrderErrors.InvalidItem;
        }

        _items.Add(new ServiceOrderItem(kind, itemId, variantId, description.Trim()[..Math.Min(description.Trim().Length, 200)], quantity, decimal.Round(unitPrice, 2), optionGroup, approved: !RequiresApproval));
        InvalidateQuote(now, userId);
        return Result.Success();
    }

    public Result RemoveItem(Guid itemId, DateTimeOffset now, Guid? userId)
    {
        var item = _items.FirstOrDefault(i => i.Id == itemId);
        if (item is null)
        {
            return ServiceOrderErrors.NotFound;
        }

        if (!Editable.Contains(Status) || item.Applied)
        {
            return ServiceOrderErrors.NotEditable;
        }

        _items.Remove(item);
        InvalidateQuote(now, userId);
        return Result.Success();
    }

    public Result SetDiagnosis(string? diagnosis)
    {
        if (diagnosis is { Length: > 4000 })
        {
            return ServiceOrderErrors.InvalidOrder;
        }

        Diagnosis = string.IsNullOrWhiteSpace(diagnosis) ? null : diagnosis.Trim();
        return Result.Success();
    }

    public void Assign(Guid? technicianUserId, ServiceOrderPriority priority, DateTimeOffset? dueAt)
    {
        TechnicianUserId = technicianUserId;
        Priority = priority;
        DueAt = dueAt;
    }

    /// <summary>Envia o orçamento: nova versão, novo link (o anterior deixa de valer) e validade de 7 dias (RN-SO-06).</summary>
    public Result SendQuote(DateTimeOffset now, Guid? userId, int validityDays = 7)
    {
        if (!RequiresApproval || !Editable.Contains(Status) || _items.Count == 0)
        {
            return ServiceOrderErrors.CannotSendQuote;
        }

        QuoteVersion++;
        QuoteToken = NewToken();
        QuoteExpiresAt = now.AddDays(validityDays);
        _items.ForEach(i => i.ResetToProposed());
        Move(ServiceOrderStatus.QuoteSent, now, $"Orçamento v{QuoteVersion} enviado", userId);
        return Result.Success();
    }

    /// <summary>
    /// Decisão do cliente item a item (CA-SO-02), pelo link ou presencial: aprovados entram no total, reprovados não são
    /// executados nem cobrados. Em cada grupo de alternativas, no máximo um item aprovado.
    /// </summary>
    public Result Decide(IReadOnlyCollection<Guid> approvedItemIds, string approvedBy, int version, DateTimeOffset now, Guid? userId)
    {
        if (Status != ServiceOrderStatus.QuoteSent || version != QuoteVersion)
        {
            return ServiceOrderErrors.QuoteOutdated;
        }

        if (QuoteExpiresAt is { } expires && now > expires)
        {
            return ServiceOrderErrors.QuoteExpired;
        }

        if (approvedItemIds.Any(id => _items.All(i => i.Id != id)))
        {
            return ServiceOrderErrors.NotFound;
        }

        var groups = _items.Where(i => i.OptionGroup is not null && approvedItemIds.Contains(i.Id)).GroupBy(i => i.OptionGroup);
        if (groups.Any(g => g.Count() > 1))
        {
            return ServiceOrderErrors.OneOptionPerGroup;
        }

        foreach (var item in _items)
        {
            item.Decide(approvedItemIds.Contains(item.Id));
        }

        ApprovedBy = string.IsNullOrWhiteSpace(approvedBy) ? null : approvedBy.Trim()[..Math.Min(approvedBy.Trim().Length, 120)];
        DecidedAt = now;
        QuoteToken = null; // decisão tomada: o link não aceita outra.
        var approved = _items.Any(i => i.Status == ServiceOrderItemStatus.Approved);
        Move(approved ? ServiceOrderStatus.Approved : ServiceOrderStatus.Rejected, now, $"Orçamento v{QuoteVersion} {(approved ? "aprovado" : "reprovado")} por {ApprovedBy ?? "cliente"}", userId);
        return Result.Success();
    }

    /// <summary>Peça aprovada aplicada na execução (o estoque baixa na camada de aplicação — CA-SO-03).</summary>
    public Result<ServiceOrderItem> ApplyPart(Guid itemId, DateTimeOffset now)
    {
        var item = _items.FirstOrDefault(i => i.Id == itemId);
        if (item is null)
        {
            return ServiceOrderErrors.NotFound;
        }

        if (item.Kind != ServiceOrderItemKind.Part || item.Status != ServiceOrderItemStatus.Approved || item.Applied
            || Status is not (ServiceOrderStatus.InProgress or ServiceOrderStatus.WaitingParts))
        {
            return ServiceOrderErrors.CannotApply;
        }

        item.MarkApplied(now);
        return item;
    }

    /// <summary>Troca de etapa do kanban dentro do fluxo (as etapas de orçamento, entrega e cancelamento têm ações próprias).</summary>
    public Result ChangeStage(ServiceOrderStatus target, string? note, DateTimeOffset now, Guid? userId)
    {
        var allowed = (Status, target) switch
        {
            (ServiceOrderStatus.Open, ServiceOrderStatus.Diagnosing) => true,
            (ServiceOrderStatus.Open or ServiceOrderStatus.Diagnosing, ServiceOrderStatus.InProgress) => !RequiresApproval, // RN-SO-01
            (ServiceOrderStatus.Approved, ServiceOrderStatus.InProgress or ServiceOrderStatus.WaitingParts) => true,
            (ServiceOrderStatus.InProgress, ServiceOrderStatus.WaitingParts) => true,
            (ServiceOrderStatus.WaitingParts, ServiceOrderStatus.InProgress) => true,
            (ServiceOrderStatus.InProgress, ServiceOrderStatus.Completed) => _items.Where(i => i.Kind == ServiceOrderItemKind.Part && i.Status == ServiceOrderItemStatus.Approved).All(i => i.Applied),
            _ => false,
        };
        if (!allowed)
        {
            return ServiceOrderErrors.InvalidTransition;
        }

        Move(target, now, note, userId);
        return Result.Success();
    }

    /// <summary>Entrega (com a venda já paga ou sem valor): inicia a garantia. OS reprovada também é entregue (devolução do aparelho).</summary>
    public Result Deliver(Guid? orderId, DateTimeOffset now, Guid? userId)
    {
        if (Status is not (ServiceOrderStatus.Completed or ServiceOrderStatus.Rejected))
        {
            return ServiceOrderErrors.InvalidTransition;
        }

        OrderId = orderId;
        DeliveredAt = now;
        if (Status == ServiceOrderStatus.Completed && WarrantyDays > 0)
        {
            WarrantyUntil = now.AddDays(WarrantyDays);
        }

        Move(ServiceOrderStatus.Delivered, now, orderId is null ? null : "Pagamento registrado", userId);
        return Result.Success();
    }

    /// <summary>RN-SO-04: fecha só depois de entregue.</summary>
    public Result Close(DateTimeOffset now, Guid? userId)
    {
        if (Status != ServiceOrderStatus.Delivered)
        {
            return ServiceOrderErrors.InvalidTransition;
        }

        Move(ServiceOrderStatus.Closed, now, null, userId);
        return Result.Success();
    }

    public Result Cancel(string reason, DateTimeOffset now, Guid? userId)
    {
        if (IsFinal || Status == ServiceOrderStatus.Delivered || string.IsNullOrWhiteSpace(reason))
        {
            return ServiceOrderErrors.InvalidTransition;
        }

        CancelReason = reason.Trim()[..Math.Min(reason.Trim().Length, 300)];
        QuoteToken = null;
        Move(ServiceOrderStatus.Canceled, now, CancelReason, userId);
        return Result.Success();
    }

    /// <summary>Peças aprovadas ainda não aplicadas (reservadas no estoque).</summary>
    public IReadOnlyList<ServiceOrderItem> PendingParts() =>
        _items.Where(i => i.Kind == ServiceOrderItemKind.Part && i.Status == ServiceOrderItemStatus.Approved && !i.Applied).ToList();

    public bool UnderWarranty(DateTimeOffset now) => WarrantyUntil is { } until && until > now;

    private void InvalidateQuote(DateTimeOffset now, Guid? userId)
    {
        // Mudou o orçamento depois de enviado: o link deixa de valer e é preciso reenviar (RN-SO-06).
        if (Status == ServiceOrderStatus.QuoteSent)
        {
            QuoteToken = null;
            Move(ServiceOrderStatus.Diagnosing, now, $"Orçamento v{QuoteVersion} alterado — reenviar", userId);
        }
    }

    private void Move(ServiceOrderStatus status, DateTimeOffset now, string? note, Guid? userId)
    {
        Status = status;
        _history = [.. _history, new ServiceOrderStatusChange(status, now, note, userId)];
    }

    private static string NewToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
}

public static class ServiceOrderErrors
{
    public static readonly Error NotFound = Error.NotFound("serviceorders.not_found", "Ordem de serviço não encontrada.");
    public static readonly Error InvalidType = Error.Validation("serviceorders.invalid_type", "Informe o nome do tipo, prazo de 0 a 365 dias e garantia de 0 a 3650 dias.");
    public static readonly Error InvalidOrder = Error.Validation("serviceorders.invalid_order", "Informe o cliente e o relato (até 2.000 caracteres).");
    public static readonly Error InvalidItem = Error.Validation("serviceorders.invalid_item", "Item com quantidade e preço válidos.");
    public static readonly Error NotEditable = Error.Conflict("serviceorders.not_editable", "Os itens só mudam antes da aprovação.");
    public static readonly Error CannotSendQuote = Error.Validation("serviceorders.cannot_send_quote", "Adicione itens antes de enviar o orçamento (tipo de OS com aprovação).");
    public static readonly Error QuoteOutdated = Error.Conflict("serviceorders.quote_outdated", "Este orçamento mudou ou já foi respondido. Peça o link atualizado.");
    public static readonly Error QuoteExpired = Error.Validation("serviceorders.quote_expired", "O link do orçamento expirou. Peça um novo à loja.");
    public static readonly Error OneOptionPerGroup = Error.Validation("serviceorders.one_option", "Escolha só uma opção de cada grupo.");
    public static readonly Error CannotApply = Error.Conflict("serviceorders.cannot_apply", "Só peças aprovadas e ainda não aplicadas, com a OS em execução.");
    public static readonly Error InvalidTransition = Error.Conflict("serviceorders.invalid_transition", "A OS não está na etapa certa para essa ação.");
    public static readonly Error PaymentRequired = Error.Validation("serviceorders.payment_required", "Registre o pagamento do total para entregar.");
}
