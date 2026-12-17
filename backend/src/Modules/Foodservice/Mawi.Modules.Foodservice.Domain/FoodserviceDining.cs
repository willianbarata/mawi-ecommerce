using System.Security.Cryptography;
using Mawi.SharedKernel.Domain;
using Mawi.SharedKernel.Results;

namespace Mawi.Modules.Foodservice.Domain;

// ============================================================
// Salão (F8-BE-01..04): áreas, mesas com QR exclusivo, comandas e conta.
// ============================================================

public sealed class DiningArea : AggregateRoot<Guid>
{
    private DiningArea()
    {
    }

    private DiningArea(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public string Name { get; private set; } = string.Empty;

    public int Order { get; private set; }

    public static Result<DiningArea> Create(Guid tenantId, string name, int order)
    {
        var area = new DiningArea(tenantId);
        var r = area.Update(name, order);
        return r.IsFailure ? r.Error : area;
    }

    public Result Update(string name, int order)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 80)
        {
            return FoodserviceErrors.InvalidName;
        }

        Name = name.Trim();
        Order = Math.Max(0, order);
        return Result.Success();
    }
}

public sealed class DiningTable : AggregateRoot<Guid>
{
    private DiningTable()
    {
    }

    private DiningTable(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public Guid AreaId { get; private set; }

    /// <summary>Número/nome exibido ("12", "Varanda 3").</summary>
    public string Number { get; private set; } = string.Empty;

    public int Seats { get; private set; }

    /// <summary>Código do QR da mesa (128 bits aleatórios): o cliente pede pelo celular sem login.</summary>
    public string QrToken { get; private set; } = string.Empty;

    public bool IsActive { get; private set; } = true;

    /// <summary>Cliente chamou o garçom pelo QR (some quando o garçom atende).</summary>
    public DateTimeOffset? WaiterCalledAt { get; private set; }

    public static Result<DiningTable> Create(Guid tenantId, Guid areaId, string number, int seats, bool isActive)
    {
        var table = new DiningTable(tenantId) { QrToken = NewToken() };
        var r = table.Update(areaId, number, seats, isActive);
        return r.IsFailure ? r.Error : table;
    }

    public Result Update(Guid areaId, string number, int seats, bool isActive)
    {
        if (string.IsNullOrWhiteSpace(number) || number.Trim().Length > 20 || seats is < 1 or > 100)
        {
            return FoodserviceErrors.InvalidTable;
        }

        AreaId = areaId;
        Number = number.Trim();
        Seats = seats;
        IsActive = isActive;
        return Result.Success();
    }

    /// <summary>Gera um QR novo (o impresso antigo deixa de funcionar).</summary>
    public void RegenerateQr() => QrToken = NewToken();

    public void CallWaiter(DateTimeOffset now) => WaiterCalledAt = now;

    public void WaiterAttended() => WaiterCalledAt = null;

    public static string NewToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
}

public enum TabStatus
{
    Open = 0,

    /// <summary>Cliente/garçom pediu a conta: pré-conta.</summary>
    BillRequested = 1,
    Closed = 2,
    Canceled = 3,
}

public enum TabItemStatus
{
    /// <summary>Lançado, ainda não foi para a cozinha (pode ser removido livremente).</summary>
    Pending = 0,

    /// <summary>Pedido pelo QR da mesa aguardando aprovação do garçom.</summary>
    AwaitingApproval = 1,
    Sent = 2,
    Canceled = 3,
}

public sealed record TabModifier(Guid GroupId, Guid OptionId, int Quantity);

public sealed record TabItem(
    Guid Id,
    Guid ClientId,
    Guid ItemId,
    Guid? VariantId,
    string Name,
    decimal Quantity,
    decimal UnitPrice,
    decimal Total,
    string? Notes,
    IReadOnlyList<TabModifier> Modifiers,
    IReadOnlyList<string> ModifierLabels,
    TabItemStatus Status,
    string Source,
    DateTimeOffset AddedAt,
    string? AddedBy,
    DateTimeOffset? SentAt,
    string? CancelReason);

public sealed record TabPayment(Guid Id, string Method, decimal Amount, decimal? Received, string? Reference, DateTimeOffset At, string? By);

/// <summary>Conta calculada (CA-FOOD-04): itens + taxa de serviço + couvert, dividida em partes e com o que já foi pago.</summary>
public sealed record TabBill(decimal Items, decimal ServiceFee, decimal Couvert, decimal Total, decimal Paid, decimal Balance, IReadOnlyList<decimal> Parts);

public sealed class Tab : AggregateRoot<Guid>
{
    private List<TabItem> _items = [];
    private List<TabPayment> _payments = [];

