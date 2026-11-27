using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Orbe.Application;
using Orbe.Application.Abstractions;
using Orbe.Application.Messaging;
using Orbe.Infrastructure;
using Orbe.Infrastructure.Persistence;
using Orbe.Modules.Ecommerce.Application;
using Orbe.Modules.Ecommerce.Contracts;
using Orbe.Modules.Ecommerce.Domain;
using Orbe.Web.Auth;
using Orbe.Web.Http;
using Orbe.Web.Modules;

namespace Orbe.Modules.Ecommerce.Infrastructure;

public static class EcommerceModuleInfo
{
    public const string Code = "ecommerce";
    public const string Schema = "ecommerce";
    public const string Name = "E-commerce & Checkout";
}

public sealed class EcommerceDbContext(DbContextOptions<EcommerceDbContext> options, IServiceProvider services)
    : ModuleDbContext(options, services)
{
    public override string Schema => EcommerceModuleInfo.Schema;

    public DbSet<Cart> Carts => Set<Cart>();
    public DbSet<CartItem> CartItems => Set<CartItem>();
    public DbSet<CheckoutSession> CheckoutSessions => Set<CheckoutSession>();
    public DbSet<CustomerLoginCode> CustomerLoginCodes => Set<CustomerLoginCode>();
    public DbSet<ShippingRule> ShippingRules => Set<ShippingRule>();
}

