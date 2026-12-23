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
using Mawi.Application;
using Mawi.Application.Abstractions;
using Mawi.Application.Messaging;
using Mawi.Infrastructure;
using Mawi.Infrastructure.Persistence;
using Mawi.Modules.Payments.Contracts;
using Mawi.Modules.Ecommerce.Application;
using Mawi.Modules.Ecommerce.Contracts;
using Mawi.Modules.Ecommerce.Domain;
using Mawi.Modules.Storefront.Contracts;
using Mawi.Web.Auth;
using Mawi.Web.Http;
using Mawi.Web.Modules;

namespace Mawi.Modules.Ecommerce.Infrastructure;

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

    protected override void BeforeConfigurations(ModelBuilder modelBuilder) => modelBuilder.Ignore<CartItemModifier>();

    public DbSet<Cart> Carts => Set<Cart>();
    public DbSet<CartItem> CartItems => Set<CartItem>();
    public DbSet<CheckoutSession> CheckoutSessions => Set<CheckoutSession>();
    public DbSet<CustomerLoginCode> CustomerLoginCodes => Set<CustomerLoginCode>();
    public DbSet<ShippingRule> ShippingRules => Set<ShippingRule>();
    public DbSet<ProductReview> ProductReviews => Set<ProductReview>();
    public DbSet<Wishlist> Wishlists => Set<Wishlist>();
    public DbSet<BackInStockSubscription> BackInStockSubscriptions => Set<BackInStockSubscription>();
    public DbSet<AbandonedCartNotification> AbandonedCartNotifications => Set<AbandonedCartNotification>();
    public DbSet<ShowcaseLead> ShowcaseLeads => Set<ShowcaseLead>();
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
        b.Property<List<CartItemModifier>>("_modifiers").HasColumnName("modifiers").HasJsonConversion();
        b.Ignore(x => x.Modifiers);
        b.Ignore(x => x.ModifiersKey);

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
        b.Property(x => x.CodeHash).HasMaxLength(64).IsRequired();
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

internal sealed class ProductReviewConfiguration : IEntityTypeConfiguration<ProductReview>
{
    public void Configure(EntityTypeBuilder<ProductReview> b)
    {
        b.ToTable("product_reviews");
        b.HasKey(x => x.Id);
        b.Property(x => x.StorefrontId).IsRequired();
        b.Property(x => x.ItemId).IsRequired();
        b.Property(x => x.CustomerId).IsRequired();
        b.Property(x => x.CustomerName).HasMaxLength(150).IsRequired();
        b.Property(x => x.Rating).IsRequired();
        b.Property(x => x.Title).HasMaxLength(150);
        b.Property(x => x.Comment).HasMaxLength(2000).IsRequired();
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(30).IsRequired();
        b.Property(x => x.ModerationNotes).HasMaxLength(500);

        b.HasIndex(x => new { x.StorefrontId, x.ItemId, x.Status });
        b.HasIndex(x => new { x.StorefrontId, x.CustomerId });
    }
}

internal sealed class WishlistConfiguration : IEntityTypeConfiguration<Wishlist>
{
    public void Configure(EntityTypeBuilder<Wishlist> b)
    {
        b.ToTable("wishlists");
        b.HasKey(x => x.Id);
        b.Property(x => x.StorefrontId).IsRequired();
        b.Property(x => x.CustomerId).IsRequired();
        b.Property(x => x.ItemId).IsRequired();

        b.HasIndex(x => new { x.StorefrontId, x.CustomerId, x.ItemId }).IsUnique();
    }
}

internal sealed class BackInStockSubscriptionConfiguration : IEntityTypeConfiguration<BackInStockSubscription>
{
    public void Configure(EntityTypeBuilder<BackInStockSubscription> b)
    {
        b.ToTable("back_in_stock_subscriptions");
        b.HasKey(x => x.Id);
        b.Property(x => x.StorefrontId).IsRequired();
        b.Property(x => x.ItemId).IsRequired();
        b.Property(x => x.Email).HasMaxLength(200);
        b.Property(x => x.Phone).HasMaxLength(30);

        b.HasIndex(x => new { x.StorefrontId, x.ItemId, x.IsNotified });
    }
}

