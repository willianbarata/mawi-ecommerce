namespace Mawi.Modules.Ecommerce.Contracts;

/// <summary>Permissões do backoffice da loja virtual (o papel Gerente recebe "ecommerce.*").</summary>
public static class EcommercePermissions
{
    public const string SettingsManage = "ecommerce.settings.manage";
    public const string ReviewsManage = "ecommerce.reviews.manage";
    /// <summary>Carrinhos abandonados e leads têm dados pessoais de compradores (LGPD).</summary>
    public const string LeadsRead = "ecommerce.leads.read";
}

public record CartItemDto(
    Guid Id,
    Guid ItemId,
    Guid? VariantId,
    string Sku,
    string Name,
    string? VariantName,
    decimal UnitPrice,
    decimal Quantity,
    decimal Total,
    string? ImageUrl,
    IReadOnlyList<CartItemModifierDto> Modifiers,
    string? Options);

/// <summary>Complemento escolhido (ex.: Borda: Catupiry).</summary>
public record CartItemModifierDto(Guid GroupId, string GroupName, Guid OptionId, string OptionName, int Quantity);

/// <summary>Complemento pedido pelo comprador: só ids e quantidade — o preço vem do catálogo.</summary>
public record CartModifierChoiceDto(Guid GroupId, Guid OptionId, int Quantity);

public record CartDto(
    Guid Id,
    Guid StorefrontId,
    string SessionToken,
    Guid? CustomerId,
    string? CustomerName,
    string? CustomerEmail,
    string? CustomerPhone,
    string? CustomerDocument,
    string? CouponCode,
    decimal CouponDiscount,
    string? ShippingPostalCode,
    string? ShippingMethodName,
    decimal ShippingAmount,
    int? ShippingEstimatedDays,
    decimal Subtotal,
    decimal Total,
    IReadOnlyList<CartItemDto> Items);

public record ShippingQuoteDto(
    Guid RuleId,
    string Name,
    string Type,
    decimal Price,
    int EstimatedDays,
    bool IsFree);

public record CheckoutResultDto(
    Guid SessionId,
    Guid? OrderId,
    int? OrderNumber,
    string Status,
    string PaymentMethod,
    decimal TotalAmount,
    string? PixQrCode,
    string? PixCopyPaste,
    string? WhatsAppUrl);

/// <summary>Linha do resumo da compra com preço e promoção do canal da loja.</summary>
public record CheckoutLineDto(Guid ItemId, Guid? VariantId, string Name, decimal Quantity, decimal UnitPrice, decimal Discount, decimal Total, string? PromotionName, Guid? LineId = null, string? Options = null);

/// <summary>Resumo calculado no servidor: itens, cupom, opções de frete e total (o mesmo cálculo do pedido).</summary>
public record CheckoutPreviewDto(
    IReadOnlyList<CheckoutLineDto> Lines,
    decimal ItemsTotal,
    string? CouponCode,
    decimal CouponDiscount,
    string? CouponError,
    bool FreeShipping,
    IReadOnlyList<ShippingQuoteDto> ShippingOptions,
    Guid? ShippingRuleId,
    string? ShippingMethodName,
    decimal ShippingAmount,
    int? ShippingEstimatedDays,
    decimal Total,
    decimal PaymentDiscount = 0m);

/// <summary>Formas de pagamento disponíveis na loja agora (RN-PAY-07).</summary>
public record PaymentOptionsDto(bool Pix, decimal PixDiscountPercent);

/// <summary>Andamento da compra para a página de obrigado (sem dados pessoais do comprador).</summary>
public record CheckoutStatusDto(Guid SessionId, Guid? OrderId, string Status, string PaymentMethod, decimal TotalAmount, string? PixCopyPaste, DateTimeOffset ExpiresAt);

public record BuyerAuthDto(
    string Token,
    Guid CustomerId,
    string Name,
    string? Email,
    string? Phone);

public record BuyerOrderDto(
    Guid Id,
    int Number,
    string Channel,
    string Status,
    decimal Total,
    DateTimeOffset CreatedAt,
    string? TrackingCode);

public record ProductReviewDto(
    Guid Id,
    Guid StorefrontId,
    Guid ItemId,
    Guid CustomerId,
    string CustomerName,
    int Rating,
    string? Title,
    string Comment,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ModeratedAt);

public record WishlistItemDto(
    Guid Id,
    Guid StorefrontId,
    Guid CustomerId,
    Guid ItemId,
    DateTimeOffset CreatedAt);

public record BackInStockDto(
    Guid Id,
    Guid StorefrontId,
    Guid ItemId,
    Guid? VariantId,
    string? Email,
    string? Phone,
    bool IsNotified,
    DateTimeOffset CreatedAt);

/// <summary>Carrinho abandonado para o painel. Sem o token da sessão: ele dá acesso ao carrinho do comprador.</summary>
public record AbandonedCartDto(
    Guid CartId,
    Guid StorefrontId,
    Guid? CustomerId,
    string? CustomerName,
    string? CustomerEmail,
    string? CustomerPhone,
    decimal Subtotal,
    decimal Total,
    int ItemCount,
    DateTimeOffset UpdatedAt,
    bool Notified1h,
    bool Notified24h);

public record ShowcaseLeadDto(
    Guid Id,
    Guid StorefrontId,
    Guid? ItemId,
    string Name,
    string? Email,
    string? Phone,
    string? Message,
    string Status,
    DateTimeOffset CreatedAt);

public record FeedItemDto(
    Guid ItemId,
    string Title,
    string Description,
    string Link,
    string ImageLink,
    decimal Price,
    string Availability,
    string Brand);

/// <summary>Regra de frete para a tela de configuração da loja.</summary>
public record ShippingRuleDto(
    Guid Id,
    Guid StorefrontId,
    string Name,
    string Type,
    decimal Price,
    int EstimatedDays,
    string? StartPostalCode,
    string? EndPostalCode,
    string? Neighborhood,
    decimal? MaxRadiusKm,
    decimal? MinOrderAmount,
    decimal? AdditionalPerKm,
    bool IsActive);
