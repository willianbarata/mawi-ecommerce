using Mawi.SharedKernel.Domain;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.ValueObjects;

namespace Mawi.Modules.Sales.Domain;

/// <summary>Canal de origem (docs/20 §20.7). Um único agregado de pedido para todos eles.</summary>
public enum SalesChannel
{
    Pos,
    Ecommerce,
    Menu,
    Table,
    Delivery,
    Whatsapp,
    Phone,
    ServiceOrder,
    Appointment,
    Marketplace,
}

public enum ServiceType
{
    Counter,
    DineIn,
    Takeout,
    Delivery,
    Shipping,
    Pickup,
}

/// <summary>Ordem do fluxo; cada canal usa um subconjunto (o PDV vai de Rascunho direto a Concluído).</summary>
public enum OrderStatus
{
    Draft = 0,
    Placed = 1,
    Confirmed = 2,
    InPreparation = 3,
    Ready = 4,
    Dispatched = 5,
    Delivered = 6,
    Completed = 7,
    Canceled = 99,
}

public enum PaymentStatus
{
    Unpaid,
    PartiallyPaid,
    Paid,
}

public enum PaymentMethod
{
    Cash,
    Pix,
    CreditCard,
    DebitCard,
    BankSlip,
    StoreCredit,
    Voucher,
    OnAccount,
    Other,
}

public enum FeeKind
{
    Delivery,
    Service,
    Packaging,
    Other,
}

/// <summary>Componente de kit/combo congelado na linha do pedido (RN-CAT-06).</summary>
public sealed record OrderKitComponent(Guid ItemId, decimal Quantity);

/// <summary>Complemento escolhido (massa, borda, adicionais) congelado na linha; o acréscimo já está no preço unitário.</summary>
public sealed record OrderLineModifier(Guid GroupId, string Group, Guid OptionId, string Name, int Quantity);

public sealed record OrderLineDraft(
    Guid ItemId,
    Guid? VariantId,
    string Name,
    string? Sku,
    string Unit,
    string? Ncm,
    bool TrackStock,
    decimal Quantity,
    decimal UnitPrice,
    decimal PromotionDiscount,
    string? Notes,
    IEnumerable<OrderKitComponent>? KitComponents = null,
    IEnumerable<OrderLineModifier>? Modifiers = null)
{
    public static implicit operator OrderLineDraft((Guid ItemId, Guid? VariantId, string Name, string? Sku, string Unit, string? Ncm, bool TrackStock, decimal Quantity, decimal UnitPrice, decimal PromotionDiscount, string? Notes) t) =>
        new(t.ItemId, t.VariantId, t.Name, t.Sku, t.Unit, t.Ncm, t.TrackStock, t.Quantity, t.UnitPrice, t.PromotionDiscount, t.Notes);

    public static implicit operator OrderLineDraft((Guid ItemId, Guid? VariantId, string Name, string? Sku, string Unit, string? Ncm, bool TrackStock, decimal Quantity, decimal UnitPrice, decimal PromotionDiscount, string? Notes, IEnumerable<OrderKitComponent>? KitComponents) t) =>
        new(t.ItemId, t.VariantId, t.Name, t.Sku, t.Unit, t.Ncm, t.TrackStock, t.Quantity, t.UnitPrice, t.PromotionDiscount, t.Notes, t.KitComponents);
}

/// <summary>Item do pedido com nome, SKU, unidade, NCM e preço congelados (RN-SAL-01).</summary>
public sealed class OrderLine : Entity<Guid>
{
    private List<OrderKitComponent> _kitComponents = [];
    private List<OrderLineModifier> _modifiers = [];

    private OrderLine()
    {
    }

    internal OrderLine(Guid itemId, Guid? variantId, string name, string? sku, string unit, string? ncm, bool trackStock, decimal quantity, decimal unitPrice, decimal promotionDiscount, string? notes, IEnumerable<OrderKitComponent>? kitComponents = null, IEnumerable<OrderLineModifier>? modifiers = null)
        : base(Ids.New())
    {
        ItemId = itemId;
        VariantId = variantId;
        Name = name;
        Sku = sku;
        Unit = unit;
        Ncm = ncm;
        TrackStock = trackStock;
        Quantity = quantity;
        UnitPrice = unitPrice;
        PromotionDiscount = promotionDiscount;
        Notes = notes;
        if (kitComponents is not null)
        {
            _kitComponents = kitComponents.ToList();
        }

        if (modifiers is not null)
        {
            _modifiers = modifiers.ToList();
        }
    }

