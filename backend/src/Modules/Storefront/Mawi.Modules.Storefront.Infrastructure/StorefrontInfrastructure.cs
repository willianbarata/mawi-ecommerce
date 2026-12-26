using System.Collections.Concurrent;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Mawi.Application;
using Mawi.Application.Abstractions;
using Mawi.Infrastructure;
using Mawi.Infrastructure.Persistence;
using Mawi.Modules.Storefront.Application;
using Mawi.Modules.Storefront.Contracts;
using Mawi.Modules.Storefront.Domain;
using Mawi.SharedKernel.Results;
using Mawi.Web.Auth;
using Mawi.Web.Http;
using Mawi.Web.Modules;

namespace Mawi.Modules.Storefront.Infrastructure;

public static class StorefrontModuleInfo
{
    public const string Code = "storefront";
    public const string Schema = "storefront";
    public const string Name = "Vitrine e Loja Online";
}

public sealed class StorefrontDbContext(DbContextOptions<StorefrontDbContext> options, IServiceProvider services)
    : ModuleDbContext(options, services)
{
    public override string Schema => StorefrontModuleInfo.Schema;

    public DbSet<Domain.Storefront> Storefronts => Set<Domain.Storefront>();
    public DbSet<StorefrontTheme> Themes => Set<StorefrontTheme>();
    public DbSet<StorefrontPage> Pages => Set<StorefrontPage>();
    public DbSet<StorefrontBlock> Blocks => Set<StorefrontBlock>();
    public DbSet<StorefrontMenu> Menus => Set<StorefrontMenu>();
    public DbSet<StorefrontBanner> Banners => Set<StorefrontBanner>();
    public DbSet<StorefrontRedirect> Redirects => Set<StorefrontRedirect>();
    public DbSet<StorefrontPolicy> Policies => Set<StorefrontPolicy>();

    /// <summary>Índice global de domínios (sem RLS — ADR-008).</summary>
    public DbSet<StorefrontDomainEntry> DomainIndex => Set<StorefrontDomainEntry>();
}

internal sealed class StorefrontDomainEntryConfiguration : IEntityTypeConfiguration<StorefrontDomainEntry>
{
    public void Configure(EntityTypeBuilder<StorefrontDomainEntry> b)
    {
        b.ToTable("storefront_domains");
        b.HasKey(x => x.Host);
        b.Property(x => x.Host).HasMaxLength(150);
        b.HasIndex(x => x.StorefrontId);
    }
}

internal sealed class StorefrontDomainIndex(StorefrontDbContext db) : IStorefrontDomainIndex
{
    public async Task<Guid?> FindTenantAsync(string host, CancellationToken ct = default)
    {
        var clean = Domain.Storefront.NormalizeDomain(host);
        return await db.DomainIndex.AsNoTracking().Where(x => x.Host == clean).Select(x => (Guid?)x.TenantId).FirstOrDefaultAsync(ct);
    }

    public Task<bool> IsTakenAsync(string host, Guid exceptStorefrontId, CancellationToken ct = default)
    {
        var clean = Domain.Storefront.NormalizeDomain(host);
        return db.DomainIndex.AnyAsync(x => x.Host == clean && x.StorefrontId != exceptStorefrontId, ct);
    }

    public async Task SyncAsync(Domain.Storefront storefront, CancellationToken ct = default)
    {
        var wanted = new[] { storefront.PrimaryDomain, storefront.CustomDomain }
            .Where(h => !string.IsNullOrWhiteSpace(h)).Select(h => Domain.Storefront.NormalizeDomain(h!)).Distinct().ToList();
        var current = await db.DomainIndex.Where(x => x.StorefrontId == storefront.Id).ToListAsync(ct);
        db.DomainIndex.RemoveRange(current.Where(x => !wanted.Contains(x.Host)));
        foreach (var host in wanted.Where(h => current.All(x => x.Host != h)))
        {
            db.DomainIndex.Add(new StorefrontDomainEntry(host, storefront.TenantId, storefront.Id));
        }
    }
}

internal sealed class StorefrontConfiguration : IEntityTypeConfiguration<Domain.Storefront>
{
    public void Configure(EntityTypeBuilder<Domain.Storefront> b)
    {
        b.ToTable("storefronts");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(150).IsRequired();
        b.Property(x => x.Description).HasMaxLength(500);
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(30).IsRequired();
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(30).IsRequired();
        b.Property(x => x.PrimaryDomain).HasMaxLength(150).IsRequired();
        b.Property(x => x.CustomDomain).HasMaxLength(150);
        b.Property(x => x.DefaultLanguage).HasMaxLength(10).HasDefaultValue("pt-BR");
        b.Property(x => x.Currency).HasMaxLength(10).HasDefaultValue("BRL");
        b.Property(x => x.DefaultSeoTitle).HasMaxLength(200);
        b.Property(x => x.DefaultSeoDescription).HasMaxLength(500);
        b.Property(x => x.MetaPixelId).HasMaxLength(50);
        b.Property(x => x.GoogleAnalyticsId).HasMaxLength(50);
        b.Property(x => x.GoogleAdsId).HasMaxLength(50);
        b.Property(x => x.TikTokPixelId).HasMaxLength(50);
        b.Property(x => x.WhatsAppNumber).HasMaxLength(30);
        b.Property(x => x.MaintenanceMessage).HasMaxLength(500);

        b.HasIndex(x => x.TenantId).IsUnique();
        b.HasIndex(x => x.PrimaryDomain).IsUnique();
        b.HasIndex(x => x.CustomDomain).HasFilter("custom_domain IS NOT NULL");
    }
}