internal sealed class CartConfiguration : IEntityTypeConfiguration<Cart>
{
    public void Configure(EntityTypeBuilder<Cart> b)
    {
        b.ToTable("carts");
        b.HasKey(x => x.Id);
        b.Property(x => x.StorefrontId).IsRequired();
        b.Property(x => x.SessionToken).HasMaxLength(100).IsRequired();
        b.Property(x => x.CustomerName).HasMaxLength(150);
        b.Property(x => x.CustomerEmail).HasMaxLength(200);
        b.Property(x => x.CustomerPhone).HasMaxLength(30);
        b.Property(x => x.CustomerDocument).HasMaxLength(30);
        b.Property(x => x.CouponCode).HasMaxLength(50);
        b.Property(x => x.CouponDiscount).HasPrecision(18, 2);
        b.Property(x => x.ShippingPostalCode).HasMaxLength(20);
        b.Property(x => x.ShippingMethodName).HasMaxLength(100);
        b.Property(x => x.ShippingAmount).HasPrecision(18, 2);

        b.HasIndex(x => new { x.StorefrontId, x.SessionToken });
        b.HasIndex(x => new { x.StorefrontId, x.CustomerId });

        b.HasMany(x => x.Items)
            .WithOne()
            .HasForeignKey(x => x.CartId)
            .OnDelete(DeleteBehavior.Cascade);

        b.Navigation(x => x.Items)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class CartItemConfiguration : IEntityTypeConfiguration<CartItem>
{
    public void Configure(EntityTypeBuilder<CartItem> b)
    {
        b.ToTable("cart_items");
        b.HasKey(x => x.Id);
        b.Property(x => x.CartId).IsRequired();
        b.Property(x => x.ItemId).IsRequired();
        b.Property(x => x.Sku).HasMaxLength(80).IsRequired();
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.VariantName).HasMaxLength(150);
        b.Property(x => x.UnitPrice).HasPrecision(18, 2).IsRequired();
        b.Property(x => x.Quantity).HasPrecision(18, 3).IsRequired();
        b.Property(x => x.ImageUrl).HasMaxLength(500);

        b.HasIndex(x => new { x.CartId, x.ItemId, x.VariantId });
    }
}

internal sealed class CheckoutSessionConfiguration : IEntityTypeConfiguration<CheckoutSession>
{
    public void Configure(EntityTypeBuilder<CheckoutSession> b)
    {
        b.ToTable("checkout_sessions");
        b.HasKey(x => x.Id);
        b.Property(x => x.StorefrontId).IsRequired();
        b.Property(x => x.CartId).IsRequired();
        b.Property(x => x.SessionToken).HasMaxLength(100).IsRequired();
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(30).IsRequired();
        b.Property(x => x.CustomerSnapshotJson).HasColumnType("jsonb").IsRequired();
        b.Property(x => x.ShippingAddressJson).HasColumnType("jsonb").IsRequired();
        b.Property(x => x.ShippingMethodName).HasMaxLength(100).IsRequired();
        b.Property(x => x.ShippingAmount).HasPrecision(18, 2);
        b.Property(x => x.SubtotalAmount).HasPrecision(18, 2);
        b.Property(x => x.DiscountAmount).HasPrecision(18, 2);
        b.Property(x => x.TotalAmount).HasPrecision(18, 2);
        b.Property(x => x.PaymentMethod).HasMaxLength(50).IsRequired();
        b.Property(x => x.IdempotencyKey).HasMaxLength(100).IsRequired();
        b.Property(x => x.PixQrCode).HasMaxLength(2000);
        b.Property(x => x.PixCopyPaste).HasMaxLength(2000);

        b.HasIndex(x => x.IdempotencyKey);
        b.HasIndex(x => x.OrderId);
    }
}

internal sealed class CustomerLoginCodeConfiguration : IEntityTypeConfiguration<CustomerLoginCode>
{
    public void Configure(EntityTypeBuilder<CustomerLoginCode> b)
    {
        b.ToTable("customer_login_codes");
        b.HasKey(x => x.Id);
        b.Property(x => x.StorefrontId).IsRequired();
        b.Property(x => x.Code).HasMaxLength(10).IsRequired();
        b.Property(x => x.Channel).HasConversion<string>().HasMaxLength(20).IsRequired();
        b.Property(x => x.Recipient).HasMaxLength(150).IsRequired();

        b.HasIndex(x => new { x.StorefrontId, x.Recipient });
    }
}

internal sealed class ShippingRuleConfiguration : IEntityTypeConfiguration<ShippingRule>
{
    public void Configure(EntityTypeBuilder<ShippingRule> b)
    {
        b.ToTable("shipping_rules");
        b.HasKey(x => x.Id);
        b.Property(x => x.StorefrontId).IsRequired();
        b.Property(x => x.Name).HasMaxLength(150).IsRequired();
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(30).IsRequired();
        b.Property(x => x.Price).HasPrecision(18, 2).IsRequired();
        b.Property(x => x.StartPostalCode).HasMaxLength(20);
        b.Property(x => x.EndPostalCode).HasMaxLength(20);
        b.Property(x => x.Neighborhood).HasMaxLength(100);
        b.Property(x => x.MaxRadiusKm).HasPrecision(10, 2);
        b.Property(x => x.MinOrderAmount).HasPrecision(18, 2);
        b.Property(x => x.AdditionalPerKm).HasPrecision(18, 2);

        b.HasIndex(x => new { x.StorefrontId, x.IsActive });
    }
}

// ==========================================
// REPOSITÓRIOS
// ==========================================

internal sealed class CartRepository(EcommerceDbContext db) : ICartRepository
{
    public async Task<Cart?> GetBySessionAsync(Guid storefrontId, string sessionToken, CancellationToken cancellationToken) =>
        await db.Carts
            .Include(c => c.Items)
            .FirstOrDefaultAsync(c => c.StorefrontId == storefrontId && c.SessionToken == sessionToken, cancellationToken);

    public async Task<Cart?> GetByCustomerAsync(Guid storefrontId, Guid customerId, CancellationToken cancellationToken) =>
        await db.Carts
            .Include(c => c.Items)
            .FirstOrDefaultAsync(c => c.StorefrontId == storefrontId && c.CustomerId == customerId, cancellationToken);

    public async Task<Cart?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        await db.Carts
            .Include(c => c.Items)
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public void Add(Cart cart) => db.Carts.Add(cart);

    public async Task SaveChangesAsync(CancellationToken cancellationToken) =>
        await db.SaveChangesAsync(cancellationToken);
}

internal sealed class CheckoutSessionRepository(EcommerceDbContext db) : ICheckoutSessionRepository
{
    public async Task<CheckoutSession?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        await db.CheckoutSessions.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<CheckoutSession?> FindByIdempotencyKeyAsync(string idempotencyKey, CancellationToken cancellationToken) =>
        await db.CheckoutSessions.FirstOrDefaultAsync(c => c.IdempotencyKey == idempotencyKey, cancellationToken);

    public void Add(CheckoutSession session) => db.CheckoutSessions.Add(session);