    public Guid ItemId { get; private set; }

    public Guid? VariantId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string? Sku { get; private set; }

    public string Unit { get; private set; } = "UN";

    public string? Ncm { get; private set; }

    /// <summary>Movimenta estoque ao concluir (serviços e itens sem controle não).</summary>
    public bool TrackStock { get; private set; }

    public decimal Quantity { get; private set; }

    public decimal UnitPrice { get; private set; }

    /// <summary>Desconto de promoção/tabela já aplicado pelo motor de preço.</summary>
    public decimal PromotionDiscount { get; private set; }

    /// <summary>Parte do desconto do pedido rateada nesta linha (RN-SAL-04).</summary>
    public decimal AllocatedDiscount { get; private set; }

    public IReadOnlyList<OrderKitComponent> KitComponents => _kitComponents;

    public IReadOnlyList<OrderLineModifier> Modifiers => _modifiers;

    public string? Notes { get; private set; }

    public decimal Gross => decimal.Round(Quantity * UnitPrice, 2, MidpointRounding.AwayFromZero);

    public decimal Total => Gross - PromotionDiscount - AllocatedDiscount;

    internal void Allocate(decimal discount) => AllocatedDiscount = discount;
}

public sealed record OrderFee(FeeKind Kind, decimal Amount, string? Description);

public sealed record OrderPayment(Guid Id, PaymentMethod Method, decimal Amount, decimal? Received, DateTimeOffset At, Guid? UserId, string? Reference)
{
    /// <summary>Troco devolvido no dinheiro.</summary>
    public decimal Change => Received is { } r && r > Amount ? r - Amount : 0m;
}

public sealed record StatusChange(OrderStatus Status, DateTimeOffset At, Guid? UserId, string? Note);

public sealed record DeliveryInfo(string ZipCode, string Street, string Number, string? Complement, string District, string City, string State, string? Reference);

/// <summary>
/// Pedido (docs/20 §20.7). Pagamento é independente do status: um pedido pode ser concluído "fiado"
/// (forma OnAccount) e um pedido pago ainda pode estar em preparo.
/// </summary>
public sealed class Order : AggregateRoot<Guid>
{
    /// <summary>RN-SAL-02: acima disso, só com permissão de supervisor.</summary>
    public const decimal DefaultDiscountLimitPercent = 10m;

    private List<OrderLine> _lines = [];
    private List<OrderFee> _fees = [];
    private List<OrderPayment> _payments = [];
    private List<StatusChange> _history = [];

    private Order()
    {
    }

    private Order(Guid tenantId, SalesChannel channel, ServiceType serviceType, Guid? establishmentId, Guid? sellerId, DateTimeOffset now)
        : base(Ids.New(), tenantId)
    {
        Channel = channel;
        ServiceType = serviceType;
        EstablishmentId = establishmentId;
        SellerId = sellerId;
        CreatedOn = now;
        _history.Add(new StatusChange(OrderStatus.Draft, now, sellerId, null));
    }

    /// <summary>Atribuído ao sair do rascunho, sem buracos por unidade (RN-SAL-05).</summary>
    public long? Number { get; private set; }

    public SalesChannel Channel { get; private set; }

    public ServiceType ServiceType { get; private set; }

    public Guid? EstablishmentId { get; private set; }

    public Guid? CustomerId { get; private set; }

    public string? CustomerName { get; private set; }

    public string? CustomerPhone { get; private set; }

    public Guid? SellerId { get; private set; }

    public OrderStatus Status { get; private set; } = OrderStatus.Draft;

    public PaymentStatus PaymentStatus { get; private set; } = PaymentStatus.Unpaid;

    public decimal DiscountAmount { get; private set; }

    public string? CouponCode { get; private set; }

    public decimal CouponDiscount { get; private set; }

    public bool CouponFreeShipping { get; private set; }

    public string? DiscountReason { get; private set; }

    public string? Notes { get; private set; }

    public DeliveryInfo? Delivery { get; private set; }

    public DateTimeOffset? ScheduledFor { get; private set; }

