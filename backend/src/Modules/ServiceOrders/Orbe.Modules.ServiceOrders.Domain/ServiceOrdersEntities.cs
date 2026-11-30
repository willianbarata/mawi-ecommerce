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

/// <summary>Apontamento de horas (F10-BE-06): técnico, início e fim (aberto enquanto trabalha).</summary>
public sealed record ServiceOrderTimeEntry(Guid Id, Guid UserId, DateTimeOffset StartedAt, DateTimeOffset? EndedAt)
{
    public int Minutes(DateTimeOffset now) => (int)Math.Round(((EndedAt ?? now) - StartedAt).TotalMinutes);
}

/// <summary>Checklist preenchido na OS (F10-BE-03): respostas por chave do modelo; foto/assinatura guardam o id do arquivo.</summary>
public sealed record ServiceOrderChecklist(Guid TemplateId, string Name, ChecklistStage Stage, Dictionary<string, string> Answers, string? SignedBy, DateTimeOffset CompletedAt, Guid? UserId);

public enum ProofStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2,
}

/// <summary>Arte/prova enviada ao cliente (projetos e produção — F10-BE-11): arquivo, versão e decisão pelo link.</summary>
public sealed record ServiceOrderProof(Guid Id, int Version, Guid FileId, string? Note, string Token, ProofStatus Status, DateTimeOffset SentAt, string? DecidedBy, string? Comment, DateTimeOffset? DecidedAt);

/// <summary>Origem da OS: balcão, chamado público (F10-BE-12), contrato (F10-BE-10) ou garantia de outra OS (F10-BE-07).</summary>
public sealed record ServiceOrderOrigin(string Source, Guid? WarrantyOfId = null, long? WarrantyOfNumber = null, Guid? ContractId = null)
{
    public static readonly ServiceOrderOrigin Panel = new("panel");
}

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

    internal ServiceOrderItem(ServiceOrderItemKind kind, Guid itemId, Guid? variantId, string description, decimal quantity, decimal unitPrice, string? optionGroup, bool approved, bool covered, bool complementary)
        : base(Ids.New())
    {
        Covered = covered;
        Complementary = complementary;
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

    /// <summary>Peça reservada no estoque (só reservas feitas são liberadas depois).</summary>
    public bool Reserved { get; private set; }

    /// <summary>Coberto pela garantia de outra OS (RN-SO-03): não é cobrado; a peça vira custo de garantia.</summary>
    public bool Covered { get; private set; }

    /// <summary>Incluído depois da aprovação (orçamento complementar — F10-BE-06).</summary>
    public bool Complementary { get; private set; }

    public DateTimeOffset? AppliedAt { get; private set; }

    public decimal Total => decimal.Round(Quantity * UnitPrice, 2, MidpointRounding.AwayFromZero);

    internal void Decide(bool approved) => Status = approved ? ServiceOrderItemStatus.Approved : ServiceOrderItemStatus.Rejected;

    internal void ResetToProposed() => Status = ServiceOrderItemStatus.Proposed;

    internal void MarkApplied(DateTimeOffset now)
    {
        Applied = true;
        AppliedAt = now;
    }

    public void MarkReserved(bool reserved) => Reserved = reserved;
}

/// <summary>Ordem de serviço (docs/34): cliente e ativo, relato, prazo, itens com orçamento versionado e aprovação, execução, entrega e garantia.</summary>
public sealed class ServiceOrder : AggregateRoot<Guid>
{
    private static readonly ServiceOrderStatus[] Editable = [ServiceOrderStatus.Open, ServiceOrderStatus.Diagnosing, ServiceOrderStatus.QuoteSent];

    private List<ServiceOrderItem> _items = [];

    private static readonly ServiceOrderStatus[] Execution = [ServiceOrderStatus.Approved, ServiceOrderStatus.InProgress, ServiceOrderStatus.WaitingParts];

    private List<ServiceOrderStatusChange> _history = [];

    private List<ServiceOrderTimeEntry> _timeEntries = [];

    private List<ServiceOrderChecklist> _checklists = [];

    private List<ServiceOrderProof> _proofs = [];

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

    /// <summary>Orçamento complementar em aberto: etapa de execução para onde a OS volta depois da decisão.</summary>
    public ServiceOrderStatus? ResumeStatus { get; private set; }

    public string Source { get; private set; } = "panel";

    /// <summary>OS original quando esta é de garantia (RN-SO-03).</summary>
    public Guid? WarrantyOfId { get; private set; }

    public long? WarrantyOfNumber { get; private set; }

