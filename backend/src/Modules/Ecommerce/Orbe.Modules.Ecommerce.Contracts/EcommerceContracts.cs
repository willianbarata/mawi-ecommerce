namespace Orbe.Modules.Ecommerce.Contracts;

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
    string? ImageUrl);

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
