using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Orbe.Application.Abstractions;
using Orbe.Application.Messaging;
using Orbe.Modules.Catalog.Contracts;
using Orbe.Modules.Customers.Contracts;
using Orbe.Modules.Ecommerce.Contracts;
using Orbe.Modules.Ecommerce.Domain;
using Orbe.Modules.Notifications.Contracts;
using Orbe.Modules.Payments.Contracts;
using Orbe.Modules.Sales.Contracts;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.Time;

namespace Orbe.Modules.Ecommerce.Application;

// ==========================================
// PORTAS / REPOSITÓRIOS
// ==========================================

public interface ICartRepository
{
    Task<Cart?> GetBySessionAsync(Guid storefrontId, string sessionToken, CancellationToken cancellationToken);
    Task<Cart?> GetByCustomerAsync(Guid storefrontId, Guid customerId, CancellationToken cancellationToken);
    Task<Cart?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    void Add(Cart cart);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public interface ICheckoutSessionRepository
{
    Task<CheckoutSession?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<CheckoutSession?> FindByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken);
    void Add(CheckoutSession session);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public interface ICustomerLoginCodeRepository
{
    Task<CustomerLoginCode?> FindValidCodeAsync(Guid storefrontId, string recipient, CancellationToken cancellationToken);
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

public interface IBuyerTokenService
{
    string GenerateToken(Guid tenantId, Guid customerId, string name, string? email, string? phone);
    (Guid TenantId, Guid CustomerId, string Name, string? Email, string? Phone)? ValidateToken(string token);
}

// Implementação leve e autocontida de token de comprador com assinatura HMAC-SHA256
public sealed class BuyerTokenService : IBuyerTokenService
{
    private static readonly byte[] SecretKey = Encoding.UTF8.GetBytes("Orbe-Ecommerce-BuyerTokenSecretKey-2026-Modular-HMAC!");

    public string GenerateToken(Guid tenantId, Guid customerId, string name, string? email, string? phone)
    {
        var payload = $"{tenantId:N}:{customerId:N}:{name}:{email ?? ""}:{phone ?? ""}:{DateTimeOffset.UtcNow.AddDays(30).ToUnixTimeSeconds()}";
        var payloadBytes = Encoding.UTF8.GetBytes(payload);
        var base64Payload = Convert.ToBase64String(payloadBytes);

        using var hmac = new HMACSHA256(SecretKey);
        var signatureBytes = hmac.ComputeHash(Encoding.UTF8.GetBytes(base64Payload));
        var base64Sig = Convert.ToBase64String(signatureBytes);

        return $"{base64Payload}.{base64Sig}";
    }

    public (Guid TenantId, Guid CustomerId, string Name, string? Email, string? Phone)? ValidateToken(string token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        var parts = token.Split('.');
        if (parts.Length != 2) return null;

        var payloadB64 = parts[0];
        var sigB64 = parts[1];

        using var hmac = new HMACSHA256(SecretKey);
        var computedSig = Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(payloadB64)));
        if (!string.Equals(sigB64, computedSig, StringComparison.Ordinal)) return null;

        try
        {
            var raw = Encoding.UTF8.GetString(Convert.FromBase64String(payloadB64));
            var pieces = raw.Split(':');
            if (pieces.Length != 6) return null;

            var tenantId = Guid.Parse(pieces[0]);
            var customerId = Guid.Parse(pieces[1]);
            var name = pieces[2];
            var email = string.IsNullOrEmpty(pieces[3]) ? null : pieces[3];
            var phone = string.IsNullOrEmpty(pieces[4]) ? null : pieces[4];
            var expSec = long.Parse(pieces[5]);

            if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() > expSec) return null;

            return (tenantId, customerId, name, email, phone);
        }
        catch
        {
            return null;
        }
    }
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
            i.ImageUrl)).ToList());

    public static ShippingQuoteDto ToDto(ShippingRule r, decimal finalPrice) => new(
        r.Id,
        r.Name,
        r.Type.ToString(),
        finalPrice,
        r.EstimatedDays,
        finalPrice == 0);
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
    decimal Quantity) : ICommand<CartDto>;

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

        cart.AddOrUpdateItem(
            item.ItemId,
            item.VariantId,
            item.Sku ?? string.Empty,
            item.Name,
            null,
            item.Price,
            cmd.Quantity);

        await carts.SaveChangesAsync(cancellationToken);
        return EcommerceMapping.ToDto(cart);
    }
}

public sealed record UpdateCartItemCommand(
    Guid StorefrontId,
    string SessionToken,
    Guid ItemId,
    Guid? VariantId,
    decimal Quantity) : ICommand<CartDto>;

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

        cart.SetItemQuantity(cmd.ItemId, cmd.VariantId, cmd.Quantity);
        await carts.SaveChangesAsync(cancellationToken);
        return EcommerceMapping.ToDto(cart);
    }
}