    private Tab()
    {
    }

    private Tab(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    /// <summary>Mesa (nulo = comanda individual: cartão/pulseira).</summary>
    public Guid? TableId { get; private set; }

    /// <summary>"Mesa 12" ou "Comanda 45".</summary>
    public string Label { get; private set; } = string.Empty;

    public int People { get; private set; }

    public string? CustomerName { get; private set; }

    public Guid? WaiterId { get; private set; }

    public string? WaiterName { get; private set; }

    public TabStatus Status { get; private set; }

    public DateTimeOffset OpenedAt { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    /// <summary>RN-FOOD-07: cliente pode recusar a taxa de serviço (registrado).</summary>
    public bool ServiceFeeRemoved { get; private set; }

    public string? ServiceFeeRemovedBy { get; private set; }

    /// <summary>Pedido de Vendas gerado no fechamento (RN-FOOD-08).</summary>
    public Guid? OrderId { get; private set; }

    public long? OrderNumber { get; private set; }

    public IReadOnlyList<TabItem> Items => _items;

    public IReadOnlyList<TabPayment> Payments => _payments;

    public bool IsOpen => Status is TabStatus.Open or TabStatus.BillRequested;

    public IEnumerable<TabItem> BillableItems => _items.Where(i => i.Status != TabItemStatus.Canceled && i.Status != TabItemStatus.AwaitingApproval);

    public decimal ItemsTotal => BillableItems.Sum(i => i.Total);

    public decimal Paid => _payments.Sum(p => p.Amount);

    public static Result<Tab> Open(Guid tenantId, Guid? tableId, string label, int people, string? customerName, Guid? waiterId, string? waiterName, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(label) || label.Trim().Length > 40 || people is < 1 or > 100)
        {
            return FoodserviceErrors.InvalidTab;
        }

        return new Tab(tenantId)
        {
            TableId = tableId,
            Label = label.Trim(),
            People = people,
            CustomerName = string.IsNullOrWhiteSpace(customerName) ? null : customerName.Trim(),
            WaiterId = waiterId,
            WaiterName = waiterName,
            Status = TabStatus.Open,
            OpenedAt = now,
        };
    }

    /// <summary>
    /// Lança itens já precificados pelo servidor. <paramref name="clientId"/> repetido é ignorado (CA-FOOD-05: o app do
    /// garçom reenvia o que lançou sem internet e nada duplica).
    /// </summary>
    public Result<IReadOnlyList<TabItem>> AddItems(IEnumerable<TabItem> items)
    {
        if (!IsOpen)
        {
            return FoodserviceErrors.TabClosed;
        }

        var added = new List<TabItem>();
        foreach (var item in items)
        {
            if (_items.Any(i => i.ClientId == item.ClientId) || added.Any(i => i.ClientId == item.ClientId))
            {
                continue;
            }

            added.Add(item);
        }

        if (added.Count > 0)
        {
            _items = [.. _items, .. added];
            if (Status == TabStatus.BillRequested && added.Any(a => a.Status != TabItemStatus.AwaitingApproval))
            {
                Status = TabStatus.Open;
            }
        }

        return added;
    }

    /// <summary>Envia para a cozinha os itens lançados e ainda não enviados; devolve os enviados agora.</summary>
    public IReadOnlyList<TabItem> SendPending(DateTimeOffset now)
    {
        var pending = _items.Where(i => i.Status == TabItemStatus.Pending).ToList();
        if (pending.Count == 0)
        {
            return [];
        }

        _items = _items.Select(i => i.Status == TabItemStatus.Pending ? i with { Status = TabItemStatus.Sent, SentAt = now } : i).ToList();
        return _items.Where(i => pending.Any(p => p.Id == i.Id)).ToList();
    }

    public Result ApproveCustomerItems()
    {
        if (!IsOpen)
        {
            return FoodserviceErrors.TabClosed;
        }

        _items = _items.Select(i => i.Status == TabItemStatus.AwaitingApproval ? i with { Status = TabItemStatus.Pending } : i).ToList();
        return Result.Success();
    }

    /// <summary>
    /// Remove/cancela um item. Antes de ir para a cozinha sai livremente; depois (RN-FOOD-05) só com permissão e motivo,
    /// e a praça recebe o aviso de cancelamento.
    /// </summary>
    public Result<TabItem> CancelItem(Guid itemId, string? reason, bool canCancelSent)
    {
        if (!IsOpen)
        {
            return FoodserviceErrors.TabClosed;
        }

        var item = _items.FirstOrDefault(i => i.Id == itemId);
        if (item is null || item.Status == TabItemStatus.Canceled)
        {
            return FoodserviceErrors.NotFound;
        }

        if (item.Status == TabItemStatus.Sent)
        {
            if (!canCancelSent)
            {
                return FoodserviceErrors.CancelSentForbidden;
            }

            if (string.IsNullOrWhiteSpace(reason))
            {
                return FoodserviceErrors.ReasonRequired;
            }
        }

        var canceled = item with { Status = TabItemStatus.Canceled, CancelReason = reason?.Trim() };
        _items = _items.Select(i => i.Id == itemId ? canceled : i).ToList();
        return canceled;
    }

    /// <summary>Tira itens desta comanda (transferência para outra mesa).</summary>
    public Result<IReadOnlyList<TabItem>> TakeItems(IReadOnlyCollection<Guid>? itemIds)
    {
        if (!IsOpen)
        {
            return FoodserviceErrors.TabClosed;
        }

        var moving = _items.Where(i => i.Status != TabItemStatus.Canceled && (itemIds is null || itemIds.Count == 0 || itemIds.Contains(i.Id))).ToList();
        if (moving.Count == 0)
        {
            return FoodserviceErrors.Empty;
        }

        _items = _items.Where(i => !moving.Contains(i)).ToList();
        return moving;
    }

    /// <summary>Recebe itens transferidos (já precificados e com o status de cozinha preservado).</summary>
    public Result Receive(IEnumerable<TabItem> items, IEnumerable<TabPayment>? payments = null)
    {
        if (!IsOpen)
        {
            return FoodserviceErrors.TabClosed;
        }

        _items = [.. _items, .. items];
        if (payments is not null)
        {
            _payments = [.. _payments, .. payments];
        }

        return Result.Success();
    }

    /// <summary>Junção: esta comanda vira a principal e a outra é encerrada sem venda.</summary>
    public Result<(IReadOnlyList<TabItem> Items, IReadOnlyList<TabPayment> Payments)> MergeOut(DateTimeOffset now)
    {
        if (!IsOpen)
        {
            return FoodserviceErrors.TabClosed;
        }

        var items = _items.Where(i => i.Status != TabItemStatus.Canceled).ToList();
        var payments = _payments.ToList();
        _items = _items.Where(i => i.Status == TabItemStatus.Canceled).ToList();
        _payments = [];
        Status = TabStatus.Canceled;
        ClosedAt = now;
        return (items, payments);
    }

    public void MoveToTable(Guid tableId, string label)
    {
        TableId = tableId;
        Label = label;
    }

    public Result RequestBill()
    {
        if (!IsOpen)
        {
            return FoodserviceErrors.TabClosed;
        }

        Status = TabStatus.BillRequested;
        return Result.Success();
    }

    public void SetServiceFee(bool removed, string? by)
    {
        ServiceFeeRemoved = removed;
        ServiceFeeRemovedBy = removed ? by : null;
    }

    public void SetPeople(int people) => People = Math.Clamp(people, 1, 100);

    /// <summary>
    /// CA-FOOD-04: total = itens + serviço (% sobre os itens, se não foi recusado) + couvert × pessoas; dividido em
    /// <paramref name="parts"/> partes iguais (centavos que sobram vão para as primeiras).
    /// </summary>
    public TabBill Bill(decimal serviceFeePercent, decimal couvertPerPerson, int parts)
    {
        var items = ItemsTotal;
        var service = ServiceFeeRemoved ? 0m : decimal.Round(items * serviceFeePercent / 100m, 2, MidpointRounding.AwayFromZero);
        var couvert = decimal.Round(couvertPerPerson * People, 2, MidpointRounding.AwayFromZero);
        var total = items + service + couvert;
        var paid = Paid;
        return new TabBill(items, service, couvert, total, paid, Math.Max(0, total - paid), Split(total, parts));
    }

    public static IReadOnlyList<decimal> Split(decimal total, int parts)
    {
        parts = Math.Clamp(parts, 1, 50);
        var cents = (long)decimal.Round(total * 100, 0, MidpointRounding.AwayFromZero);
        var each = cents / parts;
        var rest = cents % parts;
        return Enumerable.Range(0, parts).Select(i => (each + (i < rest ? 1 : 0)) / 100m).ToList();
    }

    /// <summary>Pagamento parcial (RN-FOOD-06): reduz o saldo; não passa do que falta.</summary>
    public Result<TabPayment> AddPayment(string method, decimal amount, decimal? received, string? reference, decimal balance, DateTimeOffset now, string? by)
    {
        if (!IsOpen)
        {
            return FoodserviceErrors.TabClosed;
        }

        amount = decimal.Round(amount, 2);
        if (amount <= 0 || amount > balance)
        {
            return FoodserviceErrors.InvalidPayment;
        }

        if (received is { } r && (!string.Equals(method, "Cash", StringComparison.OrdinalIgnoreCase) || r < amount))
        {
            return FoodserviceErrors.InvalidPayment;
        }

        var payment = new TabPayment(Ids.New(), method, amount, received, string.IsNullOrWhiteSpace(reference) ? null : reference.Trim(), now, by);
        _payments = [.. _payments, payment];
        return payment;
    }

    public Result RemovePayment(Guid paymentId)
    {
        if (!IsOpen || _payments.All(p => p.Id != paymentId))
        {
            return FoodserviceErrors.NotFound;
        }

        _payments = _payments.Where(p => p.Id != paymentId).ToList();
        return Result.Success();
    }

    public Result Close(Guid orderId, long orderNumber, DateTimeOffset now)
    {
        if (!IsOpen)
        {
            return FoodserviceErrors.TabClosed;
        }

        OrderId = orderId;
        OrderNumber = orderNumber;
        Status = TabStatus.Closed;
        ClosedAt = now;
        return Result.Success();
    }

    /// <summary>Comanda aberta por engano, sem nada enviado nem pago.</summary>
    public Result Cancel(DateTimeOffset now)
    {
        if (!IsOpen || _items.Any(i => i.Status == TabItemStatus.Sent) || _payments.Count > 0)
        {
            return FoodserviceErrors.TabNotEmpty;
        }

        Status = TabStatus.Canceled;
        ClosedAt = now;
        return Result.Success();
    }
}

// ============================================================
// Cozinha (F8-BE-05): praças, roteamento e tickets do KDS.
// ============================================================

public sealed class KitchenStation : AggregateRoot<Guid>
{
    private List<Guid> _categoryIds = [];
    private List<Guid> _itemIds = [];

