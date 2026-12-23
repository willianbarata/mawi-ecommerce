using DnsClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Mawi.Application.Abstractions;
using Mawi.Application.Pagination;
using Mawi.Infrastructure;
using Mawi.Infrastructure.Persistence;
using Mawi.Modules.Platform.Application.Tenants;
using Mawi.Modules.Platform.Contracts;
using Mawi.Modules.Platform.Domain.Tenants;
using Mawi.SharedKernel.Results;

namespace Mawi.Modules.Platform.Infrastructure.Persistence;

public sealed class PlatformDbContext(DbContextOptions<PlatformDbContext> options, IServiceProvider services)
    : ModuleDbContext(options, services)
{
    public override string Schema => PlatformModuleInfo.Schema;

    public DbSet<Tenant> Tenants => Set<Tenant>();

    public DbSet<TenantDomain> Domains => Set<TenantDomain>();
}

internal sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> b)
    {
        b.ToTable("tenants");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(120);
        b.Property(x => x.LegalName).HasMaxLength(160);
        b.Property(x => x.Document).HasMaxLength(14);
        b.Property(x => x.Slug).HasMaxLength(40);
        b.Property(x => x.ProfileCode).HasMaxLength(40);
        b.Property(x => x.PlanCode).HasMaxLength(40);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(x => x.Slug).IsUnique();
        b.HasIndex(x => x.Status);
        b.HasMany(x => x.Modules).WithOne().HasForeignKey(m => m.TenantRef).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Modules).HasField("_modules").AutoInclude();
        b.HasMany(x => x.Domains).WithOne().HasForeignKey(d => d.TenantRef).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Domains).HasField("_domains").AutoInclude();
        b.Property<uint>("xmin").HasColumnName("xmin").HasColumnType("xid").ValueGeneratedOnAddOrUpdate().IsConcurrencyToken();
    }
}

internal sealed class TenantModuleConfiguration : IEntityTypeConfiguration<TenantModule>
{
    public void Configure(EntityTypeBuilder<TenantModule> b)
    {
        b.ToTable("tenant_modules");
        b.HasKey(x => new { x.TenantRef, x.Code });
        b.Property(x => x.TenantRef).HasColumnName("tenant_ref");
        b.Property(x => x.Code).HasMaxLength(40);
        b.Property(x => x.Origin).HasMaxLength(20);
    }
}

internal sealed class TenantDomainConfiguration : IEntityTypeConfiguration<TenantDomain>
{
    public void Configure(EntityTypeBuilder<TenantDomain> b)
    {
        b.ToTable("tenant_domains");
        b.HasKey(x => x.Id);
        b.Property(x => x.TenantRef).HasColumnName("tenant_ref");
        b.Property(x => x.Host).HasMaxLength(253);
        b.Property(x => x.VerificationToken).HasMaxLength(64);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
        b.HasIndex(x => x.Host).IsUnique();
    }
}

internal sealed class TenantRepository(PlatformDbContext db) : ITenantRepository
{
    public Task<Tenant?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Tenants.SingleOrDefaultAsync(t => t.Id == id, cancellationToken);

    public Task<bool> SlugExistsAsync(string slug, CancellationToken cancellationToken) =>
        db.Tenants.AnyAsync(t => t.Slug == slug, cancellationToken);

    public Task<bool> HostInUseAsync(string host, CancellationToken cancellationToken) =>
        db.Domains.AnyAsync(d => d.Host == host && d.Status == DomainStatus.Verified, cancellationToken);

    public async Task<PagedResult<Tenant>> SearchAsync(string? search, TenantStatus? status, PageRequest page, CancellationToken cancellationToken)
    {
        var query = db.Tenants.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(t => EF.Functions.ILike(t.Name, term) || EF.Functions.ILike(t.Slug, term));
        }

        if (status is not null)
        {
            query = query.Where(t => t.Status == status);
        }

        var total = await query.LongCountAsync(cancellationToken);
        var items = await query.OrderByDescending(t => t.CreatedAt).Skip(page.Skip).Take(page.SafePageSize).ToListAsync(cancellationToken);
        return new PagedResult<Tenant>(items, page.SafePage, page.SafePageSize, total);
    }

    public async Task<IReadOnlyList<Tenant>> GetForDunningAsync(CancellationToken cancellationToken) =>
        await db.Tenants.Where(t => t.Status != TenantStatus.Canceled && (t.PastDueSince != null || t.Status == TenantStatus.Trial)).ToListAsync(cancellationToken);

    public void Add(Tenant tenant) => db.Tenants.Add(tenant);

    public void Remove(Tenant tenant) => db.Tenants.Remove(tenant);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