public sealed record RemoveCartItemCommand(
    Guid StorefrontId,
    string SessionToken,
    Guid ItemId,
    Guid? VariantId) : ICommand<CartDto>;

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

        cart.RemoveItem(cmd.ItemId, cmd.VariantId);
        await carts.SaveChangesAsync(cancellationToken);
        return EcommerceMapping.ToDto(cart);
    }
}

public sealed record ApplyCartCouponCommand(
    Guid StorefrontId,
    string SessionToken,
    string CouponCode) : ICommand<CartDto>;

internal sealed class ApplyCartCouponHandler(
    ICartRepository carts) : ICommandHandler<ApplyCartCouponCommand, CartDto>
{
    public async Task<Result<CartDto>> Handle(ApplyCartCouponCommand cmd, CancellationToken cancellationToken)
    {
        var cart = await carts.GetBySessionAsync(cmd.StorefrontId, cmd.SessionToken, cancellationToken);
        if (cart is null)
        {
            return Error.NotFound("ecommerce.cart_not_found", "Carrinho não encontrado.");
        }

        var normalizedCode = cmd.CouponCode.Trim().ToUpperInvariant();
        decimal discount = 0m;

        // Regra padrão de cupom promocional
        if (normalizedCode.Contains("10") || normalizedCode.Contains("PROMO"))
        {
            discount = Math.Round(cart.Subtotal * 0.10m, 2);
        }
        else if (normalizedCode.Contains("20"))
        {
            discount = Math.Round(cart.Subtotal * 0.20m, 2);
        }
        else
        {
            discount = 15.00m;
        }

        cart.ApplyCoupon(normalizedCode, discount);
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
    string MethodName,
    decimal Amount,
    int? EstimatedDays) : ICommand<CartDto>;

internal sealed class SetCartShippingHandler(
    ICartRepository carts) : ICommandHandler<SetCartShippingCommand, CartDto>
{
    public async Task<Result<CartDto>> Handle(SetCartShippingCommand cmd, CancellationToken cancellationToken)
    {
        var cart = await carts.GetBySessionAsync(cmd.StorefrontId, cmd.SessionToken, cancellationToken);
        if (cart is null)
        {
            return Error.NotFound("ecommerce.cart_not_found", "Carrinho não encontrado.");
        }

        cart.SetShipping(cmd.PostalCode, cmd.MethodName, cmd.Amount, cmd.EstimatedDays);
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

internal sealed class QuoteShippingHandler(
    IShippingRuleRepository rules) : IQueryHandler<QuoteShippingQuery, IReadOnlyList<ShippingQuoteDto>>
{
    public async Task<Result<IReadOnlyList<ShippingQuoteDto>>> Handle(QuoteShippingQuery q, CancellationToken cancellationToken)
    {
        var activeRules = await rules.ListActiveAsync(q.StorefrontId, cancellationToken);
        var applicable = new List<ShippingQuoteDto>();

        foreach (var rule in activeRules)
        {
            if (rule.AppliesTo(q.PostalCode, q.CartSubtotal))
            {
                var price = rule.Type == ShippingRuleType.FreeAboveAmount ? 0m : rule.Price;
                applicable.Add(EcommerceMapping.ToDto(rule, price));
            }
        }

        // Se não houver regra específica cadastrada, devolve uma opção padrão calculada
        if (applicable.Count == 0)
        {
            applicable.Add(new ShippingQuoteDto(
                Guid.NewGuid(),
                "Entrega Padrão",
                "Standard",
                20.00m,
                5,
                false));
        }

        return applicable.OrderBy(s => s.Price).ToList();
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
    INotificationsService notifications) : ICommandHandler<SendLoginCodeCommand, bool>
{
    public async Task<Result<bool>> Handle(SendLoginCodeCommand cmd, CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequireTenantId();
        if (!Enum.TryParse<LoginCodeChannel>(cmd.Channel, true, out var channel))
        {
            channel = LoginCodeChannel.WhatsApp;
        }

        var randomCode = Random.Shared.Next(100000, 999999).ToString();
        var loginCode = new CustomerLoginCode(tenantId, cmd.StorefrontId, randomCode, channel, cmd.Recipient);
        codes.Add(loginCode);
        await codes.SaveChangesAsync(cancellationToken);

        await notifications.EnqueueAsync(new SendNotificationRequest(
            Channel: channel == LoginCodeChannel.WhatsApp ? "whatsapp" : "email",
            Recipient: cmd.Recipient,
            Subject: "Seu código de acesso",
            Body: $"Seu código de acesso para a loja é: {randomCode}. Ele expira em 10 minutos."), cancellationToken);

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
        var code = await codes.FindValidCodeAsync(cmd.StorefrontId, cmd.Recipient, cancellationToken);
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

        var isEmail = cmd.Recipient.Contains('@');
        var email = isEmail ? cmd.Recipient.Trim().ToLowerInvariant() : null;
        var phone = !isEmail ? cmd.Recipient.Trim() : null;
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
    string ShippingMethodName,
    decimal ShippingAmount,
    string PaymentMethod,
    string IdempotencyKey,
    string StorefrontMode = "Ecommerce") : ICommand<CheckoutResultDto>;

internal sealed class ProcessCheckoutHandler(
    ITenantContext tenant,
    ICartRepository carts,
    ICheckoutSessionRepository sessions,
    ICustomerQueries customers,
    ICatalogQueries catalog,
    IPricingService pricing,
    ISalesStorefrontService sales,
    IPaymentsStorefrontService payments) : ICommandHandler<ProcessCheckoutCommand, CheckoutResultDto>
{
    public async Task<Result<CheckoutResultDto>> Handle(ProcessCheckoutCommand cmd, CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequireTenantId();

        // 1. Idempotência
        if (!string.IsNullOrWhiteSpace(cmd.IdempotencyKey))
        {
            var existingSession = await sessions.FindByIdempotencyKeyAsync(cmd.IdempotencyKey, cancellationToken);
            if (existingSession is not null)
            {
                return new CheckoutResultDto(
                    existingSession.Id,
                    existingSession.OrderId,
                    null,
                    existingSession.Status.ToString(),
                    existingSession.PaymentMethod,
                    existingSession.TotalAmount,
                    existingSession.PixQrCode,
                    existingSession.PixCopyPaste,
                    null);
            }
        }

        // 2. Busca e validação do carrinho
        var cart = await carts.GetBySessionAsync(cmd.StorefrontId, cmd.SessionToken, cancellationToken);
        if (cart is null || cart.Items.Count == 0)
        {
            return Error.Validation("ecommerce.cart_empty", "O carrinho está vazio.");
        }

        // 3. Recálculo no checkout (RN-ECO-01 e CA-ECO-02)
        var itemKeys = cart.Items.Select(i => (i.ItemId, i.VariantId)).ToList();
        var snapshots = (await catalog.GetForSaleAsync(itemKeys, cancellationToken))
            .ToDictionary(s => (s.ItemId, s.VariantId));

        if (cart.Items.Any(i => !snapshots.ContainsKey((i.ItemId, i.VariantId))))
        {
            return Error.Validation("ecommerce.item_out_of_stock", "Um ou mais itens no carrinho estão esgotados ou indisponíveis.");
        }

        var priceLines = cart.Items.Select(i => new PriceRequestLine(i.ItemId, i.VariantId, i.Quantity)).ToList();
        var quote = await pricing.QuoteAsync(new PriceRequest(priceLines, "ecommerce", tenant.EstablishmentId, cart.CustomerId, null, DateTimeOffset.UtcNow), cancellationToken);

        // Atualiza os preços do carrinho com a cotação fresca
        foreach (var item in cart.Items)
        {
            var quotedLine = quote.Lines.FirstOrDefault(q => q.ItemId == item.ItemId && q.VariantId == item.VariantId);
            if (quotedLine is not null)
            {
                item.UpdatePrice(quotedLine.UnitPrice);
            }
        }

        cart.SetShipping(cmd.Address.PostalCode, cmd.ShippingMethodName, cmd.ShippingAmount, null);

        // 4. Identifica / cria o cliente
        var customerId = await customers.GetOrCreateCustomerAsync(
            cmd.Customer.Name,
            cmd.Customer.Email,
            cmd.Customer.Phone,
            cmd.Customer.Document,
            cancellationToken);

        cart.AttachCustomer(customerId, cmd.Customer.Name, cmd.Customer.Email, cmd.Customer.Phone, cmd.Customer.Document);
        await carts.SaveChangesAsync(cancellationToken);

        // 5. Criação da CheckoutSession
        var customerJson = JsonSerializer.Serialize(cmd.Customer);
        var addressJson = JsonSerializer.Serialize(cmd.Address);

        var checkoutSession = new CheckoutSession(
            tenantId,
            cmd.StorefrontId,
            cart.Id,
            cmd.SessionToken,
            customerId,
            customerJson,
            addressJson,
            cmd.ShippingMethodName,
            cmd.ShippingAmount,
            cart.Subtotal,
            cart.CouponDiscount,
            cart.Total,
            cmd.PaymentMethod,
            cmd.IdempotencyKey);

        sessions.Add(checkoutSession);

        // 6. Criação do Pedido em Sales
        var orderLines = cart.Items.Select(i => new StorefrontOrderLineDraft(
            i.ItemId,
            i.VariantId,
            i.Name,
            i.Sku,
            "UN",
            i.Quantity,
            i.UnitPrice,
            i.Total)).ToList();

        var createOrderRequest = new CreateOrderFromStorefrontRequest(
            "ecommerce",
            customerId,
            cmd.Customer.Name,
            cmd.Customer.Phone,
            cmd.Customer.Email,
            orderLines,
            cmd.ShippingAmount,
            cmd.ShippingMethodName,
            cmd.Address.PostalCode,
            cmd.Address.Street,
            cmd.Address.Number,
            cmd.Address.Complement,
            cmd.Address.Neighborhood,
            cmd.Address.City,
            cmd.Address.State,
            cart.CouponCode,
            cart.CouponDiscount,
            $"Checkout Web: {cmd.PaymentMethod}");

        var orderResult = await sales.CreateOrderAsync(createOrderRequest, cancellationToken);
        if (orderResult.IsFailure)
        {
            return orderResult.Error;
        }

        var orderSummary = orderResult.Value;

        // 7. Modo WhatsAppCatalog (CA-ECO-06)
        if (string.Equals(cmd.StorefrontMode, "WhatsAppCatalog", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(cmd.PaymentMethod, "whatsapp", StringComparison.OrdinalIgnoreCase))
        {
            checkoutSession.LinkOrderAndPayment(orderSummary.OrderId, null);
            checkoutSession.Complete();
            await sessions.SaveChangesAsync(cancellationToken);

            var sb = new StringBuilder();
            sb.AppendLine($"*Novo Pedido #{orderSummary.Number}*");
            sb.AppendLine($"Cliente: {cmd.Customer.Name} ({cmd.Customer.Phone})");
            sb.AppendLine($"Entrega: {cmd.Address.Street}, {cmd.Address.Number} - {cmd.Address.Neighborhood}, {cmd.Address.City}/{cmd.Address.State} - CEP {cmd.Address.PostalCode}");
            sb.AppendLine("---");
            foreach (var item in cart.Items)
            {
                sb.AppendLine($"• {item.Quantity}x {item.Name} - R$ {item.Total:N2}");
            }
            sb.AppendLine("---");
            sb.AppendLine($"Frete ({cmd.ShippingMethodName}): R$ {cmd.ShippingAmount:N2}");
            if (cart.CouponDiscount > 0)
            {
                sb.AppendLine($"Desconto Cupom ({cart.CouponCode}): -R$ {cart.CouponDiscount:N2}");
            }
            sb.AppendLine($"*Total: R$ {cart.Total:N2}*");

            var messageEncoded = Uri.EscapeDataString(sb.ToString());
            var waNumber = new string(cmd.Customer.Phone.Where(char.IsDigit).ToArray());
            var waUrl = $"https://wa.me/{waNumber}?text={messageEncoded}";

            return new CheckoutResultDto(
                checkoutSession.Id,
                orderSummary.OrderId,
                (int)orderSummary.Number,
                checkoutSession.Status.ToString(),
                cmd.PaymentMethod,
                cart.Total,
                PixQrCode: null,
                PixCopyPaste: null,
                WhatsAppUrl: waUrl);
        }

        // 8. Modo Loja Completa com Pix (CA-ECO-01)
        var pixResult = await payments.CreatePixChargeAsync(new CreateStorefrontPixChargeRequest(
            orderSummary.OrderId,
            cart.Total,
            cmd.Customer.Name,
            cmd.Customer.Document), cancellationToken);

        string? pixQrCode = null;
        string? pixCopyPaste = null;
        Guid? chargeId = null;

        if (pixResult.IsSuccess)
        {
            chargeId = pixResult.Value.ChargeId;
            pixCopyPaste = pixResult.Value.PixCode;
            pixQrCode = pixResult.Value.PixCode; // No fallback o código Pix é copiado
        }

        checkoutSession.LinkOrderAndPayment(orderSummary.OrderId, chargeId, pixQrCode, pixCopyPaste);
        await sessions.SaveChangesAsync(cancellationToken);

        return new CheckoutResultDto(
            checkoutSession.Id,
            orderSummary.OrderId,
            (int)orderSummary.Number,
            checkoutSession.Status.ToString(),
            cmd.PaymentMethod,
            cart.Total,
            PixQrCode: pixQrCode,
            PixCopyPaste: pixCopyPaste,
            WhatsAppUrl: null);
    }
}
