using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using Mawi.Application.Abstractions;
using Mawi.Application.Pagination;
using Mawi.Infrastructure;
using Mawi.Infrastructure.MultiTenancy;
using Mawi.Infrastructure.Persistence;
using Mawi.Modules.Template.Application.Items;
using Mawi.Modules.Template.Contracts;
using Mawi.Modules.Template.Domain.Items;
using Mawi.SharedKernel.ValueObjects;

namespace Mawi.Modules.Template.Infrastructure.Persistence;

public sealed class TemplateDbContext(DbContextOptions<TemplateDbContext> options, IServiceProvider services)
    : ModuleDbContext(options, services)
{
    public override string Schema => TemplateModuleInfo.Schema;

    public DbSet<TemplateItem> Items => Set<TemplateItem>();
}

internal sealed class TemplateItemConfiguration : IEntityTypeConfiguration<TemplateItem>
{
    public void Configure(EntityTypeBuilder<TemplateItem> builder)
    {
        builder.ToTable("items");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasConversion(id => id.Value, value => new TemplateItemId(value));
        builder.Property(x => x.Name).HasMaxLength(TemplateItem.NameMaxLength).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(2000);
        builder.Property(x => x.Price).HasConversion(m => m.Amount, v => Money.Brl(v)).HasPrecision(18, 4);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        builder.HasIndex(x => new { x.TenantId, x.Name }).IsUnique();
    }
}

internal sealed class TemplateItemRepository(TemplateDbContext db) : ITemplateItemRepository
{
    public Task<TemplateItem?> GetAsync(TemplateItemId id, CancellationToken cancellationToken) =>
        db.Items.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

    public Task<bool> NameExistsAsync(string name, TemplateItemId? exceptId, CancellationToken cancellationToken) =>
        db.Items.AnyAsync(x => x.Name.ToLower() == name.ToLower() && (exceptId == null || x.Id != exceptId), cancellationToken);

    public void Add(TemplateItem item) => db.Items.Add(item);

    public void Remove(TemplateItem item) => db.Items.Remove(item);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

internal sealed class TemplateItemQueries(TemplateDbContext db) : ITemplateItemQueries
{
    public Task<TemplateItemDto?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Items.AsNoTracking()
            .Where(x => x.Id == new TemplateItemId(id))
            .Select(x => new TemplateItemDto(x.Id.Value, x.Name, x.Description, x.Price.Amount, x.Status.ToString()))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<PagedResult<TemplateItemDto>> ListAsync(string? search, PageRequest page, CancellationToken cancellationToken)
    {
        var query = db.Items.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(x => EF.Functions.ILike(x.Name, term));
        }

        var total = await query.LongCountAsync(cancellationToken);
        var items = await query
            .OrderBy(x => x.Name)
            .Skip(page.Skip)
            .Take(page.SafePageSize)
            .Select(x => new TemplateItemDto(x.Id.Value, x.Name, x.Description, x.Price.Amount, x.Status.ToString()))
            .ToListAsync(cancellationToken);

        return new PagedResult<TemplateItemDto>(items, page.SafePage, page.SafePageSize, total);
    }
}

/// <summary>Fábrica usada pelo "dotnet ef migrations add" (sem tenant, só gera o modelo).</summary>
internal sealed class TemplateDbContextDesignFactory : IDesignTimeDbContextFactory<TemplateDbContext>
{
    public TemplateDbContext CreateDbContext(string[] args)
    {
        var services = new ServiceCollection().AddMawiInfrastructure().BuildServiceProvider();
        var options = new DbContextOptionsBuilder<TemplateDbContext>()
            .UseNpgsql("Host=localhost;Database=mawi", o => o.MigrationsHistoryTable("__ef_migrations_history", TemplateModuleInfo.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        return new TemplateDbContext(options, services);
    }
}