    public async Task SaveChangesAsync(CancellationToken cancellationToken) =>
        await db.SaveChangesAsync(cancellationToken);
}

internal sealed class CustomerLoginCodeRepository(EcommerceDbContext db) : ICustomerLoginCodeRepository
{
    public async Task<CustomerLoginCode?> FindValidCodeAsync(Guid storefrontId, string recipient, CancellationToken cancellationToken) =>
        await db.CustomerLoginCodes
            .Where(c => c.StorefrontId == storefrontId && c.Recipient == recipient.Trim().ToLowerInvariant() && !c.IsUsed && c.ExpiresAt > DateTimeOffset.UtcNow)
            .OrderByDescending(c => c.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public void Add(CustomerLoginCode code) => db.CustomerLoginCodes.Add(code);

    public async Task SaveChangesAsync(CancellationToken cancellationToken) =>
        await db.SaveChangesAsync(cancellationToken);
}

internal sealed class ShippingRuleRepository(EcommerceDbContext db) : IShippingRuleRepository
{
    public async Task<IReadOnlyList<ShippingRule>> ListActiveAsync(Guid storefrontId, CancellationToken cancellationToken) =>
        await db.ShippingRules
            .Where(r => r.StorefrontId == storefrontId && r.IsActive)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ShippingRule>> ListAllAsync(Guid storefrontId, CancellationToken cancellationToken) =>
        await db.ShippingRules
            .Where(r => r.StorefrontId == storefrontId)
            .OrderBy(r => r.Price)
            .ToListAsync(cancellationToken);

    public async Task<ShippingRule?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        await db.ShippingRules.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public void Add(ShippingRule rule) => db.ShippingRules.Add(rule);

    public void Remove(ShippingRule rule) => db.ShippingRules.Remove(rule);

    public async Task SaveChangesAsync(CancellationToken cancellationToken) =>
        await db.SaveChangesAsync(cancellationToken);
}

// ==========================================
// MÓDULO & ENDPOINTS
// ==========================================

public sealed class EcommerceModule : IModule, IModuleMigrator
{
    public string Code => EcommerceModuleInfo.Code;
    public string Name => EcommerceModuleInfo.Name;
    public bool IsCore => true;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<EcommerceDbContext>(EcommerceModuleInfo.Schema, sp => sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString);

        services.AddScoped<ICartRepository, CartRepository>();
        services.AddScoped<ICheckoutSessionRepository, CheckoutSessionRepository>();
        services.AddScoped<ICustomerLoginCodeRepository, CustomerLoginCodeRepository>();
        services.AddScoped<IShippingRuleRepository, ShippingRuleRepository>();
        services.AddSingleton<IBuyerTokenService, BuyerTokenService>();

        services.AddHandlersFromAssembly(typeof(GetOrCreateCartQuery).Assembly);
    }

    public async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        await services.GetRequiredService<EcommerceDbContext>().Database.MigrateAsync(cancellationToken);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        // ------------------------------------------
        // ROTAS PÚBLICAS DO STOREFRONT (ANÔNIMAS / COMPRADOR)
        // ------------------------------------------
        var pub = app.MapGroup("/public/ecommerce").AllowAnonymous();

        // Carrinho
        pub.MapGet("/cart", async (
            Guid storefrontId,
            string sessionToken,
            IDispatcher mediator,
            IBuyerTokenService tokenService,
            HttpContext http,
            CancellationToken ct) =>
        {
            Guid? customerId = null;
            var authHeader = http.Request.Headers.Authorization.ToString();
            if (authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                var buyer = tokenService.ValidateToken(authHeader["Bearer ".Length..].Trim());
                customerId = buyer?.CustomerId;
            }

            var result = await mediator.Send(new GetOrCreateCartQuery(storefrontId, sessionToken, customerId), ct);
            return result.ToHttp();
        });

        pub.MapPost("/cart/items", async (AddCartItemCommand cmd, IDispatcher mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(cmd, ct);
            return result.ToHttp();
        });

        pub.MapPut("/cart/items/{itemId:guid}", async (
            Guid itemId,
            UpdateCartItemRequest req,
            IDispatcher mediator,
            CancellationToken ct) =>
        {
            var result = await mediator.Send(new UpdateCartItemCommand(req.StorefrontId, req.SessionToken, itemId, req.VariantId, req.Quantity), ct);
            return result.ToHttp();
        });

        pub.MapDelete("/cart/items/{itemId:guid}", async (
            Guid itemId,
            Guid storefrontId,
            string sessionToken,
            Guid? variantId,
            IDispatcher mediator,
            CancellationToken ct) =>
        {
            var result = await mediator.Send(new RemoveCartItemCommand(storefrontId, sessionToken, itemId, variantId), ct);
            return result.ToHttp();
        });