    public string? CancelReason { get; private set; }

    public DateTimeOffset CreatedOn { get; private set; }

    public DateTimeOffset? PlacedAt { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public IReadOnlyList<OrderLine> Lines => _lines;

    public IReadOnlyList<OrderFee> Fees => _fees;

    public IReadOnlyList<OrderPayment> Payments => _payments;

    public IReadOnlyList<StatusChange> History => _history;

    public decimal Subtotal => _lines.Sum(l => l.Gross);

    public decimal PromotionDiscounts => _lines.Sum(l => l.PromotionDiscount);

    /// <summary>Taxas cobradas (frete grátis do cupom zera a de entrega).</summary>
    public decimal FeesTotal => _fees.Where(f => !(CouponFreeShipping && f.Kind == FeeKind.Delivery)).Sum(f => f.Amount);

    /// <summary>CA-SAL-01: R$ 100 − 10% + R$ 8 de entrega = R$ 98,00.</summary>
    public decimal Total => Subtotal - PromotionDiscounts - DiscountAmount - CouponDiscount + FeesTotal;

    public decimal Paid => _payments.Sum(p => p.Amount);

    public decimal Balance => Total - Paid;

    public bool IsEditable => Status == OrderStatus.Draft;

    public static Order Create(Guid tenantId, SalesChannel channel, ServiceType serviceType, Guid? establishmentId, Guid? sellerId, DateTimeOffset now) =>
        new(tenantId, channel, serviceType, establishmentId, sellerId, now);

    public Result SetCustomer(Guid? customerId, string? name, string? phone)
    {
        if (!IsEditable)
        {
            return SalesErrors.NotEditable;
        }

        CustomerId = customerId;
        CustomerName = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        CustomerPhone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();
        return Result.Success();
    }

    public Result SetDetails(ServiceType serviceType, string? notes, DeliveryInfo? delivery, DateTimeOffset? scheduledFor)
    {
        if (!IsEditable)
        {
            return SalesErrors.NotEditable;
        }

        if (serviceType is ServiceType.Delivery or ServiceType.Shipping && delivery is null)
        {
            return SalesErrors.DeliveryAddressRequired;
        }

        ServiceType = serviceType;
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim()[..Math.Min(notes.Trim().Length, 1000)];
        Delivery = serviceType is ServiceType.Delivery or ServiceType.Shipping ? delivery : null;
        ScheduledFor = scheduledFor;
        return Result.Success();
    }

    /// <summary>Troca todos os itens (rascunho). Preços vêm do motor de preço, nunca do cliente.</summary>
    public Result ReplaceLines(IEnumerable<OrderLineDraft> lines)
    {
        if (!IsEditable)
        {
            return SalesErrors.NotEditable;
        }

        var list = lines.ToList();
        if (list.Any(l => l.Quantity <= 0 || decimal.Round(l.Quantity, 3) != l.Quantity))
        {
            return SalesErrors.InvalidQuantity;
        }

        _lines = list.Select(l => new OrderLine(l.ItemId, l.VariantId, l.Name, l.Sku, l.Unit, l.Ncm, l.TrackStock, l.Quantity, l.UnitPrice, l.PromotionDiscount, l.Notes, l.KitComponents, l.Modifiers)).ToList();
        return ReallocateDiscount();
    }

    public Result SetFees(IEnumerable<OrderFee> fees)
    {
        if (!IsEditable)
        {
            return SalesErrors.NotEditable;
        }

        var list = fees.Where(f => f.Amount != 0).ToList();
        if (list.Any(f => f.Amount < 0))
        {
            return SalesErrors.InvalidAmount;
        }

        _fees = list;
        return Result.Success();
    }

    /// <summary>
    /// Desconto no pedido (valor ou percentual sobre o que sobra após promoções), rateado entre os itens:
    /// a diferença de centavos vai para o item de maior valor (RN-SAL-04). Acima de 10% exige supervisor (RN-SAL-02).
    /// </summary>
    public Result ApplyDiscount(decimal? amount, decimal? percent, string? reason, bool canExceedLimit)
    {
        if (!IsEditable)
        {
            return SalesErrors.NotEditable;
        }

        var baseValue = Subtotal - PromotionDiscounts;
        var value = percent is { } p ? decimal.Round(baseValue * p / 100m, 2, MidpointRounding.AwayFromZero) : decimal.Round(amount ?? 0m, 2, MidpointRounding.AwayFromZero);
        if (value < 0 || value > baseValue || percent is < 0 or > 100)
        {
            return SalesErrors.InvalidDiscount;
        }

        if (value > 0 && string.IsNullOrWhiteSpace(reason))
        {
            return SalesErrors.DiscountReasonRequired;
        }

        if (baseValue > 0 && value / baseValue * 100m > DefaultDiscountLimitPercent && !canExceedLimit)
        {
            return SalesErrors.DiscountNeedsSupervisor;
        }

        DiscountAmount = value;
        DiscountReason = value > 0 ? reason!.Trim() : null;
        return ReallocateDiscount();
    }

    /// <summary>Cupom validado pelo caso de uso (regras do <see cref="Coupon"/>); null remove.</summary>
    public Result ApplyCoupon(CouponApplication? coupon)
    {
        if (!IsEditable)
        {
            return SalesErrors.NotEditable;
        }

        CouponCode = coupon?.Code;
        CouponDiscount = coupon?.Discount ?? 0m;
        CouponFreeShipping = coupon?.FreeShipping ?? false;
        return ReallocateDiscount();
    }

    /// <summary>Rascunho vira pedido: confere itens e recebe o número sequencial.</summary>
    public Result Place(long number, DateTimeOffset now, Guid? userId)
    {
        if (Status != OrderStatus.Draft)
        {
            return SalesErrors.InvalidTransition(Status, OrderStatus.Placed);
        }

        if (_lines.Count == 0)
        {
            return SalesErrors.Empty;
        }

        Number = number;
        PlacedAt = now;
        Status = OrderStatus.Placed;
        _history.Add(new StatusChange(OrderStatus.Placed, now, userId, null));
        Raise(new OrderPlaced(Id));
        return Result.Success();
    }

    /// <summary>Avança no fluxo (só para frente; pode pular etapas que o canal não usa).</summary>
    public Result Advance(OrderStatus target, DateTimeOffset now, Guid? userId, string? note)
    {
        if (Status is OrderStatus.Draft or OrderStatus.Canceled or OrderStatus.Completed || target is OrderStatus.Draft or OrderStatus.Placed or OrderStatus.Canceled || target <= Status)
        {
            return SalesErrors.InvalidTransition(Status, target);
        }

        Status = target;
        _history.Add(new StatusChange(target, now, userId, note));
        if (target == OrderStatus.Completed)
        {
            CompletedAt = now;
            Raise(new OrderCompleted(Id));
        }

        return Result.Success();
    }

    /// <summary>RN-SAL-03: cancelar pedido pago exige supervisor (o estorno/crédito é decidido no pagamento).</summary>
    public Result Cancel(string reason, DateTimeOffset now, Guid? userId, bool isSupervisor)
    {
        if (Status is OrderStatus.Canceled or OrderStatus.Completed or OrderStatus.Delivered)
        {
            return SalesErrors.InvalidTransition(Status, OrderStatus.Canceled);
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            return SalesErrors.CancelReasonRequired;
        }

        if (Paid > 0 && !isSupervisor)
        {
            return SalesErrors.CancelPaidNeedsSupervisor;
        }

        var wasPlaced = Status != OrderStatus.Draft;
        CancelReason = reason.Trim();
        Status = OrderStatus.Canceled;
        _history.Add(new StatusChange(OrderStatus.Canceled, now, userId, CancelReason));
        Raise(new OrderCanceled(Id, wasPlaced, Paid > 0));
        return Result.Success();
    }

    /// <summary>Registra pagamento (dinheiro com troco, maquininha, Pix manual, fiado...).</summary>
    public Result<OrderPayment> AddPayment(PaymentMethod method, decimal amount, decimal? received, string? reference, DateTimeOffset now, Guid? userId)
    {
        if (Status == OrderStatus.Canceled)
        {
            return SalesErrors.InvalidTransition(Status, Status);
        }

        amount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
        if (amount <= 0 || amount > Balance)
        {
            return SalesErrors.InvalidPayment(Balance);
        }

        if (received is { } r && (method != PaymentMethod.Cash || r < amount))
        {
            return SalesErrors.InvalidChange;
        }

        var payment = new OrderPayment(Ids.New(), method, amount, received, now, userId, string.IsNullOrWhiteSpace(reference) ? null : reference.Trim());
        _payments.Add(payment);
        var before = PaymentStatus;
        PaymentStatus = Balance == 0 ? PaymentStatus.Paid : PaymentStatus.PartiallyPaid;
        if (PaymentStatus == PaymentStatus.Paid && before != PaymentStatus.Paid)
        {
            Raise(new OrderPaid(Id));
        }

        return payment;
    }

    private Result ReallocateDiscount()
    {
        foreach (var line in _lines)
        {
            line.Allocate(0);
        }

        var baseValue = Subtotal - PromotionDiscounts;
        if (DiscountAmount + CouponDiscount > baseValue)
        {
            // Itens mudaram e os descontos ficaram maiores que o pedido: o cupom cede primeiro.
            CouponDiscount = Math.Max(0, Math.Min(CouponDiscount, baseValue - DiscountAmount));
            DiscountAmount = Math.Min(DiscountAmount, baseValue);
        }

        if (DiscountAmount <= 0)
        {
            DiscountAmount = 0;
            DiscountReason = null;
        }

        var total = DiscountAmount + CouponDiscount;
        if (total <= 0 || _lines.Count == 0 || baseValue <= 0)
        {
            return Result.Success();
        }

        var parts = Money.Brl(total).Allocate(_lines.Select(l => l.Gross - l.PromotionDiscount).ToList());
        for (var i = 0; i < _lines.Count; i++)
        {
            _lines[i].Allocate(parts[i].Amount);
        }

        return Result.Success();
    }

}

public sealed record OrderPlaced(Guid OrderId) : DomainEvent;

public sealed record OrderCompleted(Guid OrderId) : DomainEvent;

public sealed record OrderPaid(Guid OrderId) : DomainEvent;

public sealed record OrderCanceled(Guid OrderId, bool WasPlaced, bool WasPaid) : DomainEvent;

/// <summary>Contador da numeração por unidade (RN-SAL-05): incrementado na mesma transação do pedido.</summary>
public sealed class OrderSequence : AggregateRoot<Guid>
{
    private OrderSequence()
    {
    }

