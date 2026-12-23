using Mawi.SharedKernel.Domain;
using Mawi.SharedKernel.ValueObjects;

namespace Mawi.Modules.Ecommerce.Domain;

public enum CheckoutSessionStatus
{
    Initiated,
    Reviewing,
    Processing,
    Completed,
    Expired,
    Canceled
}

public enum LoginCodeChannel
{
    WhatsApp,
    Email
}

public enum ShippingRuleType
{
    PostalCodeRange,
    Neighborhood,
    FixedRadius,
    FreeAboveAmount,
    StorePickup
}

public enum ReviewStatus
{
    Pending,
    Approved,
    Rejected
}

/// <summary>
/// Carrinho de compras persistente da loja (docs/30 §4.2).
/// Suporta comprador anônimo por SessionToken e vinculação com CustomerId ao identificar/logar.
/// </summary>
public sealed class Cart : AggregateRoot<Guid>
{
    private readonly List<CartItem> _items = [];

    private Cart()
    {
    }

    public Cart(
        Guid tenantId,
        Guid storefrontId,
        string sessionToken,
        Guid? customerId = null,
        DateTimeOffset? expiresAt = null)
        : base(Ids.New(), tenantId)
    {
        StorefrontId = storefrontId;
        SessionToken = sessionToken.Trim();
        CustomerId = customerId;
        CreatedAt = DateTimeOffset.UtcNow;
        UpdatedAt = DateTimeOffset.UtcNow;
        ExpiresAt = expiresAt ?? DateTimeOffset.UtcNow.AddDays(30);
    }

    public Guid StorefrontId { get; private set; }
    public string SessionToken { get; private set; } = string.Empty;
    public Guid? CustomerId { get; private set; }
    public string? CustomerName { get; private set; }
    public string? CustomerEmail { get; private set; }
    public string? CustomerPhone { get; private set; }
    public string? CustomerDocument { get; private set; }

    public string? CouponCode { get; private set; }
    public decimal CouponDiscount { get; private set; }

    public string? ShippingPostalCode { get; private set; }
    public string? ShippingMethodName { get; private set; }
    public decimal ShippingAmount { get; private set; }
    public int? ShippingEstimatedDays { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }

    public IReadOnlyList<CartItem> Items => _items.AsReadOnly();

    public decimal Subtotal => _items.Sum(i => i.Total);
    public decimal Total => Math.Max(0m, Subtotal - CouponDiscount + ShippingAmount);

    public void AddOrUpdateItem(
        Guid itemId,
        Guid? variantId,
        string sku,
        string name,
        string? variantName,
        decimal unitPrice,
        decimal quantity,
        string? imageUrl = null,
        IReadOnlyList<CartItemModifier>? modifiers = null)
    {
        var key = CartItem.KeyOf(modifiers ?? []);
        var existing = _items.FirstOrDefault(i => i.ItemId == itemId && i.VariantId == variantId && i.ModifiersKey == key);
        if (existing is not null)
        {
            existing.UpdateQuantity(existing.Quantity + quantity);
            existing.UpdatePrice(unitPrice);
        }
        else
        {
            _items.Add(new CartItem(Id, itemId, variantId, sku, name, variantName, unitPrice, quantity, imageUrl, modifiers));
        }

        UpdatedAt = DateTimeOffset.UtcNow;
        ExpiresAt = DateTimeOffset.UtcNow.AddDays(30);
    }

    /// <summary>Linha pelo id (o mesmo produto pode estar no carrinho com complementos diferentes) ou pelo item/variação.</summary>
    private CartItem? FindLine(Guid? lineId, Guid itemId, Guid? variantId) =>
        lineId is { } id
            ? _items.FirstOrDefault(i => i.Id == id)
            : _items.FirstOrDefault(i => i.ItemId == itemId && i.VariantId == variantId);