internal sealed class StorefrontThemeConfiguration : IEntityTypeConfiguration<StorefrontTheme>
{
    public void Configure(EntityTypeBuilder<StorefrontTheme> b)
    {
        b.ToTable("themes");
        b.HasKey(x => x.Id);
        b.Property(x => x.Preset).HasMaxLength(50).IsRequired();
        b.Property(x => x.PrimaryColor).HasMaxLength(20).IsRequired();
        b.Property(x => x.SecondaryColor).HasMaxLength(20).IsRequired();
        b.Property(x => x.AccentColor).HasMaxLength(20).IsRequired();
        b.Property(x => x.BackgroundColor).HasMaxLength(20).IsRequired();
        b.Property(x => x.TextColor).HasMaxLength(20).IsRequired();
        b.Property(x => x.FontFamily).HasMaxLength(50).IsRequired();
        b.Property(x => x.BorderRadius).HasMaxLength(20).IsRequired();
        b.Property(x => x.CardStyle).HasMaxLength(30).IsRequired();
        b.Property(x => x.LogoUrl).HasMaxLength(500);
        b.Property(x => x.FaviconUrl).HasMaxLength(500);
        b.Property(x => x.CustomCss).HasColumnType("text");

        b.HasIndex(x => new { x.TenantId, x.StorefrontId }).IsUnique();
    }
}

internal sealed class StorefrontPageConfiguration : IEntityTypeConfiguration<StorefrontPage>
{
    public void Configure(EntityTypeBuilder<StorefrontPage> b)
    {
        b.ToTable("pages");
        b.HasKey(x => x.Id);
        b.Property(x => x.Slug).HasMaxLength(100).IsRequired();
        b.Property(x => x.Title).HasMaxLength(150).IsRequired();
        b.Property(x => x.SeoTitle).HasMaxLength(200);
        b.Property(x => x.SeoDescription).HasMaxLength(500);

        b.HasMany(x => x.Blocks)
            .WithOne()
            .HasForeignKey(x => x.PageId)
            .OnDelete(DeleteBehavior.Cascade);

        b.HasIndex(x => new { x.TenantId, x.StorefrontId, x.Slug }).IsUnique();
    }
}

internal sealed class StorefrontBlockConfiguration : IEntityTypeConfiguration<StorefrontBlock>
{
    public void Configure(EntityTypeBuilder<StorefrontBlock> b)
    {
        b.ToTable("blocks");
        b.HasKey(x => x.Id);
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(50).IsRequired();
        b.Property(x => x.Title).HasMaxLength(150);
        b.Property(x => x.Subtitle).HasMaxLength(250);
        b.Property(x => x.SettingsJson).HasColumnType("text").IsRequired();

        b.HasIndex(x => new { x.PageId, x.SortOrder });
    }
}

internal sealed class StorefrontMenuConfiguration : IEntityTypeConfiguration<StorefrontMenu>
{
    public void Configure(EntityTypeBuilder<StorefrontMenu> b)
    {
        b.ToTable("menus");
        b.HasKey(x => x.Id);
        b.Property(x => x.Location).HasConversion<string>().HasMaxLength(30).IsRequired();
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.ItemsJson).HasColumnType("text").IsRequired();

        b.HasIndex(x => new { x.TenantId, x.StorefrontId, x.Location }).IsUnique();
    }
}

internal sealed class StorefrontBannerConfiguration : IEntityTypeConfiguration<StorefrontBanner>
{
    public void Configure(EntityTypeBuilder<StorefrontBanner> b)
    {
        b.ToTable("banners");
        b.HasKey(x => x.Id);
        b.Property(x => x.Title).HasMaxLength(150).IsRequired();
        b.Property(x => x.Subtitle).HasMaxLength(250);
        b.Property(x => x.ImageUrl).HasMaxLength(500).IsRequired();
        b.Property(x => x.MobileImageUrl).HasMaxLength(500);
        b.Property(x => x.LinkUrl).HasMaxLength(500);
        b.Property(x => x.ButtonText).HasMaxLength(50);
        b.Property(x => x.Position).HasConversion<string>().HasMaxLength(30).IsRequired();

        b.HasIndex(x => new { x.TenantId, x.StorefrontId, x.SortOrder });
    }
}