/// <summary>
/// Leituras quentes da plataforma, com cache em memória (5 min) e invalidação explícita:
/// módulos ativos (RequireModule), status (guarda de acesso), host → tenant e nomes.
/// </summary>
internal sealed class TenantServices(PlatformDbContext db, ITenantContext context, IMemoryCache cache, PlatformHostOptions hostOptions)
    : IModuleAccess, ITenantHostResolver, ITenantDirectory, ITenantAccessGuard, ITenantCache
{
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(5);

    private sealed record Snapshot(TenantStatus Status, string[] Modules, bool AllowsWrites, bool IsAccessible);

    /// <summary>Tenant sem cadastro na plataforma (testes/dados legados) não é bloqueado, como em <see cref="CheckAsync"/>.</summary>
    public async Task<bool> IsEnabledAsync(string moduleCode, CancellationToken cancellationToken = default) =>
        ModuleCodes.Core.Contains(moduleCode) ||
        (context.TenantId is { } id && (await GetSnapshotAsync(id, cancellationToken))?.Modules.Contains(moduleCode) != false);

    public async Task<IReadOnlyCollection<string>> GetEnabledAsync(CancellationToken cancellationToken = default)
    {
        var commercial = context.TenantId is { } id ? (await GetSnapshotAsync(id, cancellationToken))?.Modules ?? [] : [];
        return [.. ModuleCodes.Core, .. commercial];
    }

    public async Task<Error?> CheckAsync(Guid tenantId, bool isWrite, CancellationToken cancellationToken = default)
    {
        var snapshot = await GetSnapshotAsync(tenantId, cancellationToken);
        if (snapshot is null)
        {
            return null; // tenant sem cadastro na plataforma (ex.: testes/dados legados): sem bloqueio de status.
        }

        if (!snapshot.IsAccessible)
        {
            return TenantErrors.Suspended;
        }

        return isWrite && !snapshot.AllowsWrites ? TenantErrors.ReadOnly : null;
    }

    public async Task<Guid?> ResolveAsync(string host, CancellationToken cancellationToken = default)
    {
        var normalized = host.ToLowerInvariant().TrimEnd('.');
        if (normalized.StartsWith("www.", StringComparison.Ordinal))
        {
            normalized = normalized[4..];
        }

        return await cache.GetOrCreateAsync($"platform:host:{normalized}", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = Ttl;
            var suffix = "." + hostOptions.PlatformDomain;
            if (normalized.EndsWith(suffix, StringComparison.Ordinal))
            {
                var slug = normalized[..^suffix.Length];
                return await db.Tenants.Where(t => t.Slug == slug).Select(t => (Guid?)t.Id).FirstOrDefaultAsync(cancellationToken);
            }

            return await db.Domains.Where(d => d.Host == normalized && d.Status == DomainStatus.Verified)
                .Select(d => (Guid?)d.TenantRef).FirstOrDefaultAsync(cancellationToken);
        });
    }

    public async Task<IReadOnlyDictionary<Guid, string>> GetNamesAsync(IEnumerable<Guid> tenantIds, CancellationToken cancellationToken = default)
    {
        var ids = tenantIds.Distinct().ToList();
        return await db.Tenants.AsNoTracking().Where(t => ids.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Name, cancellationToken);
    }

    public void Invalidate(Guid tenantId) => cache.Remove($"platform:tenant:{tenantId}");

    private Task<Snapshot?> GetSnapshotAsync(Guid tenantId, CancellationToken cancellationToken) =>
        cache.GetOrCreateAsync($"platform:tenant:{tenantId}", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = Ttl;
            var tenant = await db.Tenants.AsNoTracking().SingleOrDefaultAsync(t => t.Id == tenantId, cancellationToken);
            return tenant is null
                ? null
                : new Snapshot(tenant.Status, tenant.Modules.Where(m => m.Enabled).Select(m => m.Code).ToArray(), tenant.AllowsWrites, tenant.IsAccessible);
        });
}

public sealed class PlatformHostOptions
{
    public const string Section = "Platform";

    /// <summary>Domínio dos subdomínios das lojas (ex.: mawi.app → pizzaria.mawi.app).</summary>
    public string PlatformDomain { get; set; } = "mawi.app";
}

/// <summary>Consulta TXT real via DnsClient (licença Apache 2.0).</summary>
internal sealed class DnsTxtVerifier : IDnsVerifier
{
    private static readonly LookupClient Client = new(new LookupClientOptions { UseCache = false, Timeout = TimeSpan.FromSeconds(5) });

    public async Task<bool> HasTxtRecordAsync(string name, string expectedValue, CancellationToken cancellationToken)
    {
        try
        {
            var result = await Client.QueryAsync(name, QueryType.TXT, cancellationToken: cancellationToken);
            return result.Answers.TxtRecords().SelectMany(r => r.Text).Any(t => string.Equals(t.Trim(), expectedValue, StringComparison.Ordinal));
        }
        catch (DnsResponseException)
        {
            return false;
        }
    }
}

internal sealed class PlatformDbContextDesignFactory : IDesignTimeDbContextFactory<PlatformDbContext>
{
    public PlatformDbContext CreateDbContext(string[] args)
    {
        var services = new ServiceCollection().AddMawiInfrastructure().BuildServiceProvider();
        var options = new DbContextOptionsBuilder<PlatformDbContext>()
            .UseNpgsql("Host=localhost;Database=mawi", o => o.MigrationsHistoryTable("__ef_migrations_history", PlatformModuleInfo.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        return new PlatformDbContext(options, services);
    }
}