internal sealed class AbandonedCartNotificationConfiguration : IEntityTypeConfiguration<AbandonedCartNotification>
{
    public void Configure(EntityTypeBuilder<AbandonedCartNotification> b)
    {
        b.ToTable("abandoned_cart_notifications");
        b.HasKey(x => x.Id);
        b.Property(x => x.StorefrontId).IsRequired();
        b.Property(x => x.CartId).IsRequired();
        b.Property(x => x.Channel).HasMaxLength(20).IsRequired();
        b.Property(x => x.Recipient).HasMaxLength(200).IsRequired();
        b.Property(x => x.Stage).HasMaxLength(20).IsRequired();

        b.HasIndex(x => new { x.StorefrontId, x.CartId, x.Stage }).IsUnique();
    }
}

internal sealed class ShowcaseLeadConfiguration : IEntityTypeConfiguration<ShowcaseLead>
{
    public void Configure(EntityTypeBuilder<ShowcaseLead> b)
    {
        b.ToTable("showcase_leads");
        b.HasKey(x => x.Id);
        b.Property(x => x.StorefrontId).IsRequired();
        b.Property(x => x.Name).HasMaxLength(150).IsRequired();
        b.Property(x => x.Email).HasMaxLength(200);
        b.Property(x => x.Phone).HasMaxLength(30);
        b.Property(x => x.Message).HasMaxLength(2000);
        b.Property(x => x.Status).HasMaxLength(30).IsRequired();

        b.HasIndex(x => new { x.StorefrontId, x.Status });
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

    public async Task<IReadOnlyList<Cart>> ListAbandonedAsync(Guid storefrontId, DateTimeOffset updatedBefore, CancellationToken cancellationToken) =>
        await db.Carts
            .Include(c => c.Items)
            .Where(c => c.StorefrontId == storefrontId && c.UpdatedAt <= updatedBefore && c.Items.Count > 0)
            .OrderByDescending(c => c.UpdatedAt)
            .ToListAsync(cancellationToken);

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

    public async Task<CheckoutSession?> FindByOrderIdAsync(Guid orderId, CancellationToken cancellationToken) =>
        await db.CheckoutSessions.FirstOrDefaultAsync(c => c.OrderId == orderId, cancellationToken);

    public async Task<IReadOnlyList<CheckoutSession>> ListExpiredAsync(DateTimeOffset threshold, CancellationToken cancellationToken) =>
        await db.CheckoutSessions
            .Where(c => (c.Status == CheckoutSessionStatus.Initiated || c.Status == CheckoutSessionStatus.Processing) && c.ExpiresAt <= threshold
                // Pedido combinado pelo WhatsApp não tem prazo de pagamento: quem decide é o lojista.
                && c.PaymentMethod != "whatsapp")
            .ToListAsync(cancellationToken);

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

    public Task<int> CountSentSinceAsync(Guid storefrontId, string recipient, DateTimeOffset since, CancellationToken cancellationToken) =>
        db.CustomerLoginCodes.CountAsync(c => c.StorefrontId == storefrontId && c.Recipient == recipient && c.CreatedAt >= since, cancellationToken);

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

internal sealed class ProductReviewRepository(EcommerceDbContext db) : IProductReviewRepository
{
    public async Task<IReadOnlyList<ProductReview>> ListByItemAsync(Guid storefrontId, Guid itemId, bool onlyApproved, CancellationToken cancellationToken)
    {
        var query = db.ProductReviews.Where(r => r.StorefrontId == storefrontId && r.ItemId == itemId);
        if (onlyApproved) query = query.Where(r => r.Status == ReviewStatus.Approved);
        return await query.OrderByDescending(r => r.CreatedAt).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ProductReview>> ListAllAsync(Guid storefrontId, ReviewStatus? status, CancellationToken cancellationToken)
    {
        var query = db.ProductReviews.Where(r => r.StorefrontId == storefrontId);
        if (status.HasValue) query = query.Where(r => r.Status == status.Value);
        return await query.OrderByDescending(r => r.CreatedAt).ToListAsync(cancellationToken);
    }

    public async Task<ProductReview?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        await db.ProductReviews.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public void Add(ProductReview review) => db.ProductReviews.Add(review);
    public async Task SaveChangesAsync(CancellationToken cancellationToken) => await db.SaveChangesAsync(cancellationToken);
}

internal sealed class WishlistRepository(EcommerceDbContext db) : IWishlistRepository
{
    public async Task<IReadOnlyList<Wishlist>> ListByCustomerAsync(Guid storefrontId, Guid customerId, CancellationToken cancellationToken) =>
        await db.Wishlists.Where(w => w.StorefrontId == storefrontId && w.CustomerId == customerId).OrderByDescending(w => w.CreatedAt).ToListAsync(cancellationToken);

    public async Task<Wishlist?> FindAsync(Guid storefrontId, Guid customerId, Guid itemId, CancellationToken cancellationToken) =>
        await db.Wishlists.FirstOrDefaultAsync(w => w.StorefrontId == storefrontId && w.CustomerId == customerId && w.ItemId == itemId, cancellationToken);

    public void Add(Wishlist wishlist) => db.Wishlists.Add(wishlist);
    public void Remove(Wishlist wishlist) => db.Wishlists.Remove(wishlist);
    public async Task SaveChangesAsync(CancellationToken cancellationToken) => await db.SaveChangesAsync(cancellationToken);
}

internal sealed class BackInStockSubscriptionRepository(EcommerceDbContext db) : IBackInStockSubscriptionRepository
{
    public async Task<IReadOnlyList<BackInStockSubscription>> ListPendingByItemAsync(Guid storefrontId, Guid itemId, Guid? variantId, CancellationToken cancellationToken) =>
        await db.BackInStockSubscriptions
            .Where(b => b.StorefrontId == storefrontId && b.ItemId == itemId && b.VariantId == variantId && !b.IsNotified)
            .ToListAsync(cancellationToken);

    public void Add(BackInStockSubscription subscription) => db.BackInStockSubscriptions.Add(subscription);
    public async Task SaveChangesAsync(CancellationToken cancellationToken) => await db.SaveChangesAsync(cancellationToken);
}

internal sealed class AbandonedCartNotificationRepository(EcommerceDbContext db) : IAbandonedCartNotificationRepository
{
    public async Task<bool> HasBeenNotifiedAsync(Guid storefrontId, Guid cartId, string stage, CancellationToken cancellationToken) =>
        await db.AbandonedCartNotifications.AnyAsync(n => n.StorefrontId == storefrontId && n.CartId == cartId && n.Stage == stage, cancellationToken);

    public void Add(AbandonedCartNotification notification) => db.AbandonedCartNotifications.Add(notification);
    public async Task SaveChangesAsync(CancellationToken cancellationToken) => await db.SaveChangesAsync(cancellationToken);
}

internal sealed class ShowcaseLeadRepository(EcommerceDbContext db) : IShowcaseLeadRepository
{
    public async Task<IReadOnlyList<ShowcaseLead>> ListAllAsync(Guid storefrontId, CancellationToken cancellationToken) =>
        await db.ShowcaseLeads.Where(l => l.StorefrontId == storefrontId).OrderByDescending(l => l.CreatedAt).ToListAsync(cancellationToken);

    public async Task<ShowcaseLead?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        await db.ShowcaseLeads.FirstOrDefaultAsync(l => l.Id == id, cancellationToken);

    public void Add(ShowcaseLead lead) => db.ShowcaseLeads.Add(lead);
    public async Task SaveChangesAsync(CancellationToken cancellationToken) => await db.SaveChangesAsync(cancellationToken);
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
        services.AddScoped<CheckoutCalculator>();
        services.AddScoped<IProductReviewRepository, ProductReviewRepository>();
        services.AddScoped<IWishlistRepository, WishlistRepository>();
        services.AddScoped<IBackInStockSubscriptionRepository, BackInStockSubscriptionRepository>();
        services.AddScoped<IAbandonedCartNotificationRepository, AbandonedCartNotificationRepository>();
        services.AddScoped<IShowcaseLeadRepository, ShowcaseLeadRepository>();
        services.AddScoped<IBuyerTokenService, BuyerTokenService>();
        services.AddScoped<Mawi.Application.Abstractions.ITenantRoutine, ExpireCheckoutSessionsRoutine>();

        services.AddHandlersFromAssembly(typeof(GetOrCreateCartQuery).Assembly);
    }

    public async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        await services.GetRequiredService<EcommerceDbContext>().Database.MigrateAsync(cancellationToken);

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        // ------------------------------------------
        // ROTAS PÚBLICAS DO STOREFRONT (ANÔNIMAS / COMPRADOR)
        // ------------------------------------------
        var pub = app.MapGroup("/public/ecommerce").WithTags("Ecommerce - Public").AllowAnonymous();

        // Mesmo critério do TenantResolutionMiddleware: 1º valor do X-Forwarded-Host, sem porta.
        static string StoreHost(HttpContext ctx)
        {
            var forwarded = ctx.Request.Headers["X-Forwarded-Host"].ToString().Split(',')[0].Trim();
            return string.IsNullOrEmpty(forwarded) ? ctx.Request.Host.Host : forwarded.Split(':')[0];
        }

        // A loja é a do domínio da requisição: storefrontId enviado pelo navegador (query ou corpo) que não seja
        // a loja deste domínio é recusado, para nenhum dado ficar gravado/lido com a loja de outra empresa.
        pub.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            var claimed = new List<Guid>();
            if (Guid.TryParse(http.Request.Query["storefrontId"], out var fromQuery))
            {
                claimed.Add(fromQuery);
            }

            foreach (var argument in context.Arguments)
            {
                if (argument?.GetType().GetProperty("StorefrontId") is { } property && property.PropertyType == typeof(Guid) && property.GetValue(argument) is Guid fromBody)
                {
                    claimed.Add(fromBody);
                }
            }

            claimed.RemoveAll(id => id == Guid.Empty);
            if (claimed.Count == 0)
            {
                return await next(context);
            }

            var store = await http.RequestServices.GetRequiredService<IStorefrontHostResolver>().ResolveByHostAsync(StoreHost(http), http.RequestAborted);
            return store is null || claimed.Any(id => id != store.StorefrontId) ? Results.NotFound() : await next(context);
        });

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
        }).WithName("PublicCart").Produces<CartDto>();

        pub.MapPost("/cart/items", async (AddCartItemCommand cmd, IDispatcher mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(cmd, ct);
            return result.ToHttp();
        }).WithName("PublicCartAddItem").Produces<CartDto>();

        pub.MapPut("/cart/items/{itemId:guid}", async (
            Guid itemId,
            UpdateCartItemRequest req,
            IDispatcher mediator,
            CancellationToken ct) =>
        {
            var result = await mediator.Send(new UpdateCartItemCommand(req.StorefrontId, req.SessionToken, itemId, req.VariantId, req.Quantity, req.LineId), ct);
            return result.ToHttp();
        }).WithName("PublicCartUpdateItem").Produces<CartDto>();

        pub.MapDelete("/cart/items/{itemId:guid}", async (
            Guid itemId,
            Guid storefrontId,
            string sessionToken,
            Guid? variantId,
            Guid? lineId,
            IDispatcher mediator,
            CancellationToken ct) =>
        {
            var result = await mediator.Send(new RemoveCartItemCommand(storefrontId, sessionToken, itemId, variantId, lineId), ct);
            return result.ToHttp();
        }).WithName("PublicCartRemoveItem").Produces<CartDto>();

        pub.MapPost("/cart/coupon", async (ApplyCartCouponCommand cmd, IDispatcher mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(cmd, ct);
            return result.ToHttp();
        }).WithName("PublicCartApplyCoupon").Produces<CartDto>();

        pub.MapDelete("/cart/coupon", async (
            Guid storefrontId,
            string sessionToken,
            IDispatcher mediator,
            CancellationToken ct) =>
        {
            var result = await mediator.Send(new RemoveCartCouponCommand(storefrontId, sessionToken), ct);
            return result.ToHttp();
        }).WithName("PublicCartRemoveCoupon").Produces<CartDto>();

        pub.MapPost("/cart/shipping", async (SetCartShippingCommand cmd, IDispatcher mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(cmd, ct);
            return result.ToHttp();
        }).WithName("PublicCartSetShipping").Produces<CartDto>();

        // Cotação de Frete
        pub.MapPost("/shipping/quote", async (QuoteShippingQuery q, IDispatcher mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(q, ct);
            return result.ToHttp();
        }).WithName("PublicShippingQuote").Produces<List<ShippingQuoteDto>>();

        // Autenticação sem senha do comprador
        pub.MapPost("/auth/send-code", async (SendLoginCodeCommand cmd, IDispatcher mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(cmd, ct);
            return result.ToHttp();
        }).WithName("PublicBuyerSendCode").Produces<bool>();

        pub.MapPost("/auth/verify-code", async (VerifyLoginCodeCommand cmd, IDispatcher mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(cmd, ct);
            return result.ToHttp();
        }).WithName("PublicBuyerVerifyCode").Produces<BuyerAuthDto>();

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
        }).WithName("PublicBuyerOrders").Produces<List<BuyerOrderDto>>();

        // Checkout
        // Resumo calculado no servidor (itens com promoção, cupom, frete e total).
        pub.MapPost("/checkout/preview", async (CheckoutPreviewQuery q, IDispatcher mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(q, ct);
            return result.ToHttp();
        }).WithName("PublicCheckoutPreview").Produces<CheckoutPreviewDto>();

        pub.MapPost("/checkout", async (ProcessCheckoutCommand cmd, HttpContext http, IStorefrontHostResolver stores, IDispatcher mediator, CancellationToken ct) =>
        {
            // Loja e WhatsApp vêm do host da requisição, nunca do corpo enviado pelo navegador.
            var store = await stores.ResolveByHostAsync(StoreHost(http), ct);
            if (store is null)
            {
                return Results.NotFound();
            }

            var result = await mediator.Send(cmd with { StorefrontId = store.StorefrontId, StoreWhatsApp = store.WhatsAppNumber, StorefrontMode = store.Type }, ct);
            return result.ToHttp();
        }).WithName("PublicCheckout").Produces<CheckoutResultDto>();

        pub.MapGet("/checkout/{id:guid}", async (Guid id, ICheckoutSessionRepository sessions, CancellationToken ct) =>
        {
            var session = await sessions.GetByIdAsync(id, ct);
            if (session is null) return Results.NotFound();
            return Results.Ok(session.ToStatus());
        }).WithName("PublicCheckoutStatus").Produces<CheckoutStatusDto>();

        pub.MapPost("/checkout/{id:guid}/payments", async (Guid id, IDispatcher mediator, CancellationToken ct) =>
            (await mediator.Send(new RetryCheckoutPaymentCommand(id), ct)).ToHttp())
            .WithName("PublicCheckoutRetryPayment").Produces<CheckoutStatusDto>().ProducesProblem(StatusCodes.Status409Conflict);

        pub.MapGet("/payment-options", async (HttpContext http, IStorefrontHostResolver stores, IPaymentsStorefrontService payments, CancellationToken ct) =>
        {
            if (await stores.ResolveByHostAsync(StoreHost(http), ct) is null) return Results.NotFound();
            var options = await payments.GetOptionsAsync(ct);
            return Results.Ok(new PaymentOptionsDto(options.Pix, options.PixDiscountPercent));
        }).WithName("PublicPaymentOptions").Produces<PaymentOptionsDto>();

        // Avaliações públicas e envio
        pub.MapGet("/products/{itemId:guid}/reviews", async (Guid itemId, Guid storefrontId, IDispatcher mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new ListPublicReviewsQuery(storefrontId, itemId), ct);
            return result.ToHttp();
        });

        pub.MapPost("/products/{itemId:guid}/reviews", async (
            Guid itemId,
            SubmitReviewRequest req,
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

            var cmd = new SubmitProductReviewCommand(req.StorefrontId, buyer.Value.CustomerId, buyer.Value.Name, itemId, req.Rating, req.Title, req.Comment);
            var result = await mediator.Send(cmd, ct);
            return result.ToHttp();
        });

        // Favoritos (Wishlist)
        pub.MapGet("/wishlist", async (
            Guid storefrontId,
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

            var result = await mediator.Send(new ListWishlistQuery(storefrontId, buyer.Value.CustomerId), ct);
            return result.ToHttp();
        });

        pub.MapPost("/wishlist/{itemId:guid}", async (
            Guid itemId,
            Guid storefrontId,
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

            var result = await mediator.Send(new AddWishlistItemCommand(storefrontId, buyer.Value.CustomerId, itemId), ct);
            return result.ToHttp();
        });

        pub.MapDelete("/wishlist/{itemId:guid}", async (
            Guid itemId,
            Guid storefrontId,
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

            var result = await mediator.Send(new RemoveWishlistItemCommand(storefrontId, buyer.Value.CustomerId, itemId), ct);
            return result.ToHttp();
        });

        // Avise-me quando voltar ao estoque
        pub.MapPost("/back-in-stock", async (SubscribeBackInStockCommand cmd, IDispatcher mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(cmd, ct);
            return result.ToHttp();
        });

        // Modo Vitrine & Leads
        pub.MapPost("/leads", async (SubmitShowcaseLeadCommand cmd, IDispatcher mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(cmd, ct);
            return result.ToHttp();
        });

        // Feeds e SEO
        pub.MapGet("/sitemap.xml", async (Guid storefrontId, IDispatcher mediator, HttpContext http, CancellationToken ct) =>
        {
            var host = http.Request.Host.Value ?? "localhost";
            var result = await mediator.Send(new GenerateSitemapQuery(storefrontId, host), ct);
            return Results.Content(result.Value, "application/xml");
        });

        pub.MapGet("/robots.txt", async (IDispatcher mediator, HttpContext http, CancellationToken ct) =>
        {
            var host = http.Request.Host.Value ?? "localhost";
            var result = await mediator.Send(new GenerateRobotsTxtQuery(host), ct);
            return Results.Content(result.Value, "text/plain");
        });

        pub.MapGet("/feeds/google-merchant.xml", async (Guid? storefrontId, string? ageGroup, string? gender, IDispatcher mediator, HttpContext http, CancellationToken ct) =>
        {
            var result = await mediator.Send(new GenerateGoogleMerchantFeedQuery(StoreHost(http), ageGroup, gender), ct);
            return result.IsFailure ? result.ToHttp() : Results.Content(result.Value, "application/xml", System.Text.Encoding.UTF8);
        });

        pub.MapGet("/feeds/meta-catalog.csv", async (Guid? storefrontId, IDispatcher mediator, HttpContext http, CancellationToken ct) =>
        {
            var result = await mediator.Send(new GenerateMetaCatalogCsvQuery(StoreHost(http)), ct);
            return result.IsFailure ? result.ToHttp() : Results.Content(result.Value, "text/csv", System.Text.Encoding.UTF8);
        });

        // ------------------------------------------
        // ROTAS ADMINISTRATIVAS (BACKOFFICE)
        // ------------------------------------------
        // Frete
        var adminShipping = app.MapGroup("/ecommerce/shipping/rules").WithTags("Ecommerce - Shipping").RequirePermission(EcommercePermissions.SettingsManage);

        static ShippingRuleDto Rule(ShippingRule r) => new(r.Id, r.StorefrontId, r.Name, r.Type.ToString(), r.Price, r.EstimatedDays, r.StartPostalCode, r.EndPostalCode, r.Neighborhood, r.MaxRadiusKm, r.MinOrderAmount, r.AdditionalPerKm, r.IsActive);

        adminShipping.MapGet("", async (Guid storefrontId, IShippingRuleRepository rules, CancellationToken ct) =>
        {
            var list = await rules.ListAllAsync(storefrontId, ct);
            return Results.Ok(list.Select(Rule).ToList());
        }).WithName("ListShippingRules").Produces<List<ShippingRuleDto>>();

        adminShipping.MapPost("", async (CreateShippingRuleCommand cmd, IDispatcher mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(cmd, ct);
            return result.IsSuccess ? Results.Ok(Rule(result.Value)) : result.ToHttp();
        }).WithName("CreateShippingRule").Produces<ShippingRuleDto>().ProducesValidationProblem();

        adminShipping.MapGet("/{id:guid}", async (Guid id, IShippingRuleRepository rules, CancellationToken ct) =>
        {
            var rule = await rules.GetByIdAsync(id, ct);
            if (rule is null) return Results.NotFound();
            return Results.Ok(Rule(rule));
        }).WithName("GetShippingRule").Produces<ShippingRuleDto>().ProducesProblem(404);

        adminShipping.MapPut("/{id:guid}", async (Guid id, UpdateShippingRuleRequest req, IDispatcher mediator, CancellationToken ct) =>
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
            return result.IsSuccess ? Results.Ok(Rule(result.Value)) : result.ToHttp();
        }).WithName("UpdateShippingRule").Produces<ShippingRuleDto>().ProducesValidationProblem();

        adminShipping.MapDelete("/{id:guid}", async (Guid id, IDispatcher mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new DeleteShippingRuleCommand(id), ct);
            return result.ToHttp();
        }).WithName("DeleteShippingRule").Produces(StatusCodes.Status204NoContent);

        // Expiração de Sessões de Checkout (F4-BE-06 / RN-ECO-02)
        var adminCheckout = app.MapGroup("/ecommerce/checkout").RequirePermission(EcommercePermissions.SettingsManage);
        adminCheckout.MapPost("/expire-sessions", async (IDispatcher mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new ExpireCheckoutSessionsCommand(), ct);
            return result.ToHttp();
        });

        // Moderação de Avaliações (F4-BE-07)
        var adminReviews = app.MapGroup("/ecommerce/reviews").WithTags("Ecommerce - Marketing").RequirePermission(EcommercePermissions.ReviewsManage);
        adminReviews.MapGet("", async (Guid storefrontId, ReviewStatus? status, IDispatcher mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new ListAdminReviewsQuery(storefrontId, status), ct);
            return result.ToHttp();
        }).WithName("ListProductReviews").Produces<List<ProductReviewDto>>();

        adminReviews.MapPost("/{id:guid}/approve", async (Guid id, ModerateReviewRequest? req, IDispatcher mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new ApproveProductReviewCommand(id, req?.Notes), ct);
            return result.ToHttp();
        }).WithName("ApproveProductReview").Produces<ProductReviewDto>().ProducesProblem(404);

        adminReviews.MapPost("/{id:guid}/reject", async (Guid id, ModerateReviewRequest? req, IDispatcher mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new RejectProductReviewCommand(id, req?.Notes), ct);
            return result.ToHttp();
        }).WithName("RejectProductReview").Produces<ProductReviewDto>().ProducesProblem(404);

        // Carrinhos Abandonados (F4-BE-08)
        var adminCarts = app.MapGroup("/ecommerce/abandoned-carts").WithTags("Ecommerce - Marketing").RequirePermission(EcommercePermissions.LeadsRead);
        adminCarts.MapGet("", async (Guid storefrontId, IDispatcher mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new ListAbandonedCartsQuery(storefrontId), ct);
            return result.ToHttp();
        }).WithName("ListAbandonedCarts").Produces<List<AbandonedCartDto>>();

        adminCarts.MapPost("/process", async (ProcessAbandonedCartsCommand cmd, IDispatcher mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(cmd, ct);
            return result.ToHttp();
        });

        // Leads do Modo Vitrine (F4-BE-10)
        var adminLeads = app.MapGroup("/ecommerce/leads").WithTags("Ecommerce - Marketing").RequirePermission(EcommercePermissions.LeadsRead);
        adminLeads.MapGet("", async (Guid storefrontId, IDispatcher mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new ListShowcaseLeadsQuery(storefrontId), ct);
            return result.ToHttp();
        }).WithName("ListShowcaseLeads").Produces<List<ShowcaseLeadDto>>();

        adminLeads.MapPut("/{id:guid}/status", async (Guid id, UpdateLeadStatusRequest req, IDispatcher mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new UpdateShowcaseLeadStatusCommand(id, req.Status), ct);
            return result.ToHttp();
        }).WithName("UpdateShowcaseLeadStatus").Produces<ShowcaseLeadDto>().ProducesValidationProblem();
    }
}