    public OrderSequence(Guid tenantId, Guid establishmentKey)
        : base(Ids.New(), tenantId) => EstablishmentKey = establishmentKey;

    /// <summary>Unidade do pedido (Guid.Empty = sem unidade).</summary>
    public Guid EstablishmentKey { get; private set; }

    public long LastNumber { get; private set; }

    public long Next() => ++LastNumber;
}

public static class SalesErrors
{
    public static readonly Error NotFound = Error.NotFound("sales.order_not_found", "Pedido não encontrado.");
    public static readonly Error NotEditable = Error.Conflict("sales.order_not_editable", "Só é possível alterar itens, taxas e descontos de um pedido em rascunho.");
    public static readonly Error Empty = Error.Validation("sales.order_empty", "Adicione pelo menos um item ao pedido.");
    public static readonly Error InvalidQuantity = Error.Validation("sales.invalid_quantity", "Quantidade inválida (maior que zero, até 3 casas decimais).");
    public static readonly Error InvalidAmount = Error.Validation("sales.invalid_amount", "Valor inválido.");
    public static readonly Error InvalidDiscount = Error.Validation("sales.invalid_discount", "Desconto inválido: não pode ser negativo nem maior que o valor dos itens.");
    public static readonly Error DiscountReasonRequired = Error.Validation("sales.discount_reason_required", "Informe o motivo do desconto.");
    public static readonly Error DiscountNeedsSupervisor = Error.Forbidden("sales.discount_needs_supervisor", "Desconto acima de 10% precisa de autorização do supervisor.");
    public static readonly Error CancelReasonRequired = Error.Validation("sales.cancel_reason_required", "Informe o motivo do cancelamento.");
    public static readonly Error CancelPaidNeedsSupervisor = Error.Forbidden("sales.cancel_paid_needs_supervisor", "Pedido com pagamento só pode ser cancelado por um supervisor (gera estorno ou crédito).");
    public static readonly Error InvalidChange = Error.Validation("sales.invalid_change", "Troco só no dinheiro, e o valor recebido não pode ser menor que o pagamento.");
    public static readonly Error DeliveryAddressRequired = Error.Validation("sales.delivery_address_required", "Informe o endereço de entrega.");
    public static readonly Error CouponNotFound = Error.NotFound("sales.coupon_not_found", "Cupom não encontrado.");
    public static readonly Error InvalidCouponCode = Error.Validation("sales.invalid_coupon_code", "O código do cupom deve ter de 3 a 30 letras ou números.");
    public static readonly Error InvalidCoupon = Error.Validation("sales.invalid_coupon", "Regras do cupom inválidas (valor, limites ou vigência).");
    public static readonly Error CouponDuplicated = Error.Conflict("sales.coupon_duplicated", "Já existe um cupom com este código.");
    public static readonly Error CouponExpired = Error.Validation("sales.coupon_expired", "Cupom fora da validade ou desativado.");
    public static readonly Error CouponExhausted = Error.Validation("sales.coupon_exhausted", "Este cupom atingiu o limite de usos.");
    public static readonly Error CouponChannel = Error.Validation("sales.coupon_channel", "Este cupom não vale neste canal de venda.");
    public static readonly Error CouponNeedsCustomer = Error.Validation("sales.coupon_needs_customer", "Este cupom exige um cliente identificado.");
    public static readonly Error CouponCustomerLimit = Error.Validation("sales.coupon_customer_limit", "Este cliente já usou o cupom o máximo de vezes.");
    public static readonly Error CouponFirstPurchase = Error.Validation("sales.coupon_first_purchase", "Cupom válido só na primeira compra.");