internal sealed class StorefrontRedirectConfiguration : IEntityTypeConfiguration<StorefrontRedirect>
{
    public void Configure(EntityTypeBuilder<StorefrontRedirect> b)
    {
        b.ToTable("redirects");
        b.HasKey(x => x.Id);
        b.Property(x => x.SourcePath).HasMaxLength(300).IsRequired();
        b.Property(x => x.TargetPath).HasMaxLength(300).IsRequired();

        b.HasIndex(x => new { x.TenantId, x.StorefrontId, x.SourcePath }).IsUnique();
    }
}

internal sealed class StorefrontPolicyConfiguration : IEntityTypeConfiguration<StorefrontPolicy>
{
    public void Configure(EntityTypeBuilder<StorefrontPolicy> b)
    {
        b.ToTable("policies");
        b.HasKey(x => x.Id);
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(50).IsRequired();
        b.Property(x => x.Title).HasMaxLength(150).IsRequired();
        b.Property(x => x.Content).HasColumnType("text").IsRequired();

        b.HasIndex(x => new { x.TenantId, x.StorefrontId, x.Type }).IsUnique();
    }
}

internal sealed class StorefrontDbContextDesignFactory : IDesignTimeDbContextFactory<StorefrontDbContext>
{
    public StorefrontDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<StorefrontDbContext>()
            .UseNpgsql("Host=localhost;Database=mawi", o => o.MigrationsHistoryTable("__ef_migrations_history", StorefrontModuleInfo.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        return new StorefrontDbContext(options, new ServiceCollection().AddMawiInfrastructure().BuildServiceProvider());
    }
}

// ---------- Repository Implementations ----------

internal sealed class StorefrontRepository(StorefrontDbContext db) : IStorefrontRepository
{
    public Task<Domain.Storefront?> GetCurrentAsync(CancellationToken ct = default) =>
        db.Storefronts.SingleOrDefaultAsync(ct);

    public Task<Domain.Storefront?> GetByDomainAsync(string domain, CancellationToken ct = default)
    {
        var clean = Domain.Storefront.NormalizeDomain(domain);
        return db.Storefronts
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(x => x.PrimaryDomain == clean || (x.CustomDomain != null && x.CustomDomain == clean), ct);
    }

    public void Add(Domain.Storefront storefront) => db.Storefronts.Add(storefront);

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}

internal sealed class StorefrontThemeRepository(StorefrontDbContext db) : IStorefrontThemeRepository
{
    public Task<StorefrontTheme?> GetByStorefrontIdAsync(Guid storefrontId, CancellationToken ct = default) =>
        db.Themes
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(x => x.StorefrontId == storefrontId, ct);

    public void Add(StorefrontTheme theme) => db.Themes.Add(theme);

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}

internal sealed class StorefrontPageRepository(StorefrontDbContext db) : IStorefrontPageRepository
{
    public async Task<IReadOnlyList<StorefrontPage>> ListByStorefrontIdAsync(Guid storefrontId, CancellationToken ct = default) =>
        await db.Pages
            .Include(x => x.Blocks) // o painel edita a partir da lista: sem os blocos, salvar apagaria o conteúdo
            .Where(x => x.StorefrontId == storefrontId)
            .OrderBy(x => x.Slug)
            .ToListAsync(ct);

    public Task<StorefrontPage?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        db.Pages
            .Include(x => x.Blocks)
            .SingleOrDefaultAsync(x => x.Id == id, ct);

    public Task<StorefrontPage?> GetBySlugAsync(Guid storefrontId, string slug, CancellationToken ct = default)
    {
        var cleanSlug = StorefrontPage.NormalizeSlug(slug);
        return db.Pages
            .IgnoreQueryFilters()
            .Include(x => x.Blocks)
            .SingleOrDefaultAsync(x => x.StorefrontId == storefrontId && x.Slug == cleanSlug, ct);
    }

    public void Add(StorefrontPage page) => db.Pages.Add(page);

    public void Delete(StorefrontPage page) => db.Pages.Remove(page);

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}

internal sealed class StorefrontMenuRepository(StorefrontDbContext db) : IStorefrontMenuRepository
{
    public async Task<IReadOnlyList<StorefrontMenu>> ListByStorefrontIdAsync(Guid storefrontId, CancellationToken ct = default) =>
        await db.Menus
            .IgnoreQueryFilters()
            .Where(x => x.StorefrontId == storefrontId)
            .ToListAsync(ct);

    public Task<StorefrontMenu?> GetByLocationAsync(Guid storefrontId, MenuLocation location, CancellationToken ct = default) =>
        db.Menus
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(x => x.StorefrontId == storefrontId && x.Location == location, ct);

    public Task<StorefrontMenu?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        db.Menus.SingleOrDefaultAsync(x => x.Id == id, ct);