    public Guid? ContractId { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    /// <summary>Aviso de chegada da peça enquanto "aguardando peça" (F10-BE-05).</summary>
    public DateTimeOffset? PartsArrivedAt { get; private set; }

    /// <summary>Armazenagem cobrada na entrega (aparelho não retirado no prazo — F10-BE-07).</summary>
    public decimal StorageFee { get; private set; }

    public bool IsWarranty => WarrantyOfId is not null;

    /// <summary>Local do atendimento em campo (vazio = balcão).</summary>
    public string? ServiceAddress { get; private set; }

    public IReadOnlyList<ServiceOrderProof> Proofs => _proofs;

    /// <summary>Link da arte/prova pendente (busca pelo link público).</summary>
    public string? ProofToken { get; private set; }

    public IReadOnlyList<ServiceOrderTimeEntry> TimeEntries => _timeEntries;

    public IReadOnlyList<ServiceOrderChecklist> Checklists => _checklists;

    public IReadOnlyList<ServiceOrderItem> Items => _items;

    public IReadOnlyList<ServiceOrderStatusChange> History => _history;

    /// <summary>RN-SO-02: só itens aprovados contam no total (sem aprovação exigida, todos entram aprovados).</summary>
    public decimal Total => _items.Where(i => i.Status == ServiceOrderItemStatus.Approved).Sum(i => i.Total);

    public bool IsFinal => Status is ServiceOrderStatus.Closed or ServiceOrderStatus.Canceled;

    public static Result<ServiceOrder> Open(
        Guid tenantId, long number, ServiceOrderType type, Guid? customerId, string customerName, string? customerPhone, Guid? assetId, string? assetLabel,
        string report, ServiceOrderPriority priority, DateTimeOffset? dueAt, Guid? technicianUserId, Guid? userId, DateTimeOffset now, ServiceOrderOrigin? origin = null)
    {
        origin ??= ServiceOrderOrigin.Panel;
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
            RequiresApproval = type.RequiresApproval && origin.WarrantyOfId is null, // garantia: sem orçamento a aprovar
            WarrantyDays = type.WarrantyDays,
            Source = origin.Source,
            WarrantyOfId = origin.WarrantyOfId,
            WarrantyOfNumber = origin.WarrantyOfNumber,
            ContractId = origin.ContractId,
            TrackingToken = NewToken(),
            OpenedAt = now,
        };
        order._history = [new ServiceOrderStatusChange(ServiceOrderStatus.Open, now, origin.WarrantyOfNumber is { } original ? $"Garantia da OS {original}" : null, userId)];
        return order;
    }

    /// <summary>
    /// Inclui peça ou serviço. Antes da aprovação entra no orçamento; durante a execução, em OS com aprovação, entra como
    /// orçamento complementar (precisa de nova aprovação — F10-BE-06). Na OS de garantia o item coberto não é cobrado.
    /// </summary>
    public Result<ServiceOrderItem> AddItem(ServiceOrderItemKind kind, Guid itemId, Guid? variantId, string description, decimal quantity, decimal unitPrice, string? optionGroup, DateTimeOffset now, Guid? userId, bool? covered = null)
    {
        if (!Editable.Contains(Status) && !Execution.Contains(Status))
        {
            return ServiceOrderErrors.NotEditable;
        }

        if (quantity is <= 0 or > 10000 || unitPrice < 0 || string.IsNullOrWhiteSpace(description))
        {
            return ServiceOrderErrors.InvalidItem;
        }

        var isCovered = IsWarranty && (covered ?? true);
        var complementary = RequiresApproval && (Execution.Contains(Status) || ResumeStatus is not null);
        var item = new ServiceOrderItem(kind, itemId, variantId, description.Trim()[..Math.Min(description.Trim().Length, 200)], quantity, isCovered ? 0m : decimal.Round(unitPrice, 2), optionGroup,
            approved: !RequiresApproval, covered: isCovered, complementary: complementary);
        _items.Add(item);
        InvalidateQuote(now, userId);
        return item;
    }