    private KitchenStation()
    {
    }

    private KitchenStation(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public string Name { get; private set; } = string.Empty;

    /// <summary>Recebe o que não tem praça definida.</summary>
    public bool IsDefault { get; private set; }

    /// <summary>Caixa do PDV cuja fila de impressão recebe a comanda desta praça (agente de impressão).</summary>
    public Guid? PrintTerminalId { get; private set; }

    public bool ShowOnKds { get; private set; } = true;

    public IReadOnlyList<Guid> CategoryIds => _categoryIds;

    public IReadOnlyList<Guid> ItemIds => _itemIds;

    public static Result<KitchenStation> Create(Guid tenantId, string name, bool isDefault, Guid? printTerminalId, bool showOnKds, IEnumerable<Guid>? categoryIds, IEnumerable<Guid>? itemIds)
    {
        var station = new KitchenStation(tenantId);
        var r = station.Update(name, isDefault, printTerminalId, showOnKds, categoryIds, itemIds);
        return r.IsFailure ? r.Error : station;
    }

    public Result Update(string name, bool isDefault, Guid? printTerminalId, bool showOnKds, IEnumerable<Guid>? categoryIds, IEnumerable<Guid>? itemIds)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 60)
        {
            return FoodserviceErrors.InvalidName;
        }