    public void Add(StorefrontMenu menu) => db.Menus.Add(menu);

    public void Delete(StorefrontMenu menu) => db.Menus.Remove(menu);

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}

internal sealed class StorefrontBannerRepository(StorefrontDbContext db) : IStorefrontBannerRepository
{
    public async Task<IReadOnlyList<StorefrontBanner>> ListByStorefrontIdAsync(Guid storefrontId, bool activeOnly, CancellationToken ct = default)
    {
        var query = db.Banners
            .IgnoreQueryFilters()
            .Where(x => x.StorefrontId == storefrontId);

        if (activeOnly)
        {
            var now = DateTimeOffset.UtcNow;
            query = query.Where(x => x.IsActive && (!x.StartsAt.HasValue || x.StartsAt <= now) && (!x.EndsAt.HasValue || x.EndsAt >= now));
        }

        return await query.OrderBy(x => x.SortOrder).ToListAsync(ct);
    }

    public Task<StorefrontBanner?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        db.Banners.SingleOrDefaultAsync(x => x.Id == id, ct);

    public void Add(StorefrontBanner banner) => db.Banners.Add(banner);

    public void Delete(StorefrontBanner banner) => db.Banners.Remove(banner);

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}

internal sealed class StorefrontRedirectRepository(StorefrontDbContext db) : IStorefrontRedirectRepository
{
    public async Task<IReadOnlyList<StorefrontRedirect>> ListByStorefrontIdAsync(Guid storefrontId, CancellationToken ct = default) =>
        await db.Redirects
            .Where(x => x.StorefrontId == storefrontId)
            .OrderBy(x => x.SourcePath)
            .ToListAsync(ct);

    public Task<StorefrontRedirect?> GetBySourcePathAsync(Guid storefrontId, string sourcePath, CancellationToken ct = default)
    {
        var cleanPath = sourcePath.Trim().ToLowerInvariant();
        if (!cleanPath.StartsWith('/'))
            cleanPath = "/" + cleanPath;

        return db.Redirects
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(x => x.StorefrontId == storefrontId && x.SourcePath == cleanPath, ct);
    }

    public Task<StorefrontRedirect?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        db.Redirects.SingleOrDefaultAsync(x => x.Id == id, ct);

    public void Add(StorefrontRedirect redirect) => db.Redirects.Add(redirect);

    public void Delete(StorefrontRedirect redirect) => db.Redirects.Remove(redirect);

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}

internal sealed class StorefrontPolicyRepository(StorefrontDbContext db) : IStorefrontPolicyRepository
{
    public async Task<IReadOnlyList<StorefrontPolicy>> ListByStorefrontIdAsync(Guid storefrontId, CancellationToken ct = default) =>
        await db.Policies
            .IgnoreQueryFilters()
            .Where(x => x.StorefrontId == storefrontId)
            .OrderBy(x => x.Type)
            .ToListAsync(ct);

    public Task<StorefrontPolicy?> GetByTypeAsync(Guid storefrontId, PolicyType type, CancellationToken ct = default) =>
        db.Policies
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(x => x.StorefrontId == storefrontId && x.Type == type, ct);

    public Task<StorefrontPolicy?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        db.Policies.SingleOrDefaultAsync(x => x.Id == id, ct);

    public void Add(StorefrontPolicy policy) => db.Policies.Add(policy);

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}

// ---------- Cache Service Implementation (F4-BE-02) ----------

public sealed class StorefrontDistributedCacheService(
    IDistributedCache distributedCache,
    ILogger<StorefrontDistributedCacheService> logger) : IStorefrontCacheService
{
    private static readonly ConcurrentDictionary<string, byte> TrackedKeys = new();

    public async Task<T?> GetAsync<T>(string key, CancellationToken ct = default)
    {
        try
        {
            var bytes = await distributedCache.GetAsync(key, ct);
            if (bytes is null || bytes.Length == 0)
                return default;

            return JsonSerializer.Deserialize<T>(bytes);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Falha ao obter chave de cache '{Key}'", key);
            return default;
        }
    }

    public async Task SetAsync<T>(string key, T value, TimeSpan? ttl = null, CancellationToken ct = default)
    {
        try
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(value);
            var options = new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = ttl ?? TimeSpan.FromMinutes(10)
            };
            await distributedCache.SetAsync(key, bytes, options, ct);
            TrackedKeys.TryAdd(key, 0);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Falha ao gravar chave de cache '{Key}'", key);
        }
    }

    public async Task InvalidateAsync(string key, CancellationToken ct = default)
    {
        try
        {
            await distributedCache.RemoveAsync(key, ct);
            TrackedKeys.TryRemove(key, out _);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Falha ao invalidar chave de cache '{Key}'", key);
        }
    }

    public async Task InvalidateStorefrontAsync(Guid storefrontId, string primaryDomain, string? customDomain = null, CancellationToken ct = default)
    {
        try
        {
            var keysToRemove = TrackedKeys.Keys
                .Where(k => k.Contains(storefrontId.ToString(), StringComparison.OrdinalIgnoreCase) ||
                            (!string.IsNullOrEmpty(primaryDomain) && k.Contains(primaryDomain, StringComparison.OrdinalIgnoreCase)) ||
                            (!string.IsNullOrEmpty(customDomain) && k.Contains(customDomain, StringComparison.OrdinalIgnoreCase)))
                .ToList();

            foreach (var k in keysToRemove)
            {
                await InvalidateAsync(k, ct);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Falha ao invalidar cache da vitrine {StorefrontId}", storefrontId);
        }
    }
}