    public Result RemoveItem(Guid itemId, DateTimeOffset now, Guid? userId)
    {
        var item = _items.FirstOrDefault(i => i.Id == itemId);
        if (item is null)
        {
            return ServiceOrderErrors.NotFound;
        }

        // Depois da aprovação só sai o que ainda não foi aprovado (complementar) ou, sem aprovação, o que não foi aplicado.
        var beforeApproval = Editable.Contains(Status) && ResumeStatus is null;
        var removable = beforeApproval || item.Status == ServiceOrderItemStatus.Proposed || (!RequiresApproval && Execution.Contains(Status));
        if (!removable || item.Applied || (!Editable.Contains(Status) && !Execution.Contains(Status)))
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

    public void Assign(Guid? technicianUserId, ServiceOrderPriority priority, DateTimeOffset? dueAt, string? serviceAddress = null)
    {
        TechnicianUserId = technicianUserId;
        Priority = priority;
        DueAt = dueAt;
        ServiceAddress = string.IsNullOrWhiteSpace(serviceAddress) ? null : serviceAddress.Trim()[..Math.Min(serviceAddress.Trim().Length, 300)];
    }

    /// <summary>Envia uma nova versão da arte/prova para aprovação pelo link (a anterior pendente deixa de valer).</summary>
    public Result<ServiceOrderProof> SendProof(Guid fileId, string? note, DateTimeOffset now)
    {
        if (IsFinal || Status == ServiceOrderStatus.Delivered || (note ?? string.Empty).Length > 500)
        {
            return ServiceOrderErrors.InvalidTransition;
        }

        var proof = new ServiceOrderProof(Ids.New(), _proofs.Count + 1, fileId, string.IsNullOrWhiteSpace(note) ? null : note.Trim(), NewToken(), ProofStatus.Pending, now, null, null, null);
        _proofs = [.. _proofs.Select(p => p.Status == ProofStatus.Pending ? p with { Status = ProofStatus.Rejected, Comment = "Substituída por nova versão", DecidedAt = now } : p), proof];
        _history = [.. _history, new ServiceOrderStatusChange(Status, now, $"Arte/prova v{proof.Version} enviada para aprovação", null)];
        ProofToken = proof.Token;
        return proof;
    }

    public ServiceOrderProof? ProofByToken(string token) => _proofs.FirstOrDefault(p => p.Token == token);

    /// <summary>Decisão do cliente sobre a arte/prova (só a versão pendente).</summary>
    public Result DecideProof(string token, bool approve, string decidedBy, string? comment, DateTimeOffset now)
    {
        var proof = ProofByToken(token);
        if (proof is null || proof.Status != ProofStatus.Pending)
        {
            return ServiceOrderErrors.QuoteOutdated;
        }

        if (string.IsNullOrWhiteSpace(decidedBy) || (comment ?? string.Empty).Length > 1000 || (!approve && string.IsNullOrWhiteSpace(comment)))
        {
            return ServiceOrderErrors.InvalidOrder;
        }

        var name = decidedBy.Trim()[..Math.Min(decidedBy.Trim().Length, 120)];
        ProofToken = null;
        _proofs = _proofs.Select(p => p.Id == proof.Id ? p with { Status = approve ? ProofStatus.Approved : ProofStatus.Rejected, DecidedBy = name, Comment = comment?.Trim(), DecidedAt = now } : p).ToList();
        _history = [.. _history, new ServiceOrderStatusChange(Status, now, $"Arte/prova v{proof.Version} {(approve ? "aprovada" : "com ajustes pedidos")} por {name}", null)];
        return Result.Success();
    }

    /// <summary>Envia o orçamento: nova versão, novo link (o anterior deixa de valer) e validade de 7 dias (RN-SO-06).</summary>
    public Result SendQuote(DateTimeOffset now, Guid? userId, int validityDays = 7)
    {
        // Complementar: na execução, com itens novos ainda não aprovados; os já aprovados continuam valendo.
        var complementary = ResumeStatus is not null || Execution.Contains(Status);
        if (!RequiresApproval || _items.Count == 0 || !(Editable.Contains(Status) || Execution.Contains(Status))
            || (complementary && !_items.Any(i => i.Status == ServiceOrderItemStatus.Proposed)))
        {
            return ServiceOrderErrors.CannotSendQuote;
        }

        if (Execution.Contains(Status))
        {
            ResumeStatus = Status;
        }

        QuoteVersion++;
        QuoteToken = NewToken();
        QuoteExpiresAt = now.AddDays(validityDays);
        if (!complementary)
        {
            _items.ForEach(i => i.ResetToProposed());
        }

        Move(ServiceOrderStatus.QuoteSent, now, complementary ? $"Orçamento complementar v{QuoteVersion} enviado" : $"Orçamento v{QuoteVersion} enviado", userId);
        return Result.Success();
    }

    /// <summary>Itens que o cliente decide nesta versão (no complementar, só os novos).</summary>
    public IReadOnlyList<ServiceOrderItem> QuoteItems() => ResumeStatus is null ? _items : _items.Where(i => i.Status == ServiceOrderItemStatus.Proposed).ToList();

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

        var decidable = QuoteItems();
        if (approvedItemIds.Any(id => decidable.All(i => i.Id != id)))
        {
            return ServiceOrderErrors.NotFound;
        }

        var groups = decidable.Where(i => i.OptionGroup is not null && approvedItemIds.Contains(i.Id)).GroupBy(i => i.OptionGroup);
        if (groups.Any(g => g.Count() > 1))
        {
            return ServiceOrderErrors.OneOptionPerGroup;
        }

        foreach (var item in decidable)
        {
            item.Decide(approvedItemIds.Contains(item.Id));
        }

        ApprovedBy = string.IsNullOrWhiteSpace(approvedBy) ? null : approvedBy.Trim()[..Math.Min(approvedBy.Trim().Length, 120)];
        DecidedAt = now;
        QuoteToken = null; // decisão tomada: o link não aceita outra.
        var any = decidable.Any(i => i.Status == ServiceOrderItemStatus.Approved);
        if (ResumeStatus is { } resume)
        {
            // Complementar: a OS volta para a etapa de execução em que estava.
            ResumeStatus = null;
            Move(resume, now, $"Orçamento complementar v{QuoteVersion} {(any ? "aprovado" : "reprovado")} por {ApprovedBy ?? "cliente"}", userId);
            return Result.Success();
        }

        Move(any ? ServiceOrderStatus.Approved : ServiceOrderStatus.Rejected, now, $"Orçamento v{QuoteVersion} {(any ? "aprovado" : "reprovado")} por {ApprovedBy ?? "cliente"}", userId);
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
            (ServiceOrderStatus.InProgress, ServiceOrderStatus.Completed) => _items.Where(i => i.Kind == ServiceOrderItemKind.Part && i.Status == ServiceOrderItemStatus.Approved).All(i => i.Applied)
                && _items.All(i => i.Status != ServiceOrderItemStatus.Proposed),
            _ => false,
        };
        if (!allowed)
        {
            return ServiceOrderErrors.InvalidTransition;
        }