public sealed record UpdateCartItemRequest(Guid StorefrontId, string SessionToken, Guid? VariantId, decimal Quantity, Guid? LineId = null);

public sealed record SubmitReviewRequest(Guid StorefrontId, int Rating, string? Title, string Comment);

public sealed record ModerateReviewRequest(string? Notes);

public sealed record UpdateLeadStatusRequest(string Status);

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

/// <summary>Usado só pelas ferramentas do EF (dotnet ef migrations).</summary>
internal sealed class EcommerceDbContextDesignFactory : IDesignTimeDbContextFactory<EcommerceDbContext>
{
    public EcommerceDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<EcommerceDbContext>()
            .UseNpgsql("Host=localhost;Database=mawi", o => o.MigrationsHistoryTable("__ef_migrations_history", EcommerceModuleInfo.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        return new EcommerceDbContext(options, new ServiceCollection().AddMawiInfrastructure().BuildServiceProvider());
    }
}

/// <summary>
/// Token do comprador: carga JSON em base64url + HMAC-SHA256. A chave é derivada de Jwt:SigningKey
/// (segredo do servidor, nunca no código) com rótulo próprio, e o token só vale na empresa da loja.
/// </summary>
internal sealed class BuyerTokenService(IOptions<JwtOptions> jwt, ITenantContext tenant) : IBuyerTokenService
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);

    private sealed record Payload(Guid T, Guid C, string N, string? E, string? P, long X);

    private byte[] Key()
    {
        var secret = jwt.Value.SigningKey;
        if (System.Text.Encoding.UTF8.GetByteCount(secret) < 32)
        {
            throw new InvalidOperationException("Jwt:SigningKey deve ter pelo menos 32 bytes.");
        }

        return System.Security.Cryptography.HMACSHA256.HashData(System.Text.Encoding.UTF8.GetBytes(secret), "mawi:ecommerce:buyer-token:v1"u8.ToArray());
    }

    public string GenerateToken(Guid tenantId, Guid customerId, string name, string? email, string? phone)
    {
        var payload = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new Payload(tenantId, customerId, name, email, phone, DateTimeOffset.UtcNow.Add(Lifetime).ToUnixTimeSeconds()));
        var body = Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlEncode(payload);
        var signature = Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlEncode(System.Security.Cryptography.HMACSHA256.HashData(Key(), System.Text.Encoding.ASCII.GetBytes(body)));
        return $"{body}.{signature}";
    }

    public (Guid TenantId, Guid CustomerId, string Name, string? Email, string? Phone)? ValidateToken(string token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 2048)
        {
            return null;
        }

        var parts = token.Split('.');
        if (parts.Length != 2)
        {
            return null;
        }

        try
        {
            var expected = System.Security.Cryptography.HMACSHA256.HashData(Key(), System.Text.Encoding.ASCII.GetBytes(parts[0]));
            if (!System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(expected, Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlDecode(parts[1])))
            {
                return null;
            }

            var p = System.Text.Json.JsonSerializer.Deserialize<Payload>(Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlDecode(parts[0]));
            if (p is null || DateTimeOffset.UtcNow.ToUnixTimeSeconds() > p.X)
            {
                return null;
            }

            // Token de uma loja não vale em outra (o tenant da requisição vem do host da loja).
            if (tenant.TenantId is not { } current || current != p.T)
            {
                return null;
            }

            return (p.T, p.C, p.N, p.E, p.P);
        }
        catch (FormatException)
        {
            return null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }
}