    public void SetItemQuantity(Guid itemId, Guid? variantId, decimal quantity, Guid? lineId = null)
    {
        var existing = FindLine(lineId, itemId, variantId);
        if (existing is not null)
        {
            if (quantity <= 0)
            {
                _items.Remove(existing);
            }
            else
            {
                existing.UpdateQuantity(quantity);
            }
        }

        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void RemoveItem(Guid itemId, Guid? variantId, Guid? lineId = null)
    {
        if (lineId is { } id)
        {
            _items.RemoveAll(i => i.Id == id);
        }
        else
        {
            _items.RemoveAll(i => i.ItemId == itemId && i.VariantId == variantId);
        }

        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void Clear()
    {
        _items.Clear();
        CouponCode = null;
        CouponDiscount = 0m;
        ShippingPostalCode = null;
        ShippingMethodName = null;
        ShippingAmount = 0m;
        ShippingEstimatedDays = null;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void AttachCustomer(Guid customerId, string? name, string? email, string? phone, string? document)
    {
        CustomerId = customerId;
        if (!string.IsNullOrWhiteSpace(name)) CustomerName = name.Trim();
        if (!string.IsNullOrWhiteSpace(email)) CustomerEmail = email.Trim().ToLowerInvariant();
        if (!string.IsNullOrWhiteSpace(phone)) CustomerPhone = phone.Trim();
        if (!string.IsNullOrWhiteSpace(document)) CustomerDocument = document.Trim();
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void ApplyCoupon(string code, decimal discountAmount)
    {
        CouponCode = code.Trim().ToUpperInvariant();
        CouponDiscount = Math.Max(0m, discountAmount);
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void RemoveCoupon()
    {
        CouponCode = null;
        CouponDiscount = 0m;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void SetShipping(string postalCode, string methodName, decimal amount, int? estimatedDays)
    {
        ShippingPostalCode = postalCode.Trim();
        ShippingMethodName = methodName.Trim();
        ShippingAmount = Math.Max(0m, amount);
        ShippingEstimatedDays = estimatedDays;
        UpdatedAt = DateTimeOffset.UtcNow;
    }
}

/// <summary>
/// Item do carrinho.
/// </summary>
public sealed class CartItem : Entity<Guid>
{
    private List<CartItemModifier> _modifiers = [];

    private CartItem()
    {
    }

    public CartItem(
        Guid cartId,
        Guid itemId,
        Guid? variantId,
        string sku,
        string name,
        string? variantName,
        decimal unitPrice,
        decimal quantity,
        string? imageUrl = null,
        IReadOnlyList<CartItemModifier>? modifiers = null)
        : base(Ids.New())
    {
        CartId = cartId;
        ItemId = itemId;
        VariantId = variantId;
        Sku = sku.Trim();
        Name = name.Trim();
        VariantName = variantName?.Trim();
        UnitPrice = Math.Max(0m, unitPrice);
        Quantity = Math.Max(1m, quantity);
        ImageUrl = imageUrl?.Trim();
        _modifiers = modifiers?.ToList() ?? [];
    }

    public Guid CartId { get; private set; }
    public Guid ItemId { get; private set; }
    public Guid? VariantId { get; private set; }
    public string Sku { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string? VariantName { get; private set; }

    /// <summary>Preço exibido (item + complementos) — referência; o checkout recalcula tudo no servidor.</summary>
    public decimal UnitPrice { get; private set; }
    public decimal Quantity { get; private set; }
    public string? ImageUrl { get; private set; }

    /// <summary>Complementos escolhidos (massa, borda, adicionais) com nomes para exibição.</summary>
    public IReadOnlyList<CartItemModifier> Modifiers => _modifiers;

    public string ModifiersKey => KeyOf(_modifiers);

    public decimal Total => UnitPrice * Quantity;

    public static string KeyOf(IEnumerable<CartItemModifier> modifiers) =>
        string.Join('|', modifiers.OrderBy(m => m.GroupId).ThenBy(m => m.OptionId).Select(m => $"{m.GroupId:N}:{m.OptionId:N}:{m.Quantity}"));

    public void UpdateQuantity(decimal quantity) => Quantity = Math.Max(1m, quantity);
    public void UpdatePrice(decimal unitPrice) => UnitPrice = Math.Max(0m, unitPrice);
}

/// <summary>Complemento escolhido para a linha do carrinho.</summary>
public sealed record CartItemModifier(Guid GroupId, string GroupName, Guid OptionId, string OptionName, int Quantity);

/// <summary>
/// Sessão de checkout de uma página (docs/30 §4.1 e RN-ECO-01).
/// </summary>
public sealed class CheckoutSession : AggregateRoot<Guid>
{
    private CheckoutSession()
    {
    }

    public CheckoutSession(
        Guid tenantId,
        Guid storefrontId,
        Guid cartId,
        string sessionToken,
        Guid? customerId,
        string customerSnapshotJson,
        string shippingAddressJson,
        string shippingMethodName,
        decimal shippingAmount,
        decimal subtotalAmount,
        decimal discountAmount,
        decimal totalAmount,
        string paymentMethod,
        string idempotencyKey)
        : base(Ids.New(), tenantId)
    {
        StorefrontId = storefrontId;
        CartId = cartId;
        SessionToken = sessionToken;
        CustomerId = customerId;
        CustomerSnapshotJson = customerSnapshotJson;
        ShippingAddressJson = shippingAddressJson;
        ShippingMethodName = shippingMethodName;
        ShippingAmount = shippingAmount;
        SubtotalAmount = subtotalAmount;
        DiscountAmount = discountAmount;
        TotalAmount = totalAmount;
        PaymentMethod = paymentMethod;
        IdempotencyKey = idempotencyKey;
        Status = CheckoutSessionStatus.Initiated;
        CreatedAt = DateTimeOffset.UtcNow;
        ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(30); // 30 min para Pix / Reserva (RN-ECO-02)
    }

    public Guid StorefrontId { get; private set; }
    public Guid CartId { get; private set; }
    public string SessionToken { get; private set; } = string.Empty;
    public Guid? CustomerId { get; private set; }
    public CheckoutSessionStatus Status { get; private set; } = CheckoutSessionStatus.Initiated;

    public string CustomerSnapshotJson { get; private set; } = "{}";
    public string ShippingAddressJson { get; private set; } = "{}";
    public string ShippingMethodName { get; private set; } = string.Empty;
    public decimal ShippingAmount { get; private set; }
    public decimal SubtotalAmount { get; private set; }
    public decimal DiscountAmount { get; private set; }
    public decimal TotalAmount { get; private set; }
    public string PaymentMethod { get; private set; } = string.Empty;
    public string IdempotencyKey { get; private set; } = string.Empty;

    public Guid? OrderId { get; private set; }
    public Guid? ChargeId { get; private set; }
    public string? PixQrCode { get; private set; }
    public string? PixCopyPaste { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }

    public void LinkOrderAndPayment(Guid orderId, Guid? chargeId, string? pixQrCode = null, string? pixCopyPaste = null)
    {
        OrderId = orderId;
        ChargeId = chargeId;
        PixQrCode = pixQrCode;
        PixCopyPaste = pixCopyPaste;
        Status = CheckoutSessionStatus.Processing;
    }

    /// <summary>Tempo máximo total que um pedido não pago segura o estoque, somando os novos Pix.</summary>
    public static readonly TimeSpan MaxHold = TimeSpan.FromHours(2);

    /// <summary>
    /// Novo Pix para o mesmo pedido (CA-PAY-28). Só até 3 minutos depois do prazo: a rotina de vencimento começa aos 5
    /// e as duas nunca mexem no mesmo pedido ao mesmo tempo.
    /// </summary>
    public bool CanRetryPayment(DateTimeOffset now) =>
        Status == CheckoutSessionStatus.Processing && OrderId is not null && PaymentMethod == "pix"
        && now <= ExpiresAt.AddMinutes(3) && now <= CreatedAt + MaxHold;

    /// <summary>Prazo do pagamento: reservado antes de falar com o PSP e depois igualado ao do código Pix.</summary>
    public void SetDeadline(DateTimeOffset expiresAt) => ExpiresAt = expiresAt;

    public void Complete()
    {
        Status = CheckoutSessionStatus.Completed;
    }

    public void Cancel()
    {
        Status = CheckoutSessionStatus.Canceled;
    }
}

/// <summary>
/// Código de autenticação de 6 dígitos sem senha (docs/30 §4.1).
/// </summary>
public sealed class CustomerLoginCode : AggregateRoot<Guid>
{
    private CustomerLoginCode()
    {
    }

    public CustomerLoginCode(
        Guid tenantId,
        Guid storefrontId,
        string code,
        LoginCodeChannel channel,
        string recipient,
        Guid? customerId = null)
        : base(Ids.New(), tenantId)
    {
        StorefrontId = storefrontId;
        CodeHash = Hash(Id, code);
        Channel = channel;
        Recipient = recipient.Trim().ToLowerInvariant();
        CustomerId = customerId;
        IsUsed = false;
        Attempts = 0;
        CreatedAt = DateTimeOffset.UtcNow;
        ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(10);
    }

    public Guid StorefrontId { get; private set; }
    /// <summary>Só o hash (SHA-256 com o id como sal): o código em si nunca fica no banco.</summary>
    public string CodeHash { get; private set; } = string.Empty;
    public LoginCodeChannel Channel { get; private set; }
    public string Recipient { get; private set; } = string.Empty;
    public Guid? CustomerId { get; private set; }
    public bool IsUsed { get; private set; }
    public int Attempts { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }

    public const int MaxAttempts = 5;

    public bool Verify(string inputCode)
    {
        if (IsUsed || DateTimeOffset.UtcNow > ExpiresAt)
            return false;

        Attempts++;
        if (Attempts > MaxAttempts)
            return false;

        // Comparação em tempo constante dos hashes (não revela quantos dígitos acertou).
        if (System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                System.Text.Encoding.ASCII.GetBytes(CodeHash),
                System.Text.Encoding.ASCII.GetBytes(Hash(Id, inputCode ?? string.Empty))))
        {
            IsUsed = true;
            return true;
        }

        return false;
    }

    public static string Hash(Guid salt, string code) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"{salt:N}:{code.Trim()}")));

    /// <summary>E-mail em minúsculas; telefone só com dígitos (o mesmo destino com ou sem máscara).</summary>
    public static string? NormalizeRecipient(string? recipient)
    {
        var value = recipient?.Trim() ?? string.Empty;
        if (value.Contains('@'))
        {
            var email = value.ToLowerInvariant();
            return System.Net.Mail.MailAddress.TryCreate(email, out var parsed) && parsed.Address == email && email.Length <= 150 ? email : null;
        }

        var digits = new string(value.Where(char.IsDigit).ToArray());
        return digits.Length is >= 10 and <= 13 ? digits : null;
    }
}

/// <summary>
/// Regra de cálculo e cotação de frete (docs/30 §4.1).
/// </summary>
public sealed class ShippingRule : AggregateRoot<Guid>
{
    private ShippingRule()
    {
    }

    public ShippingRule(
        Guid tenantId,
        Guid storefrontId,
        string name,
        ShippingRuleType type,
        decimal price,
        int estimatedDays,
        string? startPostalCode = null,
        string? endPostalCode = null,
        string? neighborhood = null,
        decimal? maxRadiusKm = null,
        decimal? minOrderAmount = null,
        decimal? additionalPerKm = null,
        bool isActive = true)
        : base(Ids.New(), tenantId)
    {
        StorefrontId = storefrontId;
        Name = name.Trim();
        Type = type;
        Price = Math.Max(0m, price);
        EstimatedDays = Math.Max(0, estimatedDays);
        StartPostalCode = string.IsNullOrWhiteSpace(startPostalCode) ? null : NormalizeCep(startPostalCode);
        EndPostalCode = string.IsNullOrWhiteSpace(endPostalCode) ? null : NormalizeCep(endPostalCode);
        Neighborhood = neighborhood?.Trim();
        MaxRadiusKm = maxRadiusKm;
        MinOrderAmount = minOrderAmount;
        AdditionalPerKm = additionalPerKm;
        IsActive = isActive;
    }

    public Guid StorefrontId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public ShippingRuleType Type { get; private set; }
    public decimal Price { get; private set; }
    public int EstimatedDays { get; private set; }
    public string? StartPostalCode { get; private set; }
    public string? EndPostalCode { get; private set; }
    public string? Neighborhood { get; private set; }
    public decimal? MaxRadiusKm { get; private set; }
    public decimal? MinOrderAmount { get; private set; }
    public decimal? AdditionalPerKm { get; private set; }
    public bool IsActive { get; private set; } = true;

    public void Update(
        string name,
        ShippingRuleType type,
        decimal price,
        int estimatedDays,
        string? startPostalCode,
        string? endPostalCode,
        string? neighborhood,
        decimal? maxRadiusKm,
        decimal? minOrderAmount,
        decimal? additionalPerKm,
        bool isActive)
    {
        Name = name.Trim();
        Type = type;
        Price = Math.Max(0m, price);
        EstimatedDays = Math.Max(0, estimatedDays);
        StartPostalCode = string.IsNullOrWhiteSpace(startPostalCode) ? null : NormalizeCep(startPostalCode);
        EndPostalCode = string.IsNullOrWhiteSpace(endPostalCode) ? null : NormalizeCep(endPostalCode);
        Neighborhood = neighborhood?.Trim();
        MaxRadiusKm = maxRadiusKm;
        MinOrderAmount = minOrderAmount;
        AdditionalPerKm = additionalPerKm;
        IsActive = isActive;
    }

    public bool AppliesTo(string postalCode, decimal cartSubtotal)
    {
        if (!IsActive)
            return false;

        var clean = NormalizeCep(postalCode);

        switch (Type)
        {
            case ShippingRuleType.StorePickup:
                return true;

            case ShippingRuleType.FreeAboveAmount:
                return MinOrderAmount.HasValue && cartSubtotal >= MinOrderAmount.Value;

            case ShippingRuleType.PostalCodeRange:
                if (string.IsNullOrEmpty(StartPostalCode) || string.IsNullOrEmpty(EndPostalCode))
                    return false;
                return string.CompareOrdinal(clean, StartPostalCode) >= 0 && string.CompareOrdinal(clean, EndPostalCode) <= 0;

            default:
                return true;
        }
    }

    public static string NormalizeCep(string cep)
    {
        return new string(cep.Where(char.IsDigit).ToArray());
    }
}

/// <summary>
/// Avaliação de produto (docs/30 §4.3). Apenas compradores verificados podem avaliar.
/// </summary>
public sealed class ProductReview : AggregateRoot<Guid>
{
    private ProductReview()
    {
    }

    public ProductReview(
        Guid tenantId,
        Guid storefrontId,
        Guid itemId,
        Guid customerId,
        string customerName,
        int rating,
        string? title,
        string comment)
        : base(Ids.New(), tenantId)
    {
        StorefrontId = storefrontId;
        ItemId = itemId;
        CustomerId = customerId;
        CustomerName = customerName.Trim();
        Rating = Math.Clamp(rating, 1, 5);
        Title = title?.Trim();
        Comment = comment.Trim();
        Status = ReviewStatus.Pending;
        CreatedAt = DateTimeOffset.UtcNow;
    }

    public Guid StorefrontId { get; private set; }
    public Guid ItemId { get; private set; }
    public Guid CustomerId { get; private set; }
    public string CustomerName { get; private set; } = string.Empty;
    public int Rating { get; private set; }
    public string? Title { get; private set; }
    public string Comment { get; private set; } = string.Empty;
    public ReviewStatus Status { get; private set; } = ReviewStatus.Pending;
    public Guid? ModeratedBy { get; private set; }
    public DateTimeOffset? ModeratedAt { get; private set; }
    public string? ModerationNotes { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public void Approve(Guid userId, string? notes = null)
    {
        Status = ReviewStatus.Approved;
        ModeratedBy = userId;
        ModeratedAt = DateTimeOffset.UtcNow;
        ModerationNotes = notes?.Trim();
    }

    public void Reject(Guid userId, string? notes = null)
    {
        Status = ReviewStatus.Rejected;
        ModeratedBy = userId;
        ModeratedAt = DateTimeOffset.UtcNow;
        ModerationNotes = notes?.Trim();
    }
}

/// <summary>
/// Lista de desejos / favoritos do comprador (docs/30 §4.3).
/// </summary>
public sealed class Wishlist : AggregateRoot<Guid>
{
    private Wishlist()
    {
    }

    public Wishlist(Guid tenantId, Guid storefrontId, Guid customerId, Guid itemId)
        : base(Ids.New(), tenantId)
    {
        StorefrontId = storefrontId;
        CustomerId = customerId;
        ItemId = itemId;
        CreatedAt = DateTimeOffset.UtcNow;
    }

    public Guid StorefrontId { get; private set; }
    public Guid CustomerId { get; private set; }
    public Guid ItemId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
}

/// <summary>
/// Assinatura de aviso quando produto/variante esgotado voltar ao estoque (docs/30 §4.3).
/// </summary>
public sealed class BackInStockSubscription : AggregateRoot<Guid>
{
    private BackInStockSubscription()
    {
    }

    public BackInStockSubscription(
        Guid tenantId,
        Guid storefrontId,
        Guid itemId,
        Guid? variantId,
        string? email,
        string? phone)
        : base(Ids.New(), tenantId)
    {
        StorefrontId = storefrontId;
        ItemId = itemId;
        VariantId = variantId;
        Email = email?.Trim().ToLowerInvariant();
        Phone = phone?.Trim();
        IsNotified = false;
        CreatedAt = DateTimeOffset.UtcNow;
    }

    public Guid StorefrontId { get; private set; }
    public Guid ItemId { get; private set; }
    public Guid? VariantId { get; private set; }
    public string? Email { get; private set; }
    public string? Phone { get; private set; }
    public bool IsNotified { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? NotifiedAt { get; private set; }

    public void MarkNotified()
    {
        IsNotified = true;
        NotifiedAt = DateTimeOffset.UtcNow;
    }
}

/// <summary>
/// Notificação de recuperação de carrinho abandonado enviada (docs/30 §4.2).
/// </summary>
public sealed class AbandonedCartNotification : AggregateRoot<Guid>
{
    private AbandonedCartNotification()
    {
    }

    public AbandonedCartNotification(
        Guid tenantId,
        Guid storefrontId,
        Guid cartId,
        string channel,
        string recipient,
        string stage)
        : base(Ids.New(), tenantId)
    {
        StorefrontId = storefrontId;
        CartId = cartId;
        Channel = channel.Trim();
        Recipient = recipient.Trim().ToLowerInvariant();
        Stage = stage.Trim(); // "1h" ou "24h"
        SentAt = DateTimeOffset.UtcNow;
    }

    public Guid StorefrontId { get; private set; }
    public Guid CartId { get; private set; }
    public string Channel { get; private set; } = string.Empty;
    public string Recipient { get; private set; } = string.Empty;
    public string Stage { get; private set; } = string.Empty;
    public DateTimeOffset SentAt { get; private set; }
}

/// <summary>
/// Lead capturado no modo vitrine ou pedido sob consulta (docs/30 §4.1).
/// </summary>
public sealed class ShowcaseLead : AggregateRoot<Guid>
{
    private ShowcaseLead()
    {
    }

    public ShowcaseLead(
        Guid tenantId,
        Guid storefrontId,
        Guid? itemId,
        string name,
        string? email,
        string? phone,
        string? message)
        : base(Ids.New(), tenantId)
    {
        StorefrontId = storefrontId;
        ItemId = itemId;
        Name = name.Trim();
        Email = email?.Trim().ToLowerInvariant();
        Phone = phone?.Trim();
        Message = message?.Trim();
        Status = "New";
        CreatedAt = DateTimeOffset.UtcNow;
    }

    public Guid StorefrontId { get; private set; }
    public Guid? ItemId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string? Email { get; private set; }
    public string? Phone { get; private set; }
    public string? Message { get; private set; }
    public string Status { get; private set; } = "New";
    public DateTimeOffset CreatedAt { get; private set; }

    public void UpdateStatus(string status)
    {
        Status = status.Trim();
    }
}