        if (Status == ServiceOrderStatus.WaitingParts)
        {
            PartsArrivedAt = null;
        }

        if (target == ServiceOrderStatus.Completed)
        {
            CompletedAt = now;
            StopAllTimers(now);
        }

        Move(target, now, note, userId);
        return Result.Success();
    }

    /// <summary>Entrega (com a venda já paga ou sem valor): inicia a garantia. OS reprovada também é entregue (devolução do aparelho).</summary>
    public Result Deliver(Guid? orderId, DateTimeOffset now, Guid? userId, decimal storageFee = 0m)
    {
        if (Status is not (ServiceOrderStatus.Completed or ServiceOrderStatus.Rejected))
        {
            return ServiceOrderErrors.InvalidTransition;
        }

        OrderId = orderId;
        StorageFee = storageFee;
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
        ResumeStatus = null;
        StopAllTimers(now);
        Move(ServiceOrderStatus.Canceled, now, CancelReason, userId);
        return Result.Success();
    }

    /// <summary>Peças aprovadas ainda não aplicadas.</summary>
    public IReadOnlyList<ServiceOrderItem> PendingParts() =>
        _items.Where(i => i.Kind == ServiceOrderItemKind.Part && i.Status == ServiceOrderItemStatus.Approved && !i.Applied).ToList();

    /// <summary>Peças com reserva feita e ainda não aplicadas (liberadas no cancelamento).</summary>
    public IReadOnlyList<ServiceOrderItem> ReservedParts() => _items.Where(i => i.Reserved && !i.Applied).ToList();

    /// <summary>Inicia o apontamento do técnico (um aberto por pessoa).</summary>
    public Result StartTimer(Guid userId, DateTimeOffset now)
    {
        if (Status is not (ServiceOrderStatus.Open or ServiceOrderStatus.Diagnosing or ServiceOrderStatus.Approved or ServiceOrderStatus.InProgress))
        {
            return ServiceOrderErrors.InvalidTransition;
        }

        if (_timeEntries.Any(t => t.UserId == userId && t.EndedAt is null))
        {
            return ServiceOrderErrors.TimerRunning;
        }

        _timeEntries = [.. _timeEntries, new ServiceOrderTimeEntry(Ids.New(), userId, now, null)];
        return Result.Success();
    }

    public Result StopTimer(Guid userId, DateTimeOffset now)
    {
        var open = _timeEntries.FirstOrDefault(t => t.UserId == userId && t.EndedAt is null);
        if (open is null)
        {
            return ServiceOrderErrors.NoTimer;
        }

        _timeEntries = _timeEntries.Select(t => t == open ? t with { EndedAt = now } : t).ToList();
        return Result.Success();
    }

    public int WorkedMinutes(DateTimeOffset now) => _timeEntries.Sum(t => t.Minutes(now));

    /// <summary>Registra (ou substitui) o checklist do modelo; o modelo valida os obrigatórios e os tipos.</summary>
    public Result SaveChecklist(ChecklistTemplate template, IReadOnlyDictionary<string, string> answers, string? signedBy, DateTimeOffset now, Guid? userId)
    {
        if (IsFinal || Status == ServiceOrderStatus.Delivered)
        {
            return ServiceOrderErrors.InvalidTransition;
        }

        var clean = template.Validate(answers);
        if (clean.IsFailure)
        {
            return clean.Error;
        }

        var entry = new ServiceOrderChecklist(template.Id, template.Name, template.Stage, clean.Value, string.IsNullOrWhiteSpace(signedBy) ? null : signedBy.Trim()[..Math.Min(signedBy.Trim().Length, 120)], now, userId);
        _checklists = [.. _checklists.Where(c => c.TemplateId != template.Id), entry];
        return Result.Success();
    }

    /// <summary>Peça aguardada entrou no estoque: registra o aviso na OS (F10-BE-05).</summary>
    public bool NotifyPartArrived(string partName, DateTimeOffset now)
    {
        if (Status != ServiceOrderStatus.WaitingParts || PartsArrivedAt is not null)
        {
            return false;
        }

        PartsArrivedAt = now;
        _history = [.. _history, new ServiceOrderStatusChange(Status, now, $"Peça disponível no estoque: {partName}", null)];
        return true;
    }

    /// <summary>Armazenagem (F10-BE-07): diária depois da carência, contada da conclusão até a entrega.</summary>
    public decimal StorageFeeAt(DateTimeOffset now, int graceDays, decimal feePerDay)
    {
        if (Status != ServiceOrderStatus.Completed || CompletedAt is not { } done || feePerDay <= 0)
        {
            return 0m;
        }

        var days = (int)Math.Floor((now - done).TotalDays) - graceDays;
        return days > 0 ? decimal.Round(days * feePerDay, 2) : 0m;
    }

    private void StopAllTimers(DateTimeOffset now) => _timeEntries = _timeEntries.Select(t => t.EndedAt is null ? t with { EndedAt = now } : t).ToList();

    public bool UnderWarranty(DateTimeOffset now) => WarrantyUntil is { } until && until > now;

    private void InvalidateQuote(DateTimeOffset now, Guid? userId)
    {
        // Mudou o orçamento depois de enviado: o link deixa de valer e é preciso reenviar (RN-SO-06).
        if (Status == ServiceOrderStatus.QuoteSent)
        {
            QuoteToken = null;
            var back = ResumeStatus ?? ServiceOrderStatus.Diagnosing;
            ResumeStatus = null;
            Move(back, now, $"Orçamento v{QuoteVersion} alterado — reenviar", userId);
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
    public static readonly Error TimerRunning = Error.Conflict("serviceorders.timer_running", "Você já está com o apontamento aberto nesta OS.");
    public static readonly Error NoTimer = Error.Conflict("serviceorders.no_timer", "Não há apontamento aberto seu nesta OS.");
    public static readonly Error NotUnderWarranty = Error.Validation("serviceorders.not_under_warranty", "A garantia desta OS não está vigente.");
    public static readonly Error InvalidChecklist = Error.Validation("serviceorders.invalid_checklist", "Modelo de checklist com nome e de 1 a 60 itens (chave e rótulo).");
    public static readonly Error ChecklistIncomplete = Error.Validation("serviceorders.checklist_incomplete", "Preencha os itens obrigatórios do checklist.");
    public static readonly Error InvalidContract = Error.Validation("serviceorders.invalid_contract", "Contrato com cliente, periodicidade de 1 a 24 meses e início válido.");
    public static readonly Error InvalidVisit = Error.Validation("serviceorders.invalid_visit", "Visita com técnico, início e duração de 15 min a 12 h.");
    public static readonly Error VisitConflict = Error.Conflict("serviceorders.visit_conflict", "O técnico já tem visita nesse horário.");
    public static readonly Error InvalidLocation = Error.Validation("serviceorders.invalid_location", "Localização inválida.");
    public static readonly Error NotYours = Error.NotFound("serviceorders.not_found", "Ordem de serviço não encontrada.");
    public static readonly Error TooManyRequests = Error.Validation("serviceorders.too_many_requests", "Já recebemos seus chamados de hoje. A loja vai entrar em contato.");
}

/// <summary>Configurações da OS por empresa: armazenagem (F10-BE-07) e avisos.</summary>
public sealed class ServiceOrdersSettings : AggregateRoot<Guid>
{
    private ServiceOrdersSettings()
    {
    }

    private ServiceOrdersSettings(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    /// <summary>Dias sem cobrança depois da conclusão.</summary>
    public int StorageGraceDays { get; private set; } = 30;

    /// <summary>Diária de armazenagem (0 = não cobra).</summary>
    public decimal StorageFeePerDay { get; private set; }

    /// <summary>Avisar o cliente por WhatsApp quando a OS for concluída ("pronto para retirada").</summary>
    public bool ReadyNotice { get; private set; } = true;

    /// <summary>Aceitar chamados pelo site da loja (F10-BE-12).</summary>
    public bool PublicRequests { get; private set; } = true;

    public static ServiceOrdersSettings CreateDefault(Guid tenantId) => new(tenantId);

    public Result Update(int graceDays, decimal feePerDay, bool readyNotice, bool publicRequests)
    {
        if (graceDays is < 0 or > 365 || feePerDay is < 0 or > 10000)
        {
            return Error.Validation("serviceorders.invalid_settings", "Carência de 0 a 365 dias e diária de 0 a R$ 10.000.");
        }

        StorageGraceDays = graceDays;
        StorageFeePerDay = decimal.Round(feePerDay, 2);
        ReadyNotice = readyNotice;
        PublicRequests = publicRequests;
        return Result.Success();
    }
}

public enum ChecklistStage
{
    Entry = 0,
    Exit = 1,
}

public enum ChecklistFieldType
{
    YesNo = 0,
    Text = 1,
    Number = 2,
    Photo = 3,
    Signature = 4,

    /// <summary>Marcação de avarias no desenho (veículo/aparelho): zonas separadas por vírgula.</summary>
    Damage = 5,
}

public sealed record ChecklistField(string Key, string Label, ChecklistFieldType Type, bool Required);

/// <summary>Modelo de checklist (F10-BE-03): entrada ou saída, itens com tipo e obrigatoriedade; vale para os tipos de OS escolhidos.</summary>
public sealed class ChecklistTemplate : AggregateRoot<Guid>
{
    private List<ChecklistField> _fields = [];

    private List<Guid> _typeIds = [];

    private ChecklistTemplate()
    {
    }

    private ChecklistTemplate(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public string Name { get; private set; } = string.Empty;

    public ChecklistStage Stage { get; private set; }

    public bool IsActive { get; private set; } = true;

    public IReadOnlyList<ChecklistField> Fields => _fields;

    /// <summary>Tipos de OS em que aparece (vazio = todos).</summary>
    public IReadOnlyList<Guid> TypeIds => _typeIds;

    public static Result<ChecklistTemplate> Create(Guid tenantId, string name, ChecklistStage stage, IReadOnlyList<ChecklistField> fields, IReadOnlyList<Guid>? typeIds)
    {
        var t = new ChecklistTemplate(tenantId);
        var r = t.Update(name, stage, fields, typeIds, true);
        return r.IsFailure ? r.Error : t;
    }

    public Result Update(string name, ChecklistStage stage, IReadOnlyList<ChecklistField> fields, IReadOnlyList<Guid>? typeIds, bool active)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 80 || fields is not { Count: > 0 and <= 60 } || !Enum.IsDefined(stage)
            || fields.Any(f => string.IsNullOrWhiteSpace(f.Key) || f.Key.Length > 40 || string.IsNullOrWhiteSpace(f.Label) || f.Label.Length > 120 || !Enum.IsDefined(f.Type))
            || fields.Select(f => f.Key.Trim()).Distinct().Count() != fields.Count)
        {
            return ServiceOrderErrors.InvalidChecklist;
        }

        Name = name.Trim();
        Stage = stage;
        _fields = fields.Select(f => f with { Key = f.Key.Trim(), Label = f.Label.Trim() }).ToList();
        _typeIds = (typeIds ?? []).Distinct().ToList();
        IsActive = active;
        return Result.Success();
    }

    public bool AppliesTo(Guid typeId) => IsActive && (_typeIds.Count == 0 || _typeIds.Contains(typeId));

    /// <summary>Confere obrigatórios e formatos; devolve só as chaves do modelo.</summary>
    public Result<Dictionary<string, string>> Validate(IReadOnlyDictionary<string, string> answers)
    {
        var clean = new Dictionary<string, string>();
        foreach (var f in _fields)
        {
            var value = answers.TryGetValue(f.Key, out var v) ? v?.Trim() ?? string.Empty : string.Empty;
            if (value.Length == 0)
            {
                if (f.Required)
                {
                    return ServiceOrderErrors.ChecklistIncomplete;
                }

                continue;
            }

            var ok = f.Type switch
            {
                ChecklistFieldType.YesNo => value is "yes" or "no" or "na",
                ChecklistFieldType.Number => decimal.TryParse(value, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out _),
                ChecklistFieldType.Photo => value.Split(',').All(x => Guid.TryParse(x, out _)) && value.Split(',').Length <= 10,
                ChecklistFieldType.Signature => Guid.TryParse(value, out _),
                ChecklistFieldType.Damage => value.Length <= 300,
                _ => value.Length <= 1000,
            };
            if (!ok)
            {
                return ServiceOrderErrors.ChecklistIncomplete;
            }

            clean[f.Key] = value;
        }

        return clean;
    }

    /// <summary>Ids de arquivos (fotos e assinatura) citados nas respostas.</summary>
    public IReadOnlyList<Guid> FileIds(IReadOnlyDictionary<string, string> answers) =>
        _fields.Where(f => f.Type is ChecklistFieldType.Photo or ChecklistFieldType.Signature)
            .SelectMany(f => answers.TryGetValue(f.Key, out var v) ? v.Split(',', StringSplitOptions.RemoveEmptyEntries) : [])
            .Select(x => Guid.TryParse(x, out var id) ? id : Guid.Empty).Where(id => id != Guid.Empty).Distinct().ToList();
}

/// <summary>
/// Contrato de manutenção (F10-BE-10): periodicidade em meses a partir do início; cada visita vira uma OS preventiva
/// gerada alguns dias antes, com o prazo na data prevista (CA-SO-04).
/// </summary>
public sealed class MaintenanceContract : AggregateRoot<Guid>
{
    private MaintenanceContract()
    {
    }

    private MaintenanceContract(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public string Name { get; private set; } = string.Empty;

    public Guid CustomerId { get; private set; }

    public string CustomerName { get; private set; } = string.Empty;

    public string? CustomerPhone { get; private set; }

    public Guid? AssetId { get; private set; }

    public string? AssetLabel { get; private set; }

    public Guid TypeId { get; private set; }

    /// <summary>Serviços incluídos (vira o relato da OS preventiva).</summary>
    public string Services { get; private set; } = string.Empty;

    public int IntervalMonths { get; private set; }

    public DateOnly StartDate { get; private set; }

    public DateOnly? EndDate { get; private set; }

    /// <summary>Antecedência da geração (padrão 7 dias).</summary>
    public int LeadDays { get; private set; } = 7;

    /// <summary>Valor recorrente (informativo; a cobrança recorrente vem com o módulo de recorrência).</summary>
    public decimal Value { get; private set; }

    public int Generated { get; private set; }

    public bool IsActive { get; private set; } = true;

    public DateOnly NextDueDate => DueDate(Generated);

    public static Result<MaintenanceContract> Create(Guid tenantId, string name, Guid customerId, string customerName, string? customerPhone, Guid? assetId, string? assetLabel, Guid typeId,
        string services, int intervalMonths, DateOnly start, DateOnly? end, int leadDays, decimal value)
    {
        var c = new MaintenanceContract(tenantId) { CustomerId = customerId, CustomerName = customerName, CustomerPhone = customerPhone, AssetId = assetId, AssetLabel = assetLabel };
        var r = c.Update(name, typeId, services, intervalMonths, start, end, leadDays, value, true);
        return r.IsFailure ? r.Error : c;
    }

    public Result Update(string name, Guid typeId, string services, int intervalMonths, DateOnly start, DateOnly? end, int leadDays, decimal value, bool active)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 120 || intervalMonths is < 1 or > 24 || leadDays is < 0 or > 60 || value < 0
            || (end is { } e && e < start) || (services ?? string.Empty).Length > 2000 || (Generated > 0 && start != StartDate))
        {
            return ServiceOrderErrors.InvalidContract;
        }

        Name = name.Trim();
        TypeId = typeId;
        Services = string.IsNullOrWhiteSpace(services) ? $"Manutenção preventiva — {Name}" : services.Trim();
        IntervalMonths = intervalMonths;
        StartDate = start;
        EndDate = end;
        LeadDays = leadDays;
        Value = decimal.Round(value, 2);
        IsActive = active;
        return Result.Success();
    }

    /// <summary>Data da n-ésima visita (0 = primeira): início + (n+1) × periodicidade, sem acumular desvio de fim de mês.</summary>
    public DateOnly DueDate(int index) => StartDate.AddMonths(IntervalMonths * (index + 1));

    /// <summary>Próximas visitas a gerar até a data (com a antecedência), respeitando o fim do contrato.</summary>
    public IReadOnlyList<DateOnly> DueUntil(DateOnly today)
    {
        var list = new List<DateOnly>();
        if (!IsActive)
        {
            return list;
        }

        for (var i = Generated; i < Generated + 60; i++)
        {
            var due = DueDate(i);
            if ((EndDate is { } end && due > end) || due.AddDays(-LeadDays) > today)
            {
                break;
            }

            list.Add(due);
        }

        return list;
    }

    public void MarkGenerated() => Generated++;
}