        if (!showOnKds && printTerminalId is null)
        {
            return FoodserviceErrors.StationOutput;
        }

        Name = name.Trim();
        IsDefault = isDefault;
        PrintTerminalId = printTerminalId;
        ShowOnKds = showOnKds;
        _categoryIds = (categoryIds ?? []).Distinct().ToList();
        _itemIds = (itemIds ?? []).Distinct().ToList();
        return Result.Success();
    }

    public void ClearDefault() => IsDefault = false;

    public bool Handles(Guid itemId, Guid? categoryId) => _itemIds.Contains(itemId) || (categoryId is { } c && _categoryIds.Contains(c));
}

/// <summary>Roteamento: item → praças que o declaram (item ou categoria); sem nenhuma, a praça padrão.</summary>
public static class KitchenRouting
{
    public static IReadOnlyList<KitchenStation> Route(IReadOnlyList<KitchenStation> stations, Guid itemId, Guid? categoryId)
    {
        var matched = stations.Where(s => s.Handles(itemId, categoryId)).ToList();
        if (matched.Count > 0)
        {
            return matched;
        }

        var fallback = stations.FirstOrDefault(s => s.IsDefault) ?? stations.FirstOrDefault();
        return fallback is null ? [] : [fallback];
    }
}

public enum KitchenTicketStatus
{
    New = 0,
    Preparing = 1,
    Ready = 2,