        pub.MapPost("/cart/coupon", async (ApplyCartCouponCommand cmd, IDispatcher mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(cmd, ct);
            return result.ToHttp();
        });

        pub.MapDelete("/cart/coupon", async (
            Guid storefrontId,
            string sessionToken,
            IDispatcher mediator,
            CancellationToken ct) =>
        {
            var result = await mediator.Send(new RemoveCartCouponCommand(storefrontId, sessionToken), ct);
            return result.ToHttp();
        });

        pub.MapPost("/cart/shipping", async (SetCartShippingCommand cmd, IDispatcher mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(cmd, ct);
            return result.ToHttp();
        });

        // Cotação de Frete
        pub.MapPost("/shipping/quote", async (QuoteShippingQuery q, IDispatcher mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(q, ct);
            return result.ToHttp();
        });

        // Autenticação sem senha do comprador
        pub.MapPost("/auth/send-code", async (SendLoginCodeCommand cmd, IDispatcher mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(cmd, ct);
            return result.ToHttp();
        });

        pub.MapPost("/auth/verify-code", async (VerifyLoginCodeCommand cmd, IDispatcher mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(cmd, ct);
            return result.ToHttp();
        });

        // Pedidos do comprador
        pub.MapGet("/account/orders", async (
            IBuyerTokenService tokenService,
            IDispatcher mediator,
            HttpContext http,
            CancellationToken ct) =>
        {
            var authHeader = http.Request.Headers.Authorization.ToString();
            if (!authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                return Results.Unauthorized();
            }

            var buyer = tokenService.ValidateToken(authHeader["Bearer ".Length..].Trim());
            if (buyer is null)
            {
                return Results.Unauthorized();
            }

            var result = await mediator.Send(new GetBuyerOrdersQuery(buyer.Value.CustomerId), ct);
            return result.ToHttp();
        });

        // Checkout
        pub.MapPost("/checkout", async (ProcessCheckoutCommand cmd, IDispatcher mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(cmd, ct);
            return result.ToHttp();
        });

        pub.MapGet("/checkout/{id:guid}", async (Guid id, ICheckoutSessionRepository sessions, CancellationToken ct) =>
        {
            var session = await sessions.GetByIdAsync(id, ct);
            if (session is null) return Results.NotFound();
            return Results.Ok(session);
        });

        // ------------------------------------------
        // ROTAS ADMINISTRATIVAS (BACKOFFICE)
        // ------------------------------------------
        var admin = app.MapGroup("/ecommerce/shipping/rules").RequireAuthorization();

        admin.MapGet("", async (Guid storefrontId, IShippingRuleRepository rules, CancellationToken ct) =>
        {
            var list = await rules.ListAllAsync(storefrontId, ct);
            return Results.Ok(list);
        });

        admin.MapPost("", async (CreateShippingRuleCommand cmd, IDispatcher mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(cmd, ct);
            return result.ToHttp();
        });

        admin.MapGet("/{id:guid}", async (Guid id, IShippingRuleRepository rules, CancellationToken ct) =>
        {
            var rule = await rules.GetByIdAsync(id, ct);
            if (rule is null) return Results.NotFound();
            return Results.Ok(rule);
        });

        admin.MapPut("/{id:guid}", async (Guid id, UpdateShippingRuleRequest req, IDispatcher mediator, CancellationToken ct) =>
        {
            var cmd = new UpdateShippingRuleCommand(
                id,
                req.Name,
                req.Type,
                req.Price,
                req.EstimatedDays,
                req.StartPostalCode,
                req.EndPostalCode,
                req.Neighborhood,
                req.MaxRadiusKm,
                req.MinOrderAmount,
                req.AdditionalPerKm,
                req.IsActive);

            var result = await mediator.Send(cmd, ct);
            return result.ToHttp();
        });

        admin.MapDelete("/{id:guid}", async (Guid id, IDispatcher mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new DeleteShippingRuleCommand(id), ct);
            return result.ToHttp();
        });
    }
}

public sealed record UpdateCartItemRequest(Guid StorefrontId, string SessionToken, Guid? VariantId, decimal Quantity);

public sealed record UpdateShippingRuleRequest(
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