public enum VisitStatus
{
    Scheduled = 0,
    InProgress = 1,
    Done = 2,
    Canceled = 3,
}

/// <summary>
/// Visita em campo (F10-BE-09): técnico, janela, endereço, check-in e check-out com hora e geolocalização,
/// relato do técnico e assinatura do cliente (arquivo "service_order_photo").
/// </summary>
public sealed class ServiceVisit : AggregateRoot<Guid>
{
    private ServiceVisit()
    {
    }

    private ServiceVisit(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public Guid OrderId { get; private set; }

    public long OrderNumber { get; private set; }

    public string CustomerName { get; private set; } = string.Empty;

    public string? CustomerPhone { get; private set; }

    public string? AssetLabel { get; private set; }

    public string? Address { get; private set; }

    public Guid TechnicianUserId { get; private set; }

    public DateTimeOffset StartAt { get; private set; }

    public DateTimeOffset EndAt { get; private set; }

    public VisitStatus Status { get; private set; }

    public DateTimeOffset? CheckInAt { get; private set; }

    public double? CheckInLatitude { get; private set; }

    public double? CheckInLongitude { get; private set; }

    public DateTimeOffset? CheckOutAt { get; private set; }

    public double? CheckOutLatitude { get; private set; }

    public double? CheckOutLongitude { get; private set; }

    public string? Notes { get; private set; }

    public string? SignedBy { get; private set; }

    public Guid? SignatureFileId { get; private set; }

    public bool Active => Status is VisitStatus.Scheduled or VisitStatus.InProgress;

    public static Result<ServiceVisit> Schedule(Guid tenantId, ServiceOrder order, Guid technicianUserId, DateTimeOffset startAt, int durationMinutes, string? address)
    {
        if (technicianUserId == Guid.Empty || durationMinutes is < 15 or > 720 || order.IsFinal || order.Status == ServiceOrderStatus.Delivered)
        {
            return ServiceOrderErrors.InvalidVisit;
        }

        var addr = string.IsNullOrWhiteSpace(address) ? order.ServiceAddress : address.Trim();
        return new ServiceVisit(tenantId)
        {
            OrderId = order.Id,
            OrderNumber = order.Number,
            CustomerName = order.CustomerName,
            CustomerPhone = order.CustomerPhone,
            AssetLabel = order.AssetLabel,
            Address = addr is null ? null : addr[..Math.Min(addr.Length, 300)],
            TechnicianUserId = technicianUserId,
            StartAt = startAt,
            EndAt = startAt.AddMinutes(durationMinutes),
            Status = VisitStatus.Scheduled,
        };
    }

    public bool Overlaps(DateTimeOffset start, DateTimeOffset end) => Active && StartAt < end && EndAt > start;

    public Result CheckIn(double? latitude, double? longitude, DateTimeOffset now)
    {
        if (Status != VisitStatus.Scheduled)
        {
            return ServiceOrderErrors.InvalidTransition;
        }

        if (!ValidLocation(latitude, longitude))
        {
            return ServiceOrderErrors.InvalidLocation;
        }

        Status = VisitStatus.InProgress;
        CheckInAt = now;
        CheckInLatitude = latitude;
        CheckInLongitude = longitude;
        return Result.Success();
    }

    public Result CheckOut(double? latitude, double? longitude, string? notes, string? signedBy, Guid? signatureFileId, DateTimeOffset now)
    {
        if (Status != VisitStatus.InProgress)
        {
            return ServiceOrderErrors.InvalidTransition;
        }

        if (!ValidLocation(latitude, longitude) || (notes ?? string.Empty).Length > 2000)
        {
            return ServiceOrderErrors.InvalidLocation;
        }

        Status = VisitStatus.Done;
        CheckOutAt = now;
        CheckOutLatitude = latitude;
        CheckOutLongitude = longitude;
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        SignedBy = string.IsNullOrWhiteSpace(signedBy) ? null : signedBy.Trim()[..Math.Min(signedBy.Trim().Length, 120)];
        SignatureFileId = signatureFileId;
        return Result.Success();
    }

    public Result Cancel()
    {
        if (Status != VisitStatus.Scheduled)
        {
            return ServiceOrderErrors.InvalidTransition;
        }

        Status = VisitStatus.Canceled;
        return Result.Success();
    }

    /// <summary>Sem permissão de localização o check-in vale sem coordenadas; com elas, precisam ser válidas.</summary>
    private static bool ValidLocation(double? lat, double? lng) =>
        (lat is null && lng is null) || (lat is >= -90 and <= 90 && lng is >= -180 and <= 180);
}