    /// <summary>Saiu da cozinha (expedição/entregue ao garçom).</summary>
    Done = 3,
    Canceled = 4,
}

public sealed record KitchenTicketItem(Guid? SourceItemId, string Name, decimal Quantity, IReadOnlyList<string> Modifiers, string? Notes, bool Canceled);

public sealed class KitchenTicket : AggregateRoot<Guid>
{
    private List<KitchenTicketItem> _items = [];

    private KitchenTicket()
    {
    }

    private KitchenTicket(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public Guid StationId { get; private set; }

    public string StationName { get; private set; } = string.Empty;

    /// <summary>"table" (comanda) ou "menu" (delivery/retirada).</summary>
    public string Source { get; private set; } = string.Empty;

    public Guid SourceId { get; private set; }

    /// <summary>"Mesa 12", "Delivery #45".</summary>
    public string Label { get; private set; } = string.Empty;

    public KitchenTicketStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? StartedAt { get; private set; }

    public DateTimeOffset? ReadyAt { get; private set; }

    public DateTimeOffset? DoneAt { get; private set; }

    public IReadOnlyList<KitchenTicketItem> Items => _items;

    public static KitchenTicket Create(Guid tenantId, KitchenStation station, string source, Guid sourceId, string label, IEnumerable<KitchenTicketItem> items, DateTimeOffset now) =>
        new(tenantId)
        {
            StationId = station.Id,
            StationName = station.Name,
            Source = source,
            SourceId = sourceId,
            Label = label,
            Status = KitchenTicketStatus.New,
            CreatedAt = now,
            _items = items.ToList(),
        };

    public Result Advance(KitchenTicketStatus target, DateTimeOffset now)
    {
        if (Status is KitchenTicketStatus.Canceled or KitchenTicketStatus.Done || target <= Status || target == KitchenTicketStatus.Canceled)
        {
            return FoodserviceErrors.InvalidTransition;
        }

        Status = target;
        StartedAt ??= now;
        if (target >= KitchenTicketStatus.Ready)
        {
            ReadyAt ??= now;
        }

        if (target == KitchenTicketStatus.Done)
        {
            DoneAt = now;
        }

        return Result.Success();
    }

    /// <summary>RN-FOOD-05: o item cancelado aparece riscado na praça; ticket sem nada ativo é cancelado.</summary>
    public bool CancelItem(Guid sourceItemId)
    {
        if (_items.All(i => i.SourceItemId != sourceItemId))
        {
            return false;
        }

        _items = _items.Select(i => i.SourceItemId == sourceItemId ? i with { Canceled = true } : i).ToList();
        if (_items.All(i => i.Canceled) && Status is not KitchenTicketStatus.Done)
        {
            Status = KitchenTicketStatus.Canceled;
        }

        return true;
    }
}

/// <summary>Configurações do salão e da cozinha (uma por empresa).</summary>
public sealed class DiningSettings : AggregateRoot<Guid>
{
    private DiningSettings()
    {
    }

    private DiningSettings(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    /// <summary>Taxa de serviço sugerida (RN-FOOD-07: o cliente pode recusar).</summary>
    public decimal ServiceFeePercent { get; private set; } = 10m;

    public decimal CouvertPerPerson { get; private set; }

    /// <summary>Pedido feito pelo QR da mesa só vai para a cozinha depois que o garçom aprova.</summary>
    public bool ApproveQrOrders { get; private set; }

    /// <summary>KDS: card amarelo a partir de N minutos e vermelho a partir de M.</summary>
    public int KdsWarnMinutes { get; private set; } = 10;

    public int KdsLateMinutes { get; private set; } = 20;

    public static DiningSettings Default(Guid tenantId) => new(tenantId);

    public Result Update(decimal serviceFeePercent, decimal couvertPerPerson, bool approveQrOrders, int kdsWarnMinutes, int kdsLateMinutes)
    {
        if (serviceFeePercent is < 0 or > 30 || couvertPerPerson is < 0 or > 1000 || kdsWarnMinutes < 1 || kdsLateMinutes <= kdsWarnMinutes || kdsLateMinutes > 240)
        {
            return FoodserviceErrors.InvalidSettings;
        }

        ServiceFeePercent = decimal.Round(serviceFeePercent, 2);
        CouvertPerPerson = decimal.Round(couvertPerPerson, 2);
        ApproveQrOrders = approveQrOrders;
        KdsWarnMinutes = kdsWarnMinutes;
        KdsLateMinutes = kdsLateMinutes;
        return Result.Success();
    }
}