    public static Error CouponMinimum(decimal minimum) =>
        Error.Validation("sales.coupon_minimum", $"Cupom válido para pedidos a partir de {minimum.ToString("C", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))}.");

    public static readonly Error QuoteNotFound = Error.NotFound("sales.quote_not_found", "Orçamento não encontrado.");
    public static readonly Error QuoteClosed = Error.Conflict("sales.quote_closed", "Este orçamento já foi convertido ou recusado.");
    public static readonly Error QuoteValidity = Error.Validation("sales.quote_validity", "A validade do orçamento não pode estar no passado.");
    public static readonly Error ItemUnavailable = Error.Validation("sales.item_unavailable", "Um ou mais itens não existem ou estão inativos.");
    public static readonly Error ReturnNotFound = Error.NotFound("sales.return_not_found", "Devolução não encontrada.");
    public static readonly Error ReturnReasonRequired = Error.Validation("sales.return_reason_required", "Informe o motivo da devolução.");
    public static readonly Error ReturnEmpty = Error.Validation("sales.return_empty", "Adicione pelo menos um item a ser devolvido.");
    public static readonly Error ReturnQuantityExceeded = Error.Validation("sales.return_quantity_exceeded", "Quantidade a devolver é maior que a quantidade vendida.");
    public static readonly Error OrderNotEligibleForReturn = Error.Validation("sales.order_not_eligible_for_return", "Só é possível devolver itens de pedidos pagos, entregues ou concluídos.");
    public static readonly Error StoreCreditNeedsCustomer = Error.Validation("sales.store_credit_needs_customer", "Vale-troca exige um cliente identificado.");

    public static Error InsufficientStoreCredit(decimal balance) =>
        Error.Validation("sales.insufficient_store_credit", $"Saldo de vale-troca insuficiente (saldo atual: {balance.ToString("C", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))}).");

    public static Error InvalidTransition(OrderStatus from, OrderStatus to) =>
        Error.Conflict("sales.invalid_transition", $"Não é possível passar o pedido de {StatusLabel(from)} para {StatusLabel(to)}.");

    public static Error InvalidPayment(decimal balance) =>
        Error.Validation("sales.invalid_payment", $"Valor do pagamento inválido. Falta pagar {balance.ToString("C", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))}.");

    public static string StatusLabel(OrderStatus status) => status switch
    {
        OrderStatus.Draft => "rascunho",
        OrderStatus.Placed => "recebido",
        OrderStatus.Confirmed => "confirmado",
        OrderStatus.InPreparation => "em preparo",
        OrderStatus.Ready => "pronto",
        OrderStatus.Dispatched => "saiu para entrega",
        OrderStatus.Delivered => "entregue",
        OrderStatus.Completed => "concluído",
        _ => "cancelado",
    };
}