// ---------- Module Definition & Endpoints ----------

public sealed class StorefrontModule : IModule, IModuleMigrator
{
    public string Code => StorefrontModuleInfo.Code;
    public string Name => StorefrontModuleInfo.Name;
    public bool IsCore => true;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<StorefrontDbContext>(StorefrontModuleInfo.Schema, sp => sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString);

        services.AddDistributedMemoryCache();

        services.AddScoped<IStorefrontRepository, StorefrontRepository>();
        services.AddScoped<IStorefrontThemeRepository, StorefrontThemeRepository>();
        services.AddScoped<IStorefrontPageRepository, StorefrontPageRepository>();
        services.AddScoped<IStorefrontMenuRepository, StorefrontMenuRepository>();
        services.AddScoped<IStorefrontBannerRepository, StorefrontBannerRepository>();
        services.AddScoped<IStorefrontRedirectRepository, StorefrontRedirectRepository>();
        services.AddScoped<IStorefrontPolicyRepository, StorefrontPolicyRepository>();

        services.AddSingleton<IStorefrontCacheService, StorefrontDistributedCacheService>();
        services.AddScoped<IStorefrontHostResolver, StorefrontHostResolver>();
        services.AddScoped<IStorefrontLinks, StorefrontLinks>();
        services.AddScoped<IStorefrontDomainIndex, StorefrontDomainIndex>();
        services.AddScoped<ITenantHostResolver, StorefrontTenantHostResolver>();

        // Use Cases - Public
        services.AddScoped<GetPublicStoreQueryHandler>();
        services.AddScoped<GetPublicPageQueryHandler>();
        services.AddScoped<GetPublicPolicyQueryHandler>();
        services.AddScoped<GetPublicRedirectQueryHandler>();

