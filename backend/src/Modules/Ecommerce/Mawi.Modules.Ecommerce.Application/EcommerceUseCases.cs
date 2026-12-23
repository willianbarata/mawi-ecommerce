using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Mawi.Application.Abstractions;
using Mawi.Application.Events;
using Mawi.Application.Messaging;
using Mawi.Modules.Catalog.Contracts;
using Mawi.Modules.Customers.Contracts;
using Mawi.Modules.Ecommerce.Contracts;
using Mawi.Modules.Ecommerce.Domain;
using Mawi.Modules.Notifications.Contracts;
using Mawi.Modules.Payments.Contracts;
using Mawi.Modules.Sales.Contracts;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.Time;

namespace Mawi.Modules.Ecommerce.Application;

// ==========================================
// PORTAS / REPOSITÓRIOS
// ==========================================

public interface ICartRepository
{
    Task<Cart?> GetBySessionAsync(Guid storefrontId, string sessionToken, CancellationToken cancellationToken);
    Task<Cart?> GetByCustomerAsync(Guid storefrontId, Guid customerId, CancellationToken cancellationToken);
    Task<Cart?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<Cart>> ListAbandonedAsync(Guid storefrontId, DateTimeOffset updatedBefore, CancellationToken cancellationToken);
    void Add(Cart cart);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public interface ICheckoutSessionRepository
{
    Task<CheckoutSession?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<CheckoutSession?> FindByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken);
    Task<CheckoutSession?> FindByOrderIdAsync(Guid orderId, CancellationToken cancellationToken);
    Task<IReadOnlyList<CheckoutSession>> ListExpiredAsync(DateTimeOffset threshold, CancellationToken cancellationToken);
    void Add(CheckoutSession session);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public interface ICustomerLoginCodeRepository
{
    Task<CustomerLoginCode?> FindValidCodeAsync(Guid storefrontId, string recipient, CancellationToken cancellationToken);
    Task<int> CountSentSinceAsync(Guid storefrontId, string recipient, DateTimeOffset since, CancellationToken cancellationToken);
    void Add(CustomerLoginCode code);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public interface IShippingRuleRepository
{
    Task<IReadOnlyList<ShippingRule>> ListActiveAsync(Guid storefrontId, CancellationToken cancellationToken);
    Task<IReadOnlyList<ShippingRule>> ListAllAsync(Guid storefrontId, CancellationToken cancellationToken);
    Task<ShippingRule?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    void Add(ShippingRule rule);
    void Remove(ShippingRule rule);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public interface IProductReviewRepository
{
    Task<IReadOnlyList<ProductReview>> ListByItemAsync(Guid storefrontId, Guid itemId, bool onlyApproved, CancellationToken cancellationToken);
    Task<IReadOnlyList<ProductReview>> ListAllAsync(Guid storefrontId, ReviewStatus? status, CancellationToken cancellationToken);
    Task<ProductReview?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    void Add(ProductReview review);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public interface IWishlistRepository
{
    Task<IReadOnlyList<Wishlist>> ListByCustomerAsync(Guid storefrontId, Guid customerId, CancellationToken cancellationToken);
    Task<Wishlist?> FindAsync(Guid storefrontId, Guid customerId, Guid itemId, CancellationToken cancellationToken);
    void Add(Wishlist wishlist);
    void Remove(Wishlist wishlist);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public interface IBackInStockSubscriptionRepository
{
    Task<IReadOnlyList<BackInStockSubscription>> ListPendingByItemAsync(Guid storefrontId, Guid itemId, Guid? variantId, CancellationToken cancellationToken);
    void Add(BackInStockSubscription subscription);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public interface IAbandonedCartNotificationRepository
{
    Task<bool> HasBeenNotifiedAsync(Guid storefrontId, Guid cartId, string stage, CancellationToken cancellationToken);
    void Add(AbandonedCartNotification notification);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public interface IShowcaseLeadRepository
{
    Task<IReadOnlyList<ShowcaseLead>> ListAllAsync(Guid storefrontId, CancellationToken cancellationToken);
    Task<ShowcaseLead?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    void Add(ShowcaseLead lead);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Token do comprador da loja (login por código). Assinado com chave derivada da chave do servidor
/// e válido só na empresa (tenant) da loja que o emitiu.
/// </summary>
public interface IBuyerTokenService
{
    string GenerateToken(Guid tenantId, Guid customerId, string name, string? email, string? phone);

    /// <summary>Nulo se a assinatura não confere, se expirou ou se o token é de outra empresa.</summary>
    (Guid TenantId, Guid CustomerId, string Name, string? Email, string? Phone)? ValidateToken(string token);
}

// ==========================================
// MAPEADORES
// ==========================================

internal static class EcommerceMapping
{
    public static CartDto ToDto(Cart c) => new(
        c.Id,
        c.StorefrontId,
        c.SessionToken,
        c.CustomerId,
        c.CustomerName,
        c.CustomerEmail,
        c.CustomerPhone,
        c.CustomerDocument,
        c.CouponCode,
        c.CouponDiscount,
        c.ShippingPostalCode,
        c.ShippingMethodName,
        c.ShippingAmount,
        c.ShippingEstimatedDays,
        c.Subtotal,
        c.Total,
        c.Items.Select(i => new CartItemDto(
            i.Id,
            i.ItemId,
            i.VariantId,
            i.Sku,
            i.Name,
            i.VariantName,
            i.UnitPrice,
            i.Quantity,
            i.Total,
            i.ImageUrl,
            i.Modifiers.Select(m => new CartItemModifierDto(m.GroupId, m.GroupName, m.OptionId, m.OptionName, m.Quantity)).ToList(),
            Describe(i.Modifiers))).ToList());

    /// <summary>"Massa: Tradicional · Borda: Catupiry".</summary>
    public static string? Describe(IReadOnlyList<CartItemModifier> modifiers) =>
        modifiers.Count == 0 ? null : new PricedModifiers(0m, modifiers.Select(m => new PricedModifierChoice(m.GroupId, m.GroupName, m.OptionId, m.OptionName, m.Quantity)).ToList()).Describe();

    public static ShippingQuoteDto ToDto(ShippingRule r, decimal finalPrice) => new(
        r.Id,
        r.Name,
        r.Type.ToString(),
        finalPrice,
        r.EstimatedDays,
        finalPrice == 0);

    public static ProductReviewDto ToDto(ProductReview r) => new(
        r.Id,
        r.StorefrontId,
        r.ItemId,
        r.CustomerId,
        r.CustomerName,
        r.Rating,
        r.Title,
        r.Comment,
        r.Status.ToString(),
        r.CreatedAt,
        r.ModeratedAt);

    public static WishlistItemDto ToDto(Wishlist w) => new(
        w.Id,
        w.StorefrontId,
        w.CustomerId,
        w.ItemId,
        w.CreatedAt);

    public static BackInStockDto ToDto(BackInStockSubscription b) => new(
        b.Id,
        b.StorefrontId,
        b.ItemId,
        b.VariantId,
        b.Email,
        b.Phone,
        b.IsNotified,
        b.CreatedAt);

    public static ShowcaseLeadDto ToDto(ShowcaseLead l) => new(
        l.Id,
        l.StorefrontId,
        l.ItemId,
        l.Name,
        l.Email,
        l.Phone,
        l.Message,
        l.Status,
        l.CreatedAt);

    public static AbandonedCartDto ToAbandonedCartDto(Cart c, bool notified1h, bool notified24h) => new(
        c.Id,
        c.StorefrontId,
        c.CustomerId,
        c.CustomerName,
        c.CustomerEmail,
        c.CustomerPhone,
        c.Subtotal,
        c.Total,
        c.Items.Count,
        c.UpdatedAt,
        notified1h,
        notified24h);
}

// ==========================================
// CASOS DE USO: CARRINHO
// ==========================================

public sealed record GetOrCreateCartQuery(Guid StorefrontId, string SessionToken, Guid? CustomerId = null) : IQuery<CartDto>;

internal sealed class GetOrCreateCartHandler(
    ITenantContext tenant,
    ICartRepository carts) : IQueryHandler<GetOrCreateCartQuery, CartDto>
{
    public async Task<Result<CartDto>> Handle(GetOrCreateCartQuery q, CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequireTenantId();
        var cart = await carts.GetBySessionAsync(q.StorefrontId, q.SessionToken, cancellationToken);

        if (cart is null)
        {
            cart = new Cart(tenantId, q.StorefrontId, q.SessionToken, q.CustomerId);
            carts.Add(cart);
            await carts.SaveChangesAsync(cancellationToken);
        }
        else if (q.CustomerId.HasValue && cart.CustomerId != q.CustomerId)
        {
            cart.AttachCustomer(q.CustomerId.Value, cart.CustomerName, cart.CustomerEmail, cart.CustomerPhone, cart.CustomerDocument);
            await carts.SaveChangesAsync(cancellationToken);
        }

        return EcommerceMapping.ToDto(cart);
    }
}

public sealed record AddCartItemCommand(
    Guid StorefrontId,
    string SessionToken,
    Guid ItemId,
    Guid? VariantId,
    decimal Quantity,
    IReadOnlyList<CartModifierChoiceDto>? Modifiers = null) : ICommand<CartDto>;

internal sealed class AddCartItemHandler(
    ITenantContext tenant,
    ICartRepository carts,
    ICatalogQueries catalog) : ICommandHandler<AddCartItemCommand, CartDto>
{
    public async Task<Result<CartDto>> Handle(AddCartItemCommand cmd, CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequireTenantId();
        var cart = await carts.GetBySessionAsync(cmd.StorefrontId, cmd.SessionToken, cancellationToken);
        if (cart is null)
        {
            cart = new Cart(tenantId, cmd.StorefrontId, cmd.SessionToken);
            carts.Add(cart);
        }

        var items = await catalog.GetForSaleAsync([(cmd.ItemId, cmd.VariantId)], cancellationToken);
        var item = items.FirstOrDefault();
        if (item is null)
        {
            return Error.NotFound("catalog.item_not_found", "Item não encontrado no catálogo ou indisponível para venda.");
        }

        // CA-FOOD-02: grupos obrigatórios (massa da pizza) e limites validados antes de entrar no carrinho.
        var modifiers = await catalog.PriceModifiersAsync(item.ItemId, cmd.VariantId, CheckoutCalculator.Choices(cmd.Modifiers), cancellationToken);
        if (modifiers.IsFailure)
        {
            return modifiers.Error;
        }

        cart.AddOrUpdateItem(
            item.ItemId,
            item.VariantId,
            item.Sku ?? string.Empty,
            item.Name,
            null,
            item.Price + modifiers.Value.Extra,
            cmd.Quantity,
            null,
            modifiers.Value.Choices.Select(c => new CartItemModifier(c.GroupId, c.GroupName, c.OptionId, c.OptionName, c.Quantity)).ToList());

        await carts.SaveChangesAsync(cancellationToken);
        return EcommerceMapping.ToDto(cart);
    }
}

public sealed record UpdateCartItemCommand(
    Guid StorefrontId,
    string SessionToken,
    Guid ItemId,
    Guid? VariantId,
    decimal Quantity,
    Guid? LineId = null) : ICommand<CartDto>;

internal sealed class UpdateCartItemHandler(
    ICartRepository carts) : ICommandHandler<UpdateCartItemCommand, CartDto>
{
    public async Task<Result<CartDto>> Handle(UpdateCartItemCommand cmd, CancellationToken cancellationToken)
    {
        var cart = await carts.GetBySessionAsync(cmd.StorefrontId, cmd.SessionToken, cancellationToken);
        if (cart is null)
        {
            return Error.NotFound("ecommerce.cart_not_found", "Carrinho não encontrado.");
        }

        cart.SetItemQuantity(cmd.ItemId, cmd.VariantId, cmd.Quantity, cmd.LineId);
        await carts.SaveChangesAsync(cancellationToken);
        return EcommerceMapping.ToDto(cart);
    }
}

public sealed record RemoveCartItemCommand(
    Guid StorefrontId,
    string SessionToken,
    Guid ItemId,
    Guid? VariantId,
    Guid? LineId = null) : ICommand<CartDto>;

internal sealed class RemoveCartItemHandler(
    ICartRepository carts) : ICommandHandler<RemoveCartItemCommand, CartDto>
{
    public async Task<Result<CartDto>> Handle(RemoveCartItemCommand cmd, CancellationToken cancellationToken)
    {
        var cart = await carts.GetBySessionAsync(cmd.StorefrontId, cmd.SessionToken, cancellationToken);
        if (cart is null)
        {
            return Error.NotFound("ecommerce.cart_not_found", "Carrinho não encontrado.");
        }

        cart.RemoveItem(cmd.ItemId, cmd.VariantId, cmd.LineId);
        await carts.SaveChangesAsync(cancellationToken);
        return EcommerceMapping.ToDto(cart);
    }
}

public sealed record ApplyCartCouponCommand(
    Guid StorefrontId,
    string SessionToken,
    string CouponCode) : ICommand<CartDto>;

internal sealed class ApplyCartCouponHandler(
    ICartRepository carts,
    CheckoutCalculator calculator) : ICommandHandler<ApplyCartCouponCommand, CartDto>
{
    /// <summary>Cupom validado pelas regras de Vendas (mínimo, vigência, canal, limites); o desconto é recalculado no checkout.</summary>
    public async Task<Result<CartDto>> Handle(ApplyCartCouponCommand cmd, CancellationToken cancellationToken)
    {
        var cart = await carts.GetBySessionAsync(cmd.StorefrontId, cmd.SessionToken, cancellationToken);
        if (cart is null)
        {
            return Error.NotFound("ecommerce.cart_not_found", "Carrinho não encontrado.");
        }

        if (string.IsNullOrWhiteSpace(cmd.CouponCode))
        {
            return Error.Validation("ecommerce.coupon_invalid", "Informe o cupom.");
        }

        var preview = await calculator.CalculateAsync(cart, null, null, cmd.CouponCode, null, cancellationToken);
        if (preview.IsFailure)
        {
            return preview.Error;
        }

        if (preview.Value.CouponCode is null)
        {
            return Error.Validation("ecommerce.coupon_invalid", preview.Value.CouponError ?? "Cupom inválido.");
        }

        cart.ApplyCoupon(preview.Value.CouponCode, preview.Value.CouponDiscount);
        await carts.SaveChangesAsync(cancellationToken);
        return EcommerceMapping.ToDto(cart);
    }
}

public sealed record RemoveCartCouponCommand(
    Guid StorefrontId,
    string SessionToken) : ICommand<CartDto>;

internal sealed class RemoveCartCouponHandler(
    ICartRepository carts) : ICommandHandler<RemoveCartCouponCommand, CartDto>
{
    public async Task<Result<CartDto>> Handle(RemoveCartCouponCommand cmd, CancellationToken cancellationToken)
    {
        var cart = await carts.GetBySessionAsync(cmd.StorefrontId, cmd.SessionToken, cancellationToken);
        if (cart is null)
        {
            return Error.NotFound("ecommerce.cart_not_found", "Carrinho não encontrado.");
        }

        cart.RemoveCoupon();
        await carts.SaveChangesAsync(cancellationToken);
        return EcommerceMapping.ToDto(cart);
    }
}

public sealed record SetCartShippingCommand(
    Guid StorefrontId,
    string SessionToken,
    string PostalCode,
    Guid ShippingRuleId) : ICommand<CartDto>;

/// <summary>Grava no carrinho a opção de frete escolhida — o valor vem da regra cadastrada, nunca do navegador.</summary>
internal sealed class SetCartShippingHandler(
    ICartRepository carts,
    CheckoutCalculator calculator) : ICommandHandler<SetCartShippingCommand, CartDto>
{
    public async Task<Result<CartDto>> Handle(SetCartShippingCommand cmd, CancellationToken cancellationToken)
    {
        var cart = await carts.GetBySessionAsync(cmd.StorefrontId, cmd.SessionToken, cancellationToken);
        if (cart is null)
        {
            return Error.NotFound("ecommerce.cart_not_found", "Carrinho não encontrado.");
        }

        var preview = await calculator.CalculateAsync(cart, cmd.PostalCode, cmd.ShippingRuleId, null, null, cancellationToken);
        if (preview.IsFailure)
        {
            return preview.Error;
        }

        if (preview.Value.ShippingMethodName is null)
        {
            return CheckoutCalculator.ShippingUnavailable;
        }

        cart.SetShipping(cmd.PostalCode, preview.Value.ShippingMethodName, preview.Value.ShippingAmount, preview.Value.ShippingEstimatedDays);
        await carts.SaveChangesAsync(cancellationToken);
        return EcommerceMapping.ToDto(cart);
    }
}

// ==========================================
// CASOS DE USO: FRETE (F4-BE-05)
// ==========================================

public sealed record QuoteShippingQuery(
    Guid StorefrontId,
    string PostalCode,
    decimal CartSubtotal) : IQuery<IReadOnlyList<ShippingQuoteDto>>;

internal sealed class QuoteShippingHandler(CheckoutCalculator calculator) : IQueryHandler<QuoteShippingQuery, IReadOnlyList<ShippingQuoteDto>>
{
    public async Task<Result<IReadOnlyList<ShippingQuoteDto>>> Handle(QuoteShippingQuery q, CancellationToken cancellationToken) =>
        Result.Success(await calculator.ShippingOptionsAsync(q.StorefrontId, q.PostalCode, q.CartSubtotal, cancellationToken));
}

/// <summary>
/// Fonte única dos valores da compra (RN-ECO-01): preço e promoções cotados no canal da loja, cupom validado em Vendas
/// e frete pelas regras cadastradas. Carrinho, resumo do checkout e pedido usam o mesmo cálculo.
/// </summary>
public sealed class CheckoutCalculator(
    ITenantContext tenant,
    ICatalogQueries catalog,
    IPricingService pricing,
    IShippingRuleRepository rules,
    ISalesStorefrontService sales,
    IPaymentsStorefrontService payments,
    IClock clock)
{
    public const string PixMethod = "pix";

    /// <summary>Opção padrão quando a loja ainda não cadastrou regras de frete.</summary>
    public static readonly Guid DefaultShippingId = Guid.Empty;

    public static readonly Error ShippingUnavailable = Error.Validation("ecommerce.shipping_unavailable", "Escolha uma opção de entrega disponível para o seu CEP.");

    public static IReadOnlyList<ModifierChoice> Choices(IReadOnlyList<CartModifierChoiceDto>? choices) =>
        (choices ?? []).Select(c => new ModifierChoice(c.GroupId, c.OptionId, c.Quantity)).ToList();

    public async Task<IReadOnlyList<ShippingQuoteDto>> ShippingOptionsAsync(Guid storefrontId, string postalCode, decimal itemsTotal, CancellationToken cancellationToken)
    {
        if (ShippingRule.NormalizeCep(postalCode).Length != 8)
        {
            return [];
        }

        var activeRules = await rules.ListActiveAsync(storefrontId, cancellationToken);
        var applicable = activeRules
            .Where(r => r.AppliesTo(postalCode, itemsTotal))
            .Select(r => EcommerceMapping.ToDto(r, r.Type == ShippingRuleType.FreeAboveAmount ? 0m : r.Price))
            .ToList();

        if (applicable.Count == 0 && activeRules.Count == 0)
        {
            applicable.Add(new ShippingQuoteDto(DefaultShippingId, "Entrega Padrão", "Standard", 20.00m, 5, false));
        }

        return applicable.OrderBy(s => s.Price).ToList();
    }

    public async Task<Result<CheckoutPreviewDto>> CalculateAsync(Cart cart, string? postalCode, Guid? shippingRuleId, string? couponCode, string? paymentMethod, CancellationToken cancellationToken)
    {
        if (cart.Items.Count == 0)
        {
            return Error.Validation("ecommerce.cart_empty", "O carrinho está vazio.");
        }

        var keys = cart.Items.Select(i => (i.ItemId, i.VariantId)).ToList();
        var snapshots = (await catalog.GetForSaleAsync(keys, cancellationToken)).DistinctBy(s => (s.ItemId, s.VariantId)).ToDictionary(s => (s.ItemId, s.VariantId));
        if (cart.Items.Any(i => !snapshots.ContainsKey((i.ItemId, i.VariantId))))
        {
            return Error.Validation("ecommerce.item_out_of_stock", "Um ou mais itens do carrinho não estão mais disponíveis.");
        }

        var quote = await pricing.QuoteAsync(
            new PriceRequest(cart.Items.Select(i => new PriceRequestLine(i.ItemId, i.VariantId, i.Quantity)).ToList(), SalesChannels.Ecommerce, tenant.EstablishmentId, cart.CustomerId, null, clock.UtcNow),
            cancellationToken);

        var lines = new List<CheckoutLineDto>();
        for (var index = 0; index < cart.Items.Count; index++)
        {
            var item = cart.Items[index];
            var snap = snapshots[(item.ItemId, item.VariantId)];
            var q = index < quote.Lines.Count && quote.Lines[index].ItemId == item.ItemId && quote.Lines[index].VariantId == item.VariantId ? quote.Lines[index] : null;

            // Complementos repetem a validação e o preço atual do catálogo (o valor gravado no carrinho é só exibição).
            var modifiers = await catalog.PriceModifiersAsync(item.ItemId, item.VariantId, item.Modifiers.Select(m => new ModifierChoice(m.GroupId, m.OptionId, m.Quantity)).ToList(), cancellationToken);
            if (modifiers.IsFailure)
            {
                return Error.Validation("ecommerce.item_options_invalid", $"Revise as opções de \"{snap.Name}\": {modifiers.Error.Message}");
            }

            var unit = (q?.UnitPrice ?? snap.Price) + modifiers.Value.Extra;
            var discount = q?.Discount ?? 0m;
            lines.Add(new CheckoutLineDto(item.ItemId, item.VariantId, q?.Name ?? snap.Name, item.Quantity, unit, discount, decimal.Round(unit * item.Quantity - discount, 2), discount > 0 ? q?.PromotionName : null, item.Id, modifiers.Value.Choices.Count > 0 ? modifiers.Value.Describe() : null));
        }

        var itemsTotal = lines.Sum(l => l.Total);

        string? appliedCoupon = null;
        string? couponError = null;
        decimal couponDiscount = 0m;
        var freeShipping = false;
        var code = string.IsNullOrWhiteSpace(couponCode) ? cart.CouponCode : couponCode.Trim();
        if (!string.IsNullOrWhiteSpace(code))
        {
            var coupon = await sales.EvaluateCouponAsync(code, itemsTotal, cart.CustomerId, cancellationToken);
            if (coupon.IsSuccess)
            {
                appliedCoupon = coupon.Value.Code;
                couponDiscount = Math.Min(coupon.Value.Discount, itemsTotal);
                freeShipping = coupon.Value.FreeShipping;
            }
            else
            {
                couponError = coupon.Error.Message;
            }
        }

        var options = string.IsNullOrWhiteSpace(postalCode) ? [] : await ShippingOptionsAsync(cart.StorefrontId, postalCode, itemsTotal, cancellationToken);
        var selected = shippingRuleId is { } id ? options.FirstOrDefault(o => o.RuleId == id) : null;
        var shipping = selected is null || freeShipping ? 0m : selected.Price;

        // RN-PAY-15: desconto do Pix só sobre os produtos, nunca sobre o frete.
        var productsNet = Math.Max(0m, itemsTotal - couponDiscount);
        var paymentDiscount = paymentMethod == PixMethod
            ? StorefrontPaymentDiscount.Amount(productsNet, (await payments.GetOptionsAsync(cancellationToken)).PixDiscountPercent)
            : 0m;

        return new CheckoutPreviewDto(
            lines,
            itemsTotal,
            appliedCoupon,
            couponDiscount,
            couponError,
            freeShipping,
            options,
            selected?.RuleId,
            selected?.Name,
            shipping,
            selected?.EstimatedDays,
            productsNet - paymentDiscount + shipping,
            paymentDiscount);
    }
}

/// <summary>Resumo da compra para o carrinho e o checkout (o mesmo cálculo que vira o pedido).</summary>
public sealed record CheckoutPreviewQuery(
    Guid StorefrontId,
    string SessionToken,
    string? PostalCode = null,
    Guid? ShippingRuleId = null,
    string? CouponCode = null,
    string? PaymentMethod = null) : IQuery<CheckoutPreviewDto>;

internal sealed class CheckoutPreviewHandler(ICartRepository carts, CheckoutCalculator calculator) : IQueryHandler<CheckoutPreviewQuery, CheckoutPreviewDto>
{
    public async Task<Result<CheckoutPreviewDto>> Handle(CheckoutPreviewQuery q, CancellationToken cancellationToken)
    {
        var cart = await carts.GetBySessionAsync(q.StorefrontId, q.SessionToken, cancellationToken);
        if (cart is null)
        {
            return Error.NotFound("ecommerce.cart_not_found", "Carrinho não encontrado.");
        }

        return await calculator.CalculateAsync(cart, q.PostalCode, q.ShippingRuleId, q.CouponCode, q.PaymentMethod, cancellationToken);
    }
}

public sealed record CreateShippingRuleCommand(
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
    decimal? AdditionalPerKm) : ICommand<ShippingRule>;

internal sealed class CreateShippingRuleHandler(
    ITenantContext tenant,
    IShippingRuleRepository rules) : ICommandHandler<CreateShippingRuleCommand, ShippingRule>
{
    public async Task<Result<ShippingRule>> Handle(CreateShippingRuleCommand cmd, CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequireTenantId();
        if (!Enum.TryParse<ShippingRuleType>(cmd.Type, true, out var ruleType))
        {
            return Error.Validation("shipping.invalid_type", "Tipo de regra de frete inválido.");
        }

        var rule = new ShippingRule(
            tenantId,
            cmd.StorefrontId,
            cmd.Name,
            ruleType,
            cmd.Price,
            cmd.EstimatedDays,
            cmd.StartPostalCode,
            cmd.EndPostalCode,
            cmd.Neighborhood,
            cmd.MaxRadiusKm,
            cmd.MinOrderAmount,
            cmd.AdditionalPerKm);

        rules.Add(rule);
        await rules.SaveChangesAsync(cancellationToken);
        return rule;
    }
}

public sealed record UpdateShippingRuleCommand(
    Guid Id,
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
    bool IsActive) : ICommand<ShippingRule>;

internal sealed class UpdateShippingRuleHandler(
    IShippingRuleRepository rules) : ICommandHandler<UpdateShippingRuleCommand, ShippingRule>
{
    public async Task<Result<ShippingRule>> Handle(UpdateShippingRuleCommand cmd, CancellationToken cancellationToken)
    {
        var rule = await rules.GetByIdAsync(cmd.Id, cancellationToken);
        if (rule is null)
        {
            return Error.NotFound("shipping.rule_not_found", "Regra de frete não encontrada.");
        }

        if (!Enum.TryParse<ShippingRuleType>(cmd.Type, true, out var ruleType))
        {
            return Error.Validation("shipping.invalid_type", "Tipo de regra de frete inválido.");
        }

        rule.Update(
            cmd.Name,
            ruleType,
            cmd.Price,
            cmd.EstimatedDays,
            cmd.StartPostalCode,
            cmd.EndPostalCode,
            cmd.Neighborhood,
            cmd.MaxRadiusKm,
            cmd.MinOrderAmount,
            cmd.AdditionalPerKm,
            cmd.IsActive);

        await rules.SaveChangesAsync(cancellationToken);
        return rule;
    }
}

public sealed record DeleteShippingRuleCommand(Guid Id) : ICommand;

internal sealed class DeleteShippingRuleHandler(
    IShippingRuleRepository rules) : ICommandHandler<DeleteShippingRuleCommand>
{
    public async Task<Result> Handle(DeleteShippingRuleCommand cmd, CancellationToken cancellationToken)
    {
        var rule = await rules.GetByIdAsync(cmd.Id, cancellationToken);
        if (rule is null)
        {
            return Error.NotFound("shipping.rule_not_found", "Regra de frete não encontrada.");
        }

        rules.Remove(rule);
        await rules.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

// ==========================================
// CASOS DE USO: LOGIN SEM SENHA (F4-BE-04)
// ==========================================

public sealed record SendLoginCodeCommand(
    Guid StorefrontId,
    string Recipient,
    string Channel) : ICommand<bool>;

internal sealed class SendLoginCodeHandler(
    ITenantContext tenant,
    ICustomerLoginCodeRepository codes,
    INotificationsService notifications,
    IClock clock) : ICommandHandler<SendLoginCodeCommand, bool>
{
    /// <summary>No máximo 3 códigos por destino a cada 10 minutos (cada um com 5 tentativas).</summary>
    public const int MaxCodesPerWindow = 3;

    public static readonly Error InvalidRecipient = Error.Validation("auth.invalid_recipient", "Informe um e-mail ou celular com DDD válido.");
    public static readonly Error TooManyCodes = Error.Validation("auth.too_many_codes", "Muitos códigos pedidos. Aguarde alguns minutos e tente de novo.");

    public async Task<Result<bool>> Handle(SendLoginCodeCommand cmd, CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequireTenantId();
        var recipient = CustomerLoginCode.NormalizeRecipient(cmd.Recipient);
        if (recipient is null)
        {
            return InvalidRecipient;
        }

        var channel = recipient.Contains('@') ? LoginCodeChannel.Email : LoginCodeChannel.WhatsApp;
        if (await codes.CountSentSinceAsync(cmd.StorefrontId, recipient, clock.UtcNow.AddMinutes(-10), cancellationToken) >= MaxCodesPerWindow)
        {
            return TooManyCodes;
        }

        // Código de uso único: gerador criptográfico (Random.Shared é previsível). Só o hash é gravado.
        var randomCode = System.Security.Cryptography.RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
        var loginCode = new CustomerLoginCode(tenantId, cmd.StorefrontId, randomCode, channel, recipient);
        codes.Add(loginCode);
        await codes.SaveChangesAsync(cancellationToken);

        await notifications.EnqueueAsync(new SendNotificationRequest(
            Channel: channel == LoginCodeChannel.WhatsApp ? "whatsapp" : "email",
            Recipient: recipient,
            Subject: "Seu código de acesso",
            Body: $"Seu código de acesso para a loja é: {randomCode}. Ele expira em 10 minutos. Não compartilhe com ninguém."), cancellationToken);

        return true;
    }
}

public sealed record VerifyLoginCodeCommand(
    Guid StorefrontId,
    string Recipient,
    string Code,
    string? SessionToken = null) : ICommand<BuyerAuthDto>;

internal sealed class VerifyLoginCodeHandler(
    ITenantContext tenant,
    ICustomerLoginCodeRepository codes,
    ICustomerQueries customers,
    ICartRepository carts,
    IBuyerTokenService tokens) : ICommandHandler<VerifyLoginCodeCommand, BuyerAuthDto>
{
    public async Task<Result<BuyerAuthDto>> Handle(VerifyLoginCodeCommand cmd, CancellationToken cancellationToken)
    {
        var recipient = CustomerLoginCode.NormalizeRecipient(cmd.Recipient);
        var code = recipient is null ? null : await codes.FindValidCodeAsync(cmd.StorefrontId, recipient, cancellationToken);
        if (code is null)
        {
            return Error.Validation("auth.code_not_found", "Código de verificação expirado ou inexistente.");
        }

        if (!code.Verify(cmd.Code))
        {
            await codes.SaveChangesAsync(cancellationToken);
            return Error.Validation("auth.invalid_code", "Código inválido ou limite de tentativas excedido.");
        }

        await codes.SaveChangesAsync(cancellationToken);

        var isEmail = recipient!.Contains('@');
        var email = isEmail ? recipient : null;
        var phone = !isEmail ? recipient : null;
        var defaultName = isEmail ? email!.Split('@')[0] : "Cliente";

        var customerId = await customers.GetOrCreateCustomerAsync(
            defaultName,
            email,
            phone,
            document: null,
            cancellationToken);

        var customer = await customers.GetAsync(customerId, cancellationToken);
        var customerName = customer?.Name ?? defaultName;

        if (!string.IsNullOrWhiteSpace(cmd.SessionToken))
        {
            var cart = await carts.GetBySessionAsync(cmd.StorefrontId, cmd.SessionToken, cancellationToken);
            if (cart is not null)
            {
                cart.AttachCustomer(customerId, customerName, email, phone, customer?.Document);
                await carts.SaveChangesAsync(cancellationToken);
            }
        }

        var token = tokens.GenerateToken(tenant.RequireTenantId(), customerId, customerName, email, phone);

        return new BuyerAuthDto(
            token,
            customerId,
            customerName,
            email,
            phone);
    }
}

public sealed record GetBuyerOrdersQuery(Guid CustomerId) : IQuery<IReadOnlyList<BuyerOrderDto>>;

internal sealed class GetBuyerOrdersHandler(
    ISalesStorefrontService sales) : IQueryHandler<GetBuyerOrdersQuery, IReadOnlyList<BuyerOrderDto>>
{
    public async Task<Result<IReadOnlyList<BuyerOrderDto>>> Handle(GetBuyerOrdersQuery q, CancellationToken cancellationToken)
    {
        var summaries = await sales.GetOrdersByCustomerAsync(q.CustomerId, cancellationToken);
        var list = summaries.Select(s => new BuyerOrderDto(
            s.OrderId,
            (int)s.Number,
            "ecommerce",
            s.Status,
            s.Total,
            s.CreatedAt,
            null)).ToList();

        return list;
    }
}

// ==========================================
// CASOS DE USO: CHECKOUT (F4-BE-03, F4-BE-10)
// ==========================================

public sealed record CustomerCheckoutInput(
    string Name,
    string? Email,
    string Phone,
    string? Document);

public sealed record DeliveryAddressInput(
    string PostalCode,
    string Street,
    string Number,
    string? Complement,
    string Neighborhood,
    string City,
    string State);

public sealed record ProcessCheckoutCommand(
    Guid StorefrontId,
    string SessionToken,
    CustomerCheckoutInput Customer,
    DeliveryAddressInput Address,
    Guid ShippingRuleId,
    string? CouponCode,
    string PaymentMethod,
    string IdempotencyKey,
    string StorefrontMode = "Ecommerce",
    string? StoreWhatsApp = null) : ICommand<CheckoutResultDto>;

internal sealed class ProcessCheckoutHandler(
    ITenantContext tenant,
    ICartRepository carts,
    ICheckoutSessionRepository sessions,
    ICustomerQueries customers,
    CheckoutCalculator calculator,
    ISalesStorefrontService sales,
    IPaymentsStorefrontService payments) : ICommandHandler<ProcessCheckoutCommand, CheckoutResultDto>
{
    private static readonly string[] PaymentMethods = ["pix", "whatsapp"];

    public async Task<Result<CheckoutResultDto>> Handle(ProcessCheckoutCommand cmd, CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequireTenantId();

        // 1. Idempotência: o mesmo envio devolve a mesma compra.
        if (!string.IsNullOrWhiteSpace(cmd.IdempotencyKey))
        {
            var existing = await sessions.FindByIdempotencyKeyAsync(cmd.IdempotencyKey, cancellationToken);
            if (existing is not null)
            {
                return new CheckoutResultDto(existing.Id, existing.OrderId, null, existing.Status.ToString(), existing.PaymentMethod, existing.TotalAmount, existing.PixQrCode, existing.PixCopyPaste, null);
            }
        }

        var paymentMethod = cmd.PaymentMethod?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!PaymentMethods.Contains(paymentMethod))
        {
            return Error.Validation("ecommerce.payment_method_invalid", "Forma de pagamento indisponível.");
        }

        // Loja no modo "catálogo WhatsApp" nunca cobra online.
        if (string.Equals(cmd.StorefrontMode, "WhatsAppCatalog", StringComparison.OrdinalIgnoreCase))
        {
            paymentMethod = "whatsapp";
        }

        var options = await payments.GetOptionsAsync(cancellationToken);
        if (paymentMethod == CheckoutCalculator.PixMethod)
        {
            // CA-PAY-05 e RN-PAY-20: recusa antes de criar pedido e reservar estoque.
            if (!options.Pix)
            {
                return Error.Validation("ecommerce.payment_method_invalid", "Forma de pagamento indisponível.");
            }

            if (!System.Net.Mail.MailAddress.TryCreate(cmd.Customer.Email?.Trim(), out _))
            {
                return Error.Validation("ecommerce.email_required", "Informe um e-mail válido para pagar com Pix.");
            }
        }

        if (string.IsNullOrWhiteSpace(cmd.Customer.Name) || string.IsNullOrWhiteSpace(cmd.Customer.Phone))
        {
            return Error.Validation("ecommerce.customer_required", "Informe nome e telefone.");
        }

        var a = cmd.Address;
        if (new[] { a.PostalCode, a.Street, a.Number, a.Neighborhood, a.City, a.State }.Any(string.IsNullOrWhiteSpace))
        {
            return Error.Validation("ecommerce.address_required", "Preencha o endereço de entrega.");
        }

        // 2. Carrinho e valores recalculados no servidor (RN-ECO-01 / CA-ECO-02).
        var cart = await carts.GetBySessionAsync(cmd.StorefrontId, cmd.SessionToken, cancellationToken);
        if (cart is null || cart.Items.Count == 0)
        {
            return Error.Validation("ecommerce.cart_empty", "O carrinho está vazio.");
        }

        var preview = await calculator.CalculateAsync(cart, a.PostalCode, cmd.ShippingRuleId, cmd.CouponCode, paymentMethod, cancellationToken);
        if (preview.IsFailure)
        {
            return preview.Error;
        }

        var p = preview.Value;
        if (p.ShippingMethodName is null)
        {
            return CheckoutCalculator.ShippingUnavailable;
        }

        if (!string.IsNullOrWhiteSpace(cmd.CouponCode) && p.CouponCode is null)
        {
            return Error.Validation("ecommerce.coupon_invalid", p.CouponError ?? "Cupom inválido.");
        }

        // 3. Cliente (encontra pelo telefone/e-mail ou cadastra).
        var customerId = await customers.GetOrCreateCustomerAsync(cmd.Customer.Name, cmd.Customer.Email, cmd.Customer.Phone, cmd.Customer.Document, cancellationToken);
        cart.AttachCustomer(customerId, cmd.Customer.Name, cmd.Customer.Email, cmd.Customer.Phone, cmd.Customer.Document);

        // 4. Pedido em Vendas: preço, promoções e cupom são validados de novo lá (fonte da verdade).
        var orderResult = await sales.CreateOrderAsync(new CreateOrderFromStorefrontRequest(
            "ecommerce",
            customerId,
            cmd.Customer.Name,
            cmd.Customer.Phone,
            cmd.Customer.Email,
            cart.Items.Select(i => new StorefrontOrderLineDraft(i.ItemId, i.VariantId, i.Quantity, null, i.Modifiers.Select(m => new StorefrontModifierChoice(m.GroupId, m.OptionId, m.Quantity)).ToList())).ToList(),
            p.ShippingAmount,
            p.ShippingMethodName,
            a.PostalCode,
            a.Street,
            a.Number,
            a.Complement,
            a.Neighborhood,
            a.City,
            a.State,
            p.CouponCode,
            $"Loja virtual · {(paymentMethod == "pix" ? "Pix" : "WhatsApp")}",
            PaymentDiscount: p.PaymentDiscount > 0 ? new StorefrontPaymentDiscount(options.PixDiscountPercent, "Desconto no Pix") : null), cancellationToken);
        if (orderResult.IsFailure)
        {
            return orderResult.Error;
        }

        var order = orderResult.Value;
        var session = new CheckoutSession(
            tenantId,
            cmd.StorefrontId,
            cart.Id,
            cmd.SessionToken,
            customerId,
            JsonSerializer.Serialize(cmd.Customer),
            JsonSerializer.Serialize(cmd.Address),
            p.ShippingMethodName,
            p.ShippingAmount,
            p.ItemsTotal,
            p.CouponDiscount + p.PaymentDiscount,
            order.Total,
            paymentMethod,
            cmd.IdempotencyKey);
        sessions.Add(session);
        cart.Clear();
        await carts.SaveChangesAsync(cancellationToken);

        // 5a. Finalizar pelo WhatsApp da loja (CA-ECO-06).
        if (paymentMethod == "whatsapp")
        {
            session.LinkOrderAndPayment(order.OrderId, null);
            await sessions.SaveChangesAsync(cancellationToken);
            return new CheckoutResultDto(session.Id, order.OrderId, (int)order.Number, session.Status.ToString(), paymentMethod, order.Total, null, null, WhatsAppLink(cmd.StoreWhatsApp, order, p, cmd));
        }

        // 5b. Pix (CA-ECO-01): cobrança do total do pedido calculado em Vendas.
        var pix = await payments.CreatePixChargeAsync(new CreateStorefrontPixChargeRequest(order.OrderId, order.Total, cmd.Customer.Name, cmd.Customer.Document, cmd.Customer.Email), cancellationToken);
        if (pix.IsSuccess)
        {
            session.LinkOrderAndPayment(order.OrderId, pix.Value.ChargeId, pix.Value.PixCode, pix.Value.PixCode);
            session.SetDeadline(pix.Value.ExpiresAt);
        }
        else
        {
            session.LinkOrderAndPayment(order.OrderId, null);
        }

        await sessions.SaveChangesAsync(cancellationToken);
        return new CheckoutResultDto(session.Id, order.OrderId, (int)order.Number, session.Status.ToString(), paymentMethod, order.Total, session.PixQrCode, session.PixCopyPaste, null);
    }

    private static string? WhatsAppLink(string? storeNumber, StorefrontOrderSummary order, CheckoutPreviewDto p, ProcessCheckoutCommand cmd)
    {
        var digits = new string((storeNumber ?? string.Empty).Where(char.IsDigit).ToArray());
        if (digits.Length < 10)
        {
            return null;
        }

        // Valores no formato brasileiro (R$ 54,90) e uma linha por informação.
        var br = System.Globalization.CultureInfo.GetCultureInfo("pt-BR");
        string Money(decimal v) => v.ToString("N2", br);
        var a = cmd.Address;
        var lines = new List<string>
        {
            $"*Pedido #{order.Number}*",
            $"{cmd.Customer.Name} · {cmd.Customer.Phone}",
            $"Entrega: {a.Street}, {a.Number}{(string.IsNullOrWhiteSpace(a.Complement) ? string.Empty : $" ({a.Complement})")} - {a.Neighborhood}, {a.City}/{a.State} - CEP {a.PostalCode}",
            "---",
        };
        lines.AddRange(p.Lines.Select(l => $"• {l.Quantity.ToString("0.###", br)}x {l.Name}{(l.Options is null ? string.Empty : $" ({l.Options})")} — R$ {Money(l.Total)}"));
        lines.Add("---");
        lines.Add($"Frete ({p.ShippingMethodName}): R$ {Money(p.ShippingAmount)}");
        if (p.CouponDiscount > 0)
        {
            lines.Add($"Cupom {p.CouponCode}: -R$ {Money(p.CouponDiscount)}");
        }

        lines.Add($"*Total: R$ {Money(order.Total)}*");
        return $"https://wa.me/{digits}?text={Uri.EscapeDataString(string.Join("\n", lines))}";
    }
}

/// <summary>Gera o Pix de novo no mesmo pedido: a primeira tentativa falhou ou o código venceu (CA-PAY-28).</summary>
public sealed record RetryCheckoutPaymentCommand(Guid SessionId) : ICommand<CheckoutStatusDto>;

internal sealed class RetryCheckoutPaymentHandler(ICheckoutSessionRepository sessions, IPaymentsStorefrontService payments)
    : ICommandHandler<RetryCheckoutPaymentCommand, CheckoutStatusDto>
{
    public async Task<Result<CheckoutStatusDto>> Handle(RetryCheckoutPaymentCommand cmd, CancellationToken cancellationToken)
    {
        var session = await sessions.GetByIdAsync(cmd.SessionId, cancellationToken);
        if (session is null)
        {
            return Error.NotFound("ecommerce.checkout_not_found", "Pedido não encontrado.");
        }

        var now = DateTimeOffset.UtcNow;
        if (!session.CanRetryPayment(now) || session.OrderId is not { } orderId)
        {
            return Error.Conflict("ecommerce.payment_retry_unavailable", "O prazo deste pedido terminou. Faça o pedido de novo.");
        }

        session.SetDeadline(now.AddMinutes(30));
        await sessions.SaveChangesAsync(cancellationToken);

        var customer = JsonSerializer.Deserialize<CustomerCheckoutInput>(session.CustomerSnapshotJson)!;
        var pix = await payments.CreatePixChargeAsync(new CreateStorefrontPixChargeRequest(orderId, session.TotalAmount, customer.Name, customer.Document, customer.Email), cancellationToken);
        if (pix.IsFailure)
        {
            return pix.Error;
        }

        session.LinkOrderAndPayment(orderId, pix.Value.ChargeId, pix.Value.PixCode, pix.Value.PixCode);
        session.SetDeadline(pix.Value.ExpiresAt);
        await sessions.SaveChangesAsync(cancellationToken);
        return session.ToStatus();
    }
}

public static class CheckoutSessionMapping
{
    public static CheckoutStatusDto ToStatus(this CheckoutSession s) =>
        new(s.Id, s.OrderId, s.Status.ToString(), s.PaymentMethod, s.TotalAmount, s.PixCopyPaste, s.ExpiresAt);
}

/// <summary>Pagamento confirmado pelo PSP: a sessão do checkout conclui e não expira mais (RN-ECO-02).</summary>
internal sealed class CheckoutPaymentConfirmedHandler(ICheckoutSessionRepository sessions) : IIntegrationEventHandler<PaymentConfirmedIntegrationEvent>
{
    public async Task Handle(PaymentConfirmedIntegrationEvent e, CancellationToken cancellationToken)
    {
        var session = await sessions.FindByOrderIdAsync(e.OrderId, cancellationToken);
        if (session is null || session.Status == CheckoutSessionStatus.Completed)
        {
            return;
        }

        session.Complete();
        await sessions.SaveChangesAsync(cancellationToken);
    }
}

// ==========================================
// F4-BE-06: RESERVA DE ESTOQUE COM EXPIRAÇÃO (RN-ECO-02)
// ==========================================

public sealed record ExpireCheckoutSessionsCommand : ICommand<int>;

internal sealed class ExpireCheckoutSessionsHandler(
    ICheckoutSessionRepository sessions,
    IPaymentsStorefrontService payments,
    ISalesStorefrontService sales) : ICommandHandler<ExpireCheckoutSessionsCommand, int>
{
    /// <summary>Folga depois do prazo mostrado ao cliente, para a última confirmação chegar (RN-PAY-14).</summary>
    private static readonly TimeSpan Grace = TimeSpan.FromMinutes(5);

    public async Task<Result<int>> Handle(ExpireCheckoutSessionsCommand cmd, CancellationToken cancellationToken)
    {
        var expiredList = await sessions.ListExpiredAsync(DateTimeOffset.UtcNow - Grace, cancellationToken);
        var count = 0;

        foreach (var session in expiredList)
        {
            if (session.OrderId is { } orderId)
            {
                // Consulta o PSP antes de cancelar (RN-PAY-13): sem resposta, tenta de novo na próxima rodada.
                var paid = await payments.CloseOrderChargesAsync(orderId, cancellationToken);
                if (paid.IsFailure)
                {
                    continue;
                }

                var outcome = UnpaidOrderOutcome.Paid;
                if (!paid.Value)
                {
                    var canceled = await sales.CancelUnpaidOrderAsync(orderId, "Prazo de pagamento encerrado (RN-ECO-02)", cancellationToken);
                    if (canceled.IsFailure || canceled.Value == UnpaidOrderOutcome.AcceptedByStore)
                    {
                        continue;
                    }

                    outcome = canceled.Value;
                }

                if (outcome == UnpaidOrderOutcome.Paid)
                {
                    session.Complete();
                    await sessions.SaveChangesAsync(cancellationToken);
                    continue;
                }
            }

            session.Cancel();
            await sessions.SaveChangesAsync(cancellationToken);
            count++;
        }

        return count;
    }
}

/// <summary>Libera o estoque de pedidos online não pagos, em cada empresa (RN-ECO-02).</summary>
internal sealed class ExpireCheckoutSessionsRoutine(IDispatcher dispatcher) : ITenantRoutine
{
    public string Name => "ecommerce.expire-checkouts";

    public TimeSpan Interval => TimeSpan.FromMinutes(5);

    public async Task RunAsync(CancellationToken cancellationToken) => await dispatcher.Send(new ExpireCheckoutSessionsCommand(), cancellationToken);
}

// ==========================================
// F4-BE-07: AVALIAÇÕES (PRODUCT REVIEWS)
// ==========================================

public sealed record SubmitProductReviewCommand(
    Guid StorefrontId,
    Guid CustomerId,
    string CustomerName,
    Guid ItemId,
    int Rating,
    string? Title,
    string Comment) : ICommand<ProductReviewDto>;

internal sealed class SubmitProductReviewHandler(
    ITenantContext tenant,
    IProductReviewRepository reviews,
    ISalesStorefrontService sales) : ICommandHandler<SubmitProductReviewCommand, ProductReviewDto>
{
    public async Task<Result<ProductReviewDto>> Handle(SubmitProductReviewCommand cmd, CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequireTenantId();

        // CA-ECO-04: Apenas quem comprou pode avaliar
        var hasPurchased = await sales.HasCustomerPurchasedItemAsync(cmd.CustomerId, cmd.ItemId, cancellationToken);
        if (!hasPurchased)
        {
            return Error.Forbidden("ecommerce.reviews.only_purchased_items", "Apenas clientes que compraram o produto podem enviar uma avaliação.");
        }

        var review = new ProductReview(
            tenantId,
            cmd.StorefrontId,
            cmd.ItemId,
            cmd.CustomerId,
            cmd.CustomerName,
            cmd.Rating,
            cmd.Title,
            cmd.Comment);

        reviews.Add(review);
        await reviews.SaveChangesAsync(cancellationToken);

        return EcommerceMapping.ToDto(review);
    }
}

public sealed record ListPublicReviewsQuery(Guid StorefrontId, Guid ItemId) : IQuery<IReadOnlyList<ProductReviewDto>>;

internal sealed class ListPublicReviewsHandler(
    IProductReviewRepository reviews) : IQueryHandler<ListPublicReviewsQuery, IReadOnlyList<ProductReviewDto>>
{
    public async Task<Result<IReadOnlyList<ProductReviewDto>>> Handle(ListPublicReviewsQuery q, CancellationToken cancellationToken)
    {
        var list = await reviews.ListByItemAsync(q.StorefrontId, q.ItemId, onlyApproved: true, cancellationToken);
        return Result.Success<IReadOnlyList<ProductReviewDto>>(list.Select(EcommerceMapping.ToDto).ToList());
    }
}

public sealed record ListAdminReviewsQuery(Guid StorefrontId, ReviewStatus? Status = null) : IQuery<IReadOnlyList<ProductReviewDto>>;

internal sealed class ListAdminReviewsHandler(
    IProductReviewRepository reviews) : IQueryHandler<ListAdminReviewsQuery, IReadOnlyList<ProductReviewDto>>
{
    public async Task<Result<IReadOnlyList<ProductReviewDto>>> Handle(ListAdminReviewsQuery q, CancellationToken cancellationToken)
    {
        var list = await reviews.ListAllAsync(q.StorefrontId, q.Status, cancellationToken);
        return Result.Success<IReadOnlyList<ProductReviewDto>>(list.Select(EcommerceMapping.ToDto).ToList());
    }
}

public sealed record ApproveProductReviewCommand(Guid Id, string? Notes = null) : ICommand<ProductReviewDto>;

internal sealed class ApproveProductReviewHandler(
    ICurrentUser user,
    IProductReviewRepository reviews) : ICommandHandler<ApproveProductReviewCommand, ProductReviewDto>
{
    public async Task<Result<ProductReviewDto>> Handle(ApproveProductReviewCommand cmd, CancellationToken cancellationToken)
    {
        var review = await reviews.GetByIdAsync(cmd.Id, cancellationToken);
        if (review is null)
        {
            return Error.NotFound("ecommerce.review_not_found", "Avaliação não encontrada.");
        }

        review.Approve(user.UserId ?? Guid.Empty, cmd.Notes);
        await reviews.SaveChangesAsync(cancellationToken);

        return EcommerceMapping.ToDto(review);
    }
}

public sealed record RejectProductReviewCommand(Guid Id, string? Notes = null) : ICommand<ProductReviewDto>;

internal sealed class RejectProductReviewHandler(
    ICurrentUser user,
    IProductReviewRepository reviews) : ICommandHandler<RejectProductReviewCommand, ProductReviewDto>
{
    public async Task<Result<ProductReviewDto>> Handle(RejectProductReviewCommand cmd, CancellationToken cancellationToken)
    {
        var review = await reviews.GetByIdAsync(cmd.Id, cancellationToken);
        if (review is null)
        {
            return Error.NotFound("ecommerce.review_not_found", "Avaliação não encontrada.");
        }

        review.Reject(user.UserId ?? Guid.Empty, cmd.Notes);
        await reviews.SaveChangesAsync(cancellationToken);

        return EcommerceMapping.ToDto(review);
    }
}

// ==========================================
// F4-BE-07: FAVORITOS (WISHLIST)
// ==========================================

public sealed record AddWishlistItemCommand(Guid StorefrontId, Guid CustomerId, Guid ItemId) : ICommand<WishlistItemDto>;

internal sealed class AddWishlistItemHandler(
    ITenantContext tenant,
    IWishlistRepository wishlist) : ICommandHandler<AddWishlistItemCommand, WishlistItemDto>
{
    public async Task<Result<WishlistItemDto>> Handle(AddWishlistItemCommand cmd, CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequireTenantId();
        var existing = await wishlist.FindAsync(cmd.StorefrontId, cmd.CustomerId, cmd.ItemId, cancellationToken);
        if (existing is not null)
        {
            return EcommerceMapping.ToDto(existing);
        }

        var entry = new Wishlist(tenantId, cmd.StorefrontId, cmd.CustomerId, cmd.ItemId);
        wishlist.Add(entry);
        await wishlist.SaveChangesAsync(cancellationToken);

        return EcommerceMapping.ToDto(entry);
    }
}

public sealed record RemoveWishlistItemCommand(Guid StorefrontId, Guid CustomerId, Guid ItemId) : ICommand<bool>;

internal sealed class RemoveWishlistItemHandler(
    IWishlistRepository wishlist) : ICommandHandler<RemoveWishlistItemCommand, bool>
{
    public async Task<Result<bool>> Handle(RemoveWishlistItemCommand cmd, CancellationToken cancellationToken)
    {
        var existing = await wishlist.FindAsync(cmd.StorefrontId, cmd.CustomerId, cmd.ItemId, cancellationToken);
        if (existing is not null)
        {
            wishlist.Remove(existing);
            await wishlist.SaveChangesAsync(cancellationToken);
        }

        return true;
    }
}

public sealed record ListWishlistQuery(Guid StorefrontId, Guid CustomerId) : IQuery<IReadOnlyList<WishlistItemDto>>;

internal sealed class ListWishlistHandler(
    IWishlistRepository wishlist) : IQueryHandler<ListWishlistQuery, IReadOnlyList<WishlistItemDto>>
{
    public async Task<Result<IReadOnlyList<WishlistItemDto>>> Handle(ListWishlistQuery q, CancellationToken cancellationToken)
    {
        var items = await wishlist.ListByCustomerAsync(q.StorefrontId, q.CustomerId, cancellationToken);
        return Result.Success<IReadOnlyList<WishlistItemDto>>(items.Select(EcommerceMapping.ToDto).ToList());
    }
}

// ==========================================
// F4-BE-07: AVISE-ME QUANDO VOLTAR AO ESTOQUE
// ==========================================

public sealed record SubscribeBackInStockCommand(
    Guid StorefrontId,
    Guid ItemId,
    Guid? VariantId,
    string? Email,
    string? Phone) : ICommand<BackInStockDto>;

internal sealed class SubscribeBackInStockHandler(
    ITenantContext tenant,
    IBackInStockSubscriptionRepository subscriptions) : ICommandHandler<SubscribeBackInStockCommand, BackInStockDto>
{
    public async Task<Result<BackInStockDto>> Handle(SubscribeBackInStockCommand cmd, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(cmd.Email) && string.IsNullOrWhiteSpace(cmd.Phone))
        {
            return Error.Validation("ecommerce.back_in_stock.contact_required", "Informe seu e-mail ou telefone para ser avisado.");
        }

        var tenantId = tenant.RequireTenantId();
        var sub = new BackInStockSubscription(tenantId, cmd.StorefrontId, cmd.ItemId, cmd.VariantId, cmd.Email, cmd.Phone);
        subscriptions.Add(sub);
        await subscriptions.SaveChangesAsync(cancellationToken);

        return EcommerceMapping.ToDto(sub);
    }
}

// ==========================================
// F4-BE-08: CARRINHO ABANDONADO (1h / 24h)
// ==========================================

public sealed record ProcessAbandonedCartsCommand(Guid StorefrontId) : ICommand<int>;

internal sealed class ProcessAbandonedCartsHandler(
    ITenantContext tenant,
    ICartRepository carts,
    IAbandonedCartNotificationRepository notifications,
    INotificationsService notifService) : ICommandHandler<ProcessAbandonedCartsCommand, int>
{
    public async Task<Result<int>> Handle(ProcessAbandonedCartsCommand cmd, CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequireTenantId();
        var now = DateTimeOffset.UtcNow;
        var threshold1h = now.AddHours(-1);
        var threshold24h = now.AddHours(-24);

        var candidateCarts = await carts.ListAbandonedAsync(cmd.StorefrontId, threshold1h, cancellationToken);
        var sentCount = 0;

        foreach (var cart in candidateCarts)
        {
            if (cart.Items.Count == 0) continue;
            var recipient = cart.CustomerEmail ?? cart.CustomerPhone;
            if (string.IsNullOrWhiteSpace(recipient)) continue;
            var channel = !string.IsNullOrWhiteSpace(cart.CustomerEmail) ? "email" : "whatsapp";

            // Se faz mais de 24h: checar estágio "24h"
            if (cart.UpdatedAt <= threshold24h)
            {
                var notified24h = await notifications.HasBeenNotifiedAsync(cmd.StorefrontId, cart.Id, "24h", cancellationToken);
                if (!notified24h)
                {
                    await notifService.EnqueueAsync(new SendNotificationRequest(
                        channel,
                        recipient,
                        "Você ainda pode garantir seus produtos!",
                        $"Olá! Seus produtos ainda estão reservados. Finalize sua compra agora: https://loja.exemplo.com/carrinho?token={cart.SessionToken}",
                        "cart_recovery_24h",
                        cart.Id), cancellationToken);

                    notifications.Add(new AbandonedCartNotification(tenantId, cmd.StorefrontId, cart.Id, channel, recipient, "24h"));
                    sentCount++;
                }
            }
            else
            {
                // Estágio "1h"
                var notified1h = await notifications.HasBeenNotifiedAsync(cmd.StorefrontId, cart.Id, "1h", cancellationToken);
                if (!notified1h)
                {
                    await notifService.EnqueueAsync(new SendNotificationRequest(
                        channel,
                        recipient,
                        "Esqueceu algo no seu carrinho?",
                        $"Olá! Notamos que você deixou itens no carrinho. Use o cupom VOLTEI10 para finalizar sua compra: https://loja.exemplo.com/carrinho?token={cart.SessionToken}",
                        "cart_recovery_1h",
                        cart.Id), cancellationToken);

                    notifications.Add(new AbandonedCartNotification(tenantId, cmd.StorefrontId, cart.Id, channel, recipient, "1h"));
                    sentCount++;
                }
            }
        }

        if (sentCount > 0)
        {
            await notifications.SaveChangesAsync(cancellationToken);
        }

        return sentCount;
    }
}

public sealed record ListAbandonedCartsQuery(Guid StorefrontId) : IQuery<IReadOnlyList<AbandonedCartDto>>;

internal sealed class ListAbandonedCartsHandler(
    ICartRepository carts,
    IAbandonedCartNotificationRepository notifications) : IQueryHandler<ListAbandonedCartsQuery, IReadOnlyList<AbandonedCartDto>>
{
    public async Task<Result<IReadOnlyList<AbandonedCartDto>>> Handle(ListAbandonedCartsQuery q, CancellationToken cancellationToken)
    {
        var threshold1h = DateTimeOffset.UtcNow.AddHours(-1);
        var abandoned = await carts.ListAbandonedAsync(q.StorefrontId, threshold1h, cancellationToken);
        var dtos = new List<AbandonedCartDto>();

        foreach (var c in abandoned)
        {
            var notif1h = await notifications.HasBeenNotifiedAsync(q.StorefrontId, c.Id, "1h", cancellationToken);
            var notif24h = await notifications.HasBeenNotifiedAsync(q.StorefrontId, c.Id, "24h", cancellationToken);
            dtos.Add(EcommerceMapping.ToAbandonedCartDto(c, notif1h, notif24h));
        }

        return dtos;
    }
}

// ==========================================
// F4-BE-09: SITEMAP, ROBOTS E FEEDS DE CATÁLOGO
// ==========================================

public sealed record GenerateSitemapQuery(Guid StorefrontId, string Host) : IQuery<string>;

internal sealed class GenerateSitemapHandler : IQueryHandler<GenerateSitemapQuery, string>
{
    public Task<Result<string>> Handle(GenerateSitemapQuery q, CancellationToken cancellationToken)
    {
        var baseUrl = $"https://{q.Host}";
        var sb = new StringBuilder();
        sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
        sb.AppendLine("<urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\">");
        sb.AppendLine($"  <url><loc>{baseUrl}/</loc><changefreq>daily</changefreq><priority>1.0</priority></url>");
        sb.AppendLine($"  <url><loc>{baseUrl}/produtos</loc><changefreq>daily</changefreq><priority>0.8</priority></url>");
        sb.AppendLine($"  <url><loc>{baseUrl}/contato</loc><changefreq>monthly</changefreq><priority>0.5</priority></url>");
        sb.AppendLine("</urlset>");

        return Task.FromResult(Result.Success(sb.ToString()));
    }
}

public sealed record GenerateRobotsTxtQuery(string Host) : IQuery<string>;

internal sealed class GenerateRobotsTxtHandler : IQueryHandler<GenerateRobotsTxtQuery, string>
{
    public Task<Result<string>> Handle(GenerateRobotsTxtQuery q, CancellationToken cancellationToken)
    {
        var sb = new StringBuilder();
        sb.AppendLine("User-agent: *");
        sb.AppendLine("Allow: /");
        sb.AppendLine("Disallow: /cart");
        sb.AppendLine("Disallow: /checkout");
        sb.AppendLine("Disallow: /account");
        sb.AppendLine($"Sitemap: https://{q.Host}/sitemap.xml");

        return Task.FromResult(Result.Success(sb.ToString()));
    }
}

// ==========================================
// F4-BE-10: MODO VITRINE & LEADS
// ==========================================

public sealed record SubmitShowcaseLeadCommand(
    Guid StorefrontId,
    Guid? ItemId,
    string Name,
    string? Email,
    string? Phone,
    string? Message) : ICommand<ShowcaseLeadDto>;

internal sealed class SubmitShowcaseLeadHandler(
    ITenantContext tenant,
    IShowcaseLeadRepository leads) : ICommandHandler<SubmitShowcaseLeadCommand, ShowcaseLeadDto>
{
    public async Task<Result<ShowcaseLeadDto>> Handle(SubmitShowcaseLeadCommand cmd, CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequireTenantId();
        if (string.IsNullOrWhiteSpace(cmd.Name))
        {
            return Error.Validation("ecommerce.leads.name_required", "Informe o seu nome para contato.");
        }

        if (string.IsNullOrWhiteSpace(cmd.Email) && string.IsNullOrWhiteSpace(cmd.Phone))
        {
            return Error.Validation("ecommerce.leads.contact_required", "Informe seu e-mail ou WhatsApp para retorno.");
        }

        var lead = new ShowcaseLead(
            tenantId,
            cmd.StorefrontId,
            cmd.ItemId,
            cmd.Name,
            cmd.Email,
            cmd.Phone,
            cmd.Message);

        leads.Add(lead);
        await leads.SaveChangesAsync(cancellationToken);

        return EcommerceMapping.ToDto(lead);
    }
}

public sealed record ListShowcaseLeadsQuery(Guid StorefrontId) : IQuery<IReadOnlyList<ShowcaseLeadDto>>;

internal sealed class ListShowcaseLeadsHandler(
    IShowcaseLeadRepository leads) : IQueryHandler<ListShowcaseLeadsQuery, IReadOnlyList<ShowcaseLeadDto>>
{
    public async Task<Result<IReadOnlyList<ShowcaseLeadDto>>> Handle(ListShowcaseLeadsQuery q, CancellationToken cancellationToken)
    {
        var list = await leads.ListAllAsync(q.StorefrontId, cancellationToken);
        return Result.Success<IReadOnlyList<ShowcaseLeadDto>>(list.Select(EcommerceMapping.ToDto).ToList());
    }
}

public sealed record UpdateShowcaseLeadStatusCommand(Guid Id, string Status) : ICommand<ShowcaseLeadDto>;

internal sealed class UpdateShowcaseLeadStatusHandler(
    IShowcaseLeadRepository leads) : ICommandHandler<UpdateShowcaseLeadStatusCommand, ShowcaseLeadDto>
{
    /// <summary>Funil do lead da vitrine: novo → contatado → convertido ou descartado.</summary>
    public static readonly string[] LeadStatuses = ["New", "Contacted", "Converted", "Discarded"];

    public async Task<Result<ShowcaseLeadDto>> Handle(UpdateShowcaseLeadStatusCommand cmd, CancellationToken cancellationToken)
    {
        var lead = await leads.GetByIdAsync(cmd.Id, cancellationToken);
        if (lead is null)
        {
            return Error.NotFound("ecommerce.lead_not_found", "Lead não encontrado.");
        }

        var status = LeadStatuses.FirstOrDefault(s => string.Equals(s, cmd.Status?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (status is null)
        {
            return Error.Validation("ecommerce.lead_status_invalid", "Situação do lead inválida.");
        }

        lead.UpdateStatus(status);
        await leads.SaveChangesAsync(cancellationToken);

        return EcommerceMapping.ToDto(lead);
    }
}