        // Use Cases - Backoffice
        services.AddScoped<SaveStorefrontConfigCommandHandler>();
        services.AddScoped<PublishStorefrontCommandHandler>();
        services.AddScoped<SaveStorefrontThemeCommandHandler>();
        services.AddScoped<SaveStorefrontPageCommandHandler>();
        services.AddScoped<SaveStorefrontMenuCommandHandler>();
        services.AddScoped<SaveStorefrontBannerCommandHandler>();
        services.AddScoped<SaveStorefrontRedirectCommandHandler>();
        services.AddScoped<SaveStorefrontPolicyCommandHandler>();
    }

    public async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        await services.GetRequiredService<StorefrontDbContext>().Database.MigrateAsync(cancellationToken);

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        // ==========================================
        // 1. API PÚBLICA (F4-BE-02)
        // ==========================================
        var pub = endpoints.MapGroup("/public/storefront")
            .WithTags("Storefront - Public");

        // Helper para resolver host
        static string ResolveHost(HttpContext ctx)
        {
            // Mesmo critério do TenantResolutionMiddleware: 1º valor do X-Forwarded-Host, sem porta.
            var forwarded = ctx.Request.Headers["X-Forwarded-Host"].ToString().Split(',')[0].Trim();
            return string.IsNullOrEmpty(forwarded) ? ctx.Request.Host.Host : forwarded.Split(':')[0];
        }

        pub.MapGet("", async (HttpContext ctx, GetPublicStoreQueryHandler handler, CancellationToken ct) =>
        {
            var host = ResolveHost(ctx);
            var result = await handler.HandleAsync(host, ct);
            return result.ToHttp();
        })
            .WithName("PublicStorefront").Produces<StorefrontPublicDto>().ProducesProblem(404);

        pub.MapGet("/pages/{slug}", async (string slug, HttpContext ctx, GetPublicPageQueryHandler handler, CancellationToken ct) =>
        {
            var host = ResolveHost(ctx);
            var result = await handler.HandleAsync(host, slug, ct);
            return result.ToHttp();
        })
            .WithName("PublicStorefrontPage").Produces<StorefrontPagePublicDto>().ProducesProblem(404);

        pub.MapGet("/policies", async (HttpContext ctx, GetPublicPolicyQueryHandler handler, CancellationToken ct) =>
        {
            var host = ResolveHost(ctx);
            var result = await handler.ListAsync(host, ct);
            return result.ToHttp();
        })
            .WithName("PublicStorefrontPolicies").Produces<List<StorefrontPolicyPublicDto>>().ProducesProblem(404);

        pub.MapGet("/policies/{type}", async (string type, HttpContext ctx, GetPublicPolicyQueryHandler handler, CancellationToken ct) =>
        {
            var host = ResolveHost(ctx);
            var result = await handler.HandleAsync(host, type, ct);
            return result.ToHttp();
        })
            .WithName("PublicStorefrontPolicy").Produces<StorefrontPolicyPublicDto>().ProducesProblem(404);

        pub.MapGet("/redirects", async (string path, HttpContext ctx, GetPublicRedirectQueryHandler handler, CancellationToken ct) =>
        {
            var host = ResolveHost(ctx);
            var result = await handler.HandleAsync(host, path, ct);
            return result.ToHttp();
        })
            .WithName("PublicStorefrontRedirect").Produces<StorefrontRedirectDto>().ProducesProblem(404);

        // ==========================================
        // 2. BACKOFFICE ADMIN (F4-BE-01)
        // ==========================================
        var admin = endpoints.MapGroup("/storefront")
            .WithTags("Storefront - Admin")
            .RequirePermission(StorefrontPermissions.Manage);

        // Excluir conteúdo também limpa o cache da loja (antes a página apagada seguia no ar até o cache vencer).
        static async Task InvalidateAsync(IStorefrontRepository sfRepo, IStorefrontCacheService cache, CancellationToken ct)
        {
            if (await sfRepo.GetCurrentAsync(ct) is { } sf)
            {
                await cache.InvalidateStorefrontAsync(sf.Id, sf.PrimaryDomain, sf.CustomDomain, ct);
            }
        }

        // Resposta tipada para o painel (sem expor entidades de domínio).
        static IResult Ok<T, TDto>(Result<T> result, Func<T, TDto> map) => result.IsSuccess ? Results.Ok(map(result.Value)) : result.ToHttp();

        // Configuração geral
        admin.MapGet("", async (IStorefrontRepository repo, CancellationToken ct) =>
        {
            var sf = await repo.GetCurrentAsync(ct);
            return sf is null ? Results.NotFound() : Results.Ok(sf.ToAdminDto());
        }).WithName("GetStorefrontAdmin").Produces<StorefrontAdminDto>().ProducesProblem(404);

        admin.MapPut("", async (SaveStorefrontConfigRequest req, SaveStorefrontConfigCommandHandler handler, CancellationToken ct) =>
            Ok(await handler.HandleAsync(req, ct), sf => sf.ToAdminDto()))
            .WithName("SaveStorefrontAdmin").Produces<StorefrontAdminDto>().ProducesValidationProblem();

        admin.MapPost("/publish", async (PublishStorefrontCommandHandler handler, CancellationToken ct) =>
        {
            var result = await handler.PublishAsync(ct);
            return result.ToHttp();
        }).WithName("PublishStorefront").Produces(StatusCodes.Status204NoContent);

        admin.MapPost("/unpublish", async (PublishStorefrontCommandHandler handler, CancellationToken ct) =>
        {
            var result = await handler.UnpublishAsync(ct);
            return result.ToHttp();
        }).WithName("UnpublishStorefront").Produces(StatusCodes.Status204NoContent);

        admin.MapPost("/maintenance", async (SetStorefrontMaintenanceRequest req, PublishStorefrontCommandHandler handler, CancellationToken ct) =>
        {
            var result = await handler.SetMaintenanceAsync(req.Message, ct);
            return result.ToHttp();
        }).WithName("SetStorefrontMaintenance").Produces(StatusCodes.Status204NoContent);

        // Tema
        admin.MapGet("/theme", async (IStorefrontRepository sfRepo, IStorefrontThemeRepository themeRepo, CancellationToken ct) =>
        {
            var sf = await sfRepo.GetCurrentAsync(ct);
            if (sf is null) return Results.NotFound();
            var theme = await themeRepo.GetByStorefrontIdAsync(sf.Id, ct);
            return theme is null ? Results.NotFound() : Results.Ok(theme.ToAdminDto());
        }).WithName("GetStorefrontTheme").Produces<StorefrontThemeAdminDto>().ProducesProblem(404);

        admin.MapPut("/theme", async (SaveStorefrontThemeRequest req, SaveStorefrontThemeCommandHandler handler, CancellationToken ct) =>
            Ok(await handler.HandleAsync(req, ct), t => t.ToAdminDto()))
            .WithName("SaveStorefrontTheme").Produces<StorefrontThemeAdminDto>().ProducesValidationProblem();

        // Páginas e Blocos
        admin.MapGet("/pages", async (IStorefrontRepository sfRepo, IStorefrontPageRepository pageRepo, CancellationToken ct) =>
        {
            var sf = await sfRepo.GetCurrentAsync(ct);
            if (sf is null) return Results.Ok(Array.Empty<StorefrontPageAdminDto>());
            var pages = await pageRepo.ListByStorefrontIdAsync(sf.Id, ct);
            return Results.Ok(pages.Select(p => p.ToAdminDto()).ToList());
        }).WithName("ListStorefrontPages").Produces<List<StorefrontPageAdminDto>>();

        admin.MapGet("/pages/{id:guid}", async (Guid id, IStorefrontPageRepository pageRepo, CancellationToken ct) =>
        {
            var page = await pageRepo.GetByIdAsync(id, ct);
            return page is null ? Results.NotFound() : Results.Ok(page.ToAdminDto());
        }).WithName("GetStorefrontPage").Produces<StorefrontPageAdminDto>().ProducesProblem(404);

        admin.MapPost("/pages", async (SaveStorefrontPageRequest req, SaveStorefrontPageCommandHandler handler, CancellationToken ct) =>
            Ok(await handler.HandleAsync(null, req, ct), p => p.ToAdminDto()))
            .WithName("CreateStorefrontPage").Produces<StorefrontPageAdminDto>().ProducesValidationProblem();

        admin.MapPut("/pages/{id:guid}", async (Guid id, SaveStorefrontPageRequest req, SaveStorefrontPageCommandHandler handler, CancellationToken ct) =>
            Ok(await handler.HandleAsync(id, req, ct), p => p.ToAdminDto()))
            .WithName("UpdateStorefrontPage").Produces<StorefrontPageAdminDto>().ProducesValidationProblem();

        admin.MapDelete("/pages/{id:guid}", async (Guid id, IStorefrontRepository sfRepo, IStorefrontPageRepository pageRepo, IStorefrontCacheService cache, CancellationToken ct) =>
        {
            var page = await pageRepo.GetByIdAsync(id, ct);
            if (page is null) return Results.NotFound();
            pageRepo.Delete(page);
            await pageRepo.SaveChangesAsync(ct);
            await InvalidateAsync(sfRepo, cache, ct);
            return Results.NoContent();
        }).WithName("DeleteStorefrontPage").Produces(StatusCodes.Status204NoContent);

        // Menus
        admin.MapGet("/menus", async (IStorefrontRepository sfRepo, IStorefrontMenuRepository menuRepo, CancellationToken ct) =>
        {
            var sf = await sfRepo.GetCurrentAsync(ct);
            if (sf is null) return Results.Ok(Array.Empty<StorefrontMenuAdminDto>());
            var menus = await menuRepo.ListByStorefrontIdAsync(sf.Id, ct);
            return Results.Ok(menus.Select(m => m.ToAdminDto()).ToList());
        }).WithName("ListStorefrontMenus").Produces<List<StorefrontMenuAdminDto>>();

        admin.MapPut("/menus", async (SaveStorefrontMenuRequest req, SaveStorefrontMenuCommandHandler handler, CancellationToken ct) =>
            Ok(await handler.HandleAsync(null, req, ct), m => m.ToAdminDto()))
            .WithName("SaveStorefrontMenu").Produces<StorefrontMenuAdminDto>().ProducesValidationProblem();

        admin.MapDelete("/menus/{id:guid}", async (Guid id, IStorefrontRepository sfRepo, IStorefrontMenuRepository menuRepo, IStorefrontCacheService cache, CancellationToken ct) =>
        {
            var menu = await menuRepo.GetByIdAsync(id, ct);
            if (menu is null) return Results.NotFound();
            menuRepo.Delete(menu);
            await menuRepo.SaveChangesAsync(ct);
            await InvalidateAsync(sfRepo, cache, ct);
            return Results.NoContent();
        }).WithName("DeleteStorefrontMenu").Produces(StatusCodes.Status204NoContent);

        // Banners
        admin.MapGet("/banners", async (IStorefrontRepository sfRepo, IStorefrontBannerRepository bannerRepo, CancellationToken ct) =>
        {
            var sf = await sfRepo.GetCurrentAsync(ct);
            if (sf is null) return Results.Ok(Array.Empty<StorefrontBannerAdminDto>());
            var banners = await bannerRepo.ListByStorefrontIdAsync(sf.Id, activeOnly: false, ct);
            return Results.Ok(banners.Select(b => b.ToAdminDto()).ToList());
        }).WithName("ListStorefrontBanners").Produces<List<StorefrontBannerAdminDto>>();

        admin.MapPost("/banners", async (SaveStorefrontBannerRequest req, SaveStorefrontBannerCommandHandler handler, CancellationToken ct) =>
            Ok(await handler.HandleAsync(null, req, ct), b => b.ToAdminDto()))
            .WithName("CreateStorefrontBanner").Produces<StorefrontBannerAdminDto>().ProducesValidationProblem();

        admin.MapPut("/banners/{id:guid}", async (Guid id, SaveStorefrontBannerRequest req, SaveStorefrontBannerCommandHandler handler, CancellationToken ct) =>
            Ok(await handler.HandleAsync(id, req, ct), b => b.ToAdminDto()))
            .WithName("UpdateStorefrontBanner").Produces<StorefrontBannerAdminDto>().ProducesValidationProblem();

        admin.MapDelete("/banners/{id:guid}", async (Guid id, IStorefrontRepository sfRepo, IStorefrontBannerRepository bannerRepo, IStorefrontCacheService cache, CancellationToken ct) =>
        {
            var banner = await bannerRepo.GetByIdAsync(id, ct);
            if (banner is null) return Results.NotFound();
            bannerRepo.Delete(banner);
            await bannerRepo.SaveChangesAsync(ct);
            await InvalidateAsync(sfRepo, cache, ct);
            return Results.NoContent();
        }).WithName("DeleteStorefrontBanner").Produces(StatusCodes.Status204NoContent);

        // Redirecionamentos
        admin.MapGet("/redirects", async (IStorefrontRepository sfRepo, IStorefrontRedirectRepository redirectRepo, CancellationToken ct) =>
        {
            var sf = await sfRepo.GetCurrentAsync(ct);
            if (sf is null) return Results.Ok(Array.Empty<StorefrontRedirectAdminDto>());
            var redirects = await redirectRepo.ListByStorefrontIdAsync(sf.Id, ct);
            return Results.Ok(redirects.Select(r => r.ToAdminDto()).ToList());
        }).WithName("ListStorefrontRedirects").Produces<List<StorefrontRedirectAdminDto>>();

        admin.MapPost("/redirects", async (SaveStorefrontRedirectRequest req, SaveStorefrontRedirectCommandHandler handler, CancellationToken ct) =>
            Ok(await handler.HandleAsync(null, req, ct), r => r.ToAdminDto()))
            .WithName("CreateStorefrontRedirect").Produces<StorefrontRedirectAdminDto>().ProducesValidationProblem();

        admin.MapDelete("/redirects/{id:guid}", async (Guid id, IStorefrontRepository sfRepo, IStorefrontRedirectRepository redirectRepo, IStorefrontCacheService cache, CancellationToken ct) =>
        {
            var redirect = await redirectRepo.GetByIdAsync(id, ct);
            if (redirect is null) return Results.NotFound();
            redirectRepo.Delete(redirect);
            await redirectRepo.SaveChangesAsync(ct);
            await InvalidateAsync(sfRepo, cache, ct);
            return Results.NoContent();
        }).WithName("DeleteStorefrontRedirect").Produces(StatusCodes.Status204NoContent);

        // Políticas
        admin.MapGet("/policies", async (IStorefrontRepository sfRepo, IStorefrontPolicyRepository policyRepo, CancellationToken ct) =>
        {
            var sf = await sfRepo.GetCurrentAsync(ct);
            if (sf is null) return Results.Ok(Array.Empty<StorefrontPolicyAdminDto>());
            var policies = await policyRepo.ListByStorefrontIdAsync(sf.Id, ct);
            return Results.Ok(policies.Select(p => p.ToAdminDto()).ToList());
        }).WithName("ListStorefrontPolicies").Produces<List<StorefrontPolicyAdminDto>>();

        admin.MapPut("/policies", async (SaveStorefrontPolicyRequest req, SaveStorefrontPolicyCommandHandler handler, CancellationToken ct) =>
            Ok(await handler.HandleAsync(req, ct), p => p.ToAdminDto()))
            .WithName("SaveStorefrontPolicy").Produces<StorefrontPolicyAdminDto>().ProducesValidationProblem();

        admin.MapPost("/policies/generate-defaults", async (GenerateDefaultPoliciesRequest req, SaveStorefrontPolicyCommandHandler handler, CancellationToken ct) =>
            Ok(await handler.GenerateDefaultsAsync(req.CompanyName, req.Cnpj, req.Email, ct), list => list.Select(p => p.ToAdminDto()).ToList()))
            .WithName("GenerateStorefrontPolicies").Produces<List<StorefrontPolicyAdminDto>>().ProducesValidationProblem();
    }
}

/// <summary>
/// Resolve o tenant de requisições públicas pelo host usando só o índice global de domínios
/// (sem ler dados de outras empresas). Depois disso o RLS estrito vale normalmente.
/// </summary>
internal sealed class StorefrontTenantHostResolver(
    IStorefrontDomainIndex domains,
    IServiceProvider serviceProvider) : ITenantHostResolver
{
    public async Task<Guid?> ResolveAsync(string host, CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(host) && await domains.FindTenantAsync(host, cancellationToken) is { } tenantId)
            return tenantId;

        var otherResolvers = serviceProvider.GetServices<ITenantHostResolver>();
        foreach (var other in otherResolvers)
        {
            if (other is StorefrontTenantHostResolver) continue;
            var t = await other.ResolveAsync(host, cancellationToken);
            if (t.HasValue) return t;
        }

        return null;
    }
}
