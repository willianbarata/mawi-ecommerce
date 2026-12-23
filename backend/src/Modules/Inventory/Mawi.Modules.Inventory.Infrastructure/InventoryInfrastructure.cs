using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Mawi.Application;
using Mawi.Application.Messaging;
using Mawi.Application.Pagination;
using Mawi.Infrastructure;
using Mawi.Infrastructure.Outbox;
using Mawi.Infrastructure.Persistence;
using Mawi.Modules.Inventory.Application;
using Mawi.Modules.Inventory.Contracts;
using Mawi.Modules.Inventory.Domain;
using Mawi.SharedKernel.ValueObjects;
using Mawi.Web.Modules;

namespace Mawi.Modules.Inventory.Infrastructure;

public sealed class InventoryDbContext(DbContextOptions<InventoryDbContext> options, IServiceProvider services) : ModuleDbContext(options, services)
{
    public override string Schema => InventoryModuleInfo.Schema;

    public DbSet<StockLocation> Locations => Set<StockLocation>();

    public DbSet<StockItem> StockItems => Set<StockItem>();

    public DbSet<StockMovement> Movements => Set<StockMovement>();

    public DbSet<Lot> Lots => Set<Lot>();

    public DbSet<SerialNumber> Serials => Set<SerialNumber>();

    public DbSet<Supplier> Suppliers => Set<Supplier>();

    public DbSet<SupplierItemLink> SupplierLinks => Set<SupplierItemLink>();

    public DbSet<PurchaseEntry> PurchaseEntries => Set<PurchaseEntry>();

    public DbSet<InventoryCount> Counts => Set<InventoryCount>();
}

internal sealed class StockLocationConfiguration : IEntityTypeConfiguration<StockLocation>
{
    public void Configure(EntityTypeBuilder<StockLocation> b)
    {
        b.ToTable("locations");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(80);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
    }
}

internal sealed class StockItemConfiguration : IEntityTypeConfiguration<StockItem>
{
    public void Configure(EntityTypeBuilder<StockItem> b)
    {
        b.ToTable("stock_items");
        b.HasKey(x => x.Id);
        b.Property(x => x.OnHand).HasPrecision(18, 3);
        b.Property(x => x.Reserved).HasPrecision(18, 3);
        b.Property(x => x.Minimum).HasPrecision(18, 3);
        b.Property(x => x.Maximum).HasPrecision(18, 3);
        b.Property(x => x.AverageCost).HasPrecision(18, 4);
        b.Property(x => x.Bin).HasMaxLength(60);
        b.Ignore(x => x.Available);
        b.Ignore(x => x.IsBelowMinimum);

        // Um saldo por item/variante/local (variante nula conta como valor — PG 15+).
        b.HasIndex(x => new { x.TenantId, x.ItemId, x.VariantId, x.LocationId }).IsUnique().AreNullsDistinct(false);
        b.HasIndex(x => new { x.TenantId, x.LocationId });
    }
}

internal sealed class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> b)
    {
        b.ToTable("movements");
        b.HasKey(x => x.Id);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.Quantity).HasPrecision(18, 3);
        b.Property(x => x.UnitCost).HasPrecision(18, 4);
        b.Property(x => x.BalanceAfter).HasPrecision(18, 3);
        b.Property(x => x.AverageCostAfter).HasPrecision(18, 4);
        b.Property(x => x.DocumentType).HasMaxLength(40);
        b.Property(x => x.Reason).HasMaxLength(300);
        b.Property(x => x.Serial).HasMaxLength(40);
        b.HasIndex(x => new { x.TenantId, x.ItemId, x.OccurredAt });
        b.HasIndex(x => new { x.TenantId, x.DocumentType, x.DocumentId });
    }
}

internal sealed class LotConfiguration : IEntityTypeConfiguration<Lot>
{
    public void Configure(EntityTypeBuilder<Lot> b)
    {
        b.ToTable("lots");
        b.HasKey(x => x.Id);
        b.Property(x => x.Number).HasMaxLength(40);
        b.Property(x => x.Quantity).HasPrecision(18, 3);
        b.HasIndex(x => new { x.TenantId, x.ItemId, x.VariantId, x.LocationId, x.Number }).IsUnique().AreNullsDistinct(false);
        b.HasIndex(x => new { x.TenantId, x.ExpiresOn });
    }
}

internal sealed class SerialNumberConfiguration : IEntityTypeConfiguration<SerialNumber>
{
    public void Configure(EntityTypeBuilder<SerialNumber> b)
    {
        b.ToTable("serial_numbers");
        b.HasKey(x => x.Id);
        b.Property(x => x.Serial).HasMaxLength(40);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(x => new { x.TenantId, x.ItemId, x.Serial }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.Serial });
    }
}

internal sealed class SupplierConfiguration : IEntityTypeConfiguration<Supplier>
{
    public void Configure(EntityTypeBuilder<Supplier> b)
    {
        b.ToTable("suppliers");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(160);
        b.Property(x => x.TradeName).HasMaxLength(160);
        b.Property(x => x.Document).HasMaxLength(14);
        b.Property(x => x.Phone).HasMaxLength(20);
        b.Property(x => x.Email).HasMaxLength(254);
        b.Property(x => x.ContactName).HasMaxLength(120);
        b.Property(x => x.Notes).HasMaxLength(2000);
        b.HasIndex(x => new { x.TenantId, x.Document }).IsUnique().HasFilter("document IS NOT NULL");
    }
}

internal sealed class SupplierItemLinkConfiguration : IEntityTypeConfiguration<SupplierItemLink>
{
    public void Configure(EntityTypeBuilder<SupplierItemLink> b)
    {
        b.ToTable("supplier_item_links");
        b.HasKey(x => x.Id);
        b.Property(x => x.SupplierCode).HasMaxLength(60);
        b.Property(x => x.Factor).HasPrecision(18, 4);
        b.HasIndex(x => new { x.TenantId, x.SupplierId, x.SupplierCode }).IsUnique();
    }
}

internal sealed class PurchaseEntryConfiguration : IEntityTypeConfiguration<PurchaseEntry>
{
    public void Configure(EntityTypeBuilder<PurchaseEntry> b)
    {
        b.ToTable("purchase_entries");
        b.HasKey(x => x.Id);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.InvoiceNumber).HasMaxLength(20);
        b.Property(x => x.InvoiceSeries).HasMaxLength(5);
        b.Property(x => x.AccessKey).HasMaxLength(44);
        b.Property(x => x.Freight).HasPrecision(18, 2);
        b.Property(x => x.OtherCosts).HasPrecision(18, 2);
        b.Property(x => x.Notes).HasMaxLength(2000);
        b.Ignore(x => x.ProductsTotal);
        b.Ignore(x => x.Total);
        b.Ignore(x => x.AllLinked);
        b.HasIndex(x => new { x.TenantId, x.AccessKey }).IsUnique().HasFilter("access_key IS NOT NULL AND status <> 'Cancelled'");

        b.OwnsMany(x => x.Lines, l =>
        {
            l.ToTable("purchase_entry_lines");
            l.WithOwner().HasForeignKey("PurchaseEntryId");
            l.HasKey(x => x.Id);
            l.Property(x => x.Id).ValueGeneratedNever();
            l.Property(x => x.SupplierCode).HasMaxLength(60);
            l.Property(x => x.Description).HasMaxLength(200);
            l.Property(x => x.Barcode).HasMaxLength(20);
            l.Property(x => x.Ncm).HasMaxLength(8);
            l.Property(x => x.Unit).HasMaxLength(6);
            l.Property(x => x.Quantity).HasPrecision(18, 4);
            l.Property(x => x.UnitCost).HasPrecision(18, 4);
            l.Property(x => x.Factor).HasPrecision(18, 4);
            l.Property(x => x.LotNumber).HasMaxLength(40);
            l.Ignore(x => x.Total);
        });
        b.Navigation(x => x.Lines).HasField("_lines");
    }
}

internal sealed class InventoryCountConfiguration : IEntityTypeConfiguration<InventoryCount>
{
    public void Configure(EntityTypeBuilder<InventoryCount> b)
    {
        b.ToTable("counts");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(120);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Ignore(x => x.Divergences);
        b.OwnsMany(x => x.Lines, l =>
        {
            l.ToTable("count_lines");
            l.WithOwner().HasForeignKey("CountId");
            l.HasKey(x => x.Id);
            l.Property(x => x.Id).ValueGeneratedNever();
            l.Property(x => x.Expected).HasPrecision(18, 3);
            l.Property(x => x.Counted).HasPrecision(18, 3);
            l.Ignore(x => x.Difference);
        });
        b.Navigation(x => x.Lines).HasField("_lines");
    }
}

internal sealed class InventoryRepository(InventoryDbContext db) : IInventoryRepository
{
    public Task<StockLocation?> GetLocationAsync(Guid id, CancellationToken cancellationToken) => db.Locations.SingleOrDefaultAsync(l => l.Id == id, cancellationToken);

    public async Task<IReadOnlyList<StockLocation>> ListLocationsAsync(bool includeInactive, CancellationToken cancellationToken) =>
        await db.Locations.Where(l => includeInactive || l.IsActive).OrderByDescending(l => l.IsDefault).ThenBy(l => l.Name).ToListAsync(cancellationToken);

    public void Add(StockLocation location) => db.Locations.Add(location);

    public Task<StockItem?> GetStockAsync(Guid itemId, Guid? variantId, Guid locationId, CancellationToken cancellationToken) =>
        db.StockItems.SingleOrDefaultAsync(s => s.ItemId == itemId && s.VariantId == variantId && s.LocationId == locationId, cancellationToken);

    public async Task<IReadOnlyList<StockItem>> ListStockAsync(IReadOnlyCollection<Guid> itemIds, Guid? locationId, CancellationToken cancellationToken) =>
        await db.StockItems.AsNoTracking().Where(s => itemIds.Contains(s.ItemId) && (locationId == null || s.LocationId == locationId)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<StockItem>> LoadStockAsync(IReadOnlyCollection<Guid> itemIds, Guid locationId, CancellationToken cancellationToken) =>
        await db.StockItems.Where(s => itemIds.Contains(s.ItemId) && s.LocationId == locationId).ToListAsync(cancellationToken);

    public async Task<IReadOnlySet<(Guid ItemId, Guid? VariantId)>> WithMovementsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken)
    {
        var moved = await db.Movements.AsNoTracking().Where(m => itemIds.Contains(m.ItemId)).Select(m => new { m.ItemId, m.VariantId }).Distinct().ToListAsync(cancellationToken);
        return moved.Select(m => (m.ItemId, m.VariantId)).ToHashSet();
    }

    public async Task<IReadOnlyList<StockItem>> ListStockAtLocationAsync(Guid locationId, CancellationToken cancellationToken) =>
        await db.StockItems.AsNoTracking().Where(s => s.LocationId == locationId).ToListAsync(cancellationToken);

    public async Task<PagedResult<StockItem>> SearchStockAsync(Guid? itemId, Guid? locationId, bool belowMinimum, PageRequest page, CancellationToken cancellationToken)
    {
        var query = db.StockItems.AsNoTracking().Where(s => (itemId == null || s.ItemId == itemId) && (locationId == null || s.LocationId == locationId));
        if (belowMinimum)
        {
            query = query.Where(s => s.Minimum != null && s.OnHand < s.Minimum);
        }

        var total = await query.LongCountAsync(cancellationToken);
        var items = await query.OrderBy(s => s.ItemId).ThenBy(s => s.LocationId).Skip(page.Skip).Take(page.SafePageSize).ToListAsync(cancellationToken);
        return new PagedResult<StockItem>(items, page.SafePage, page.SafePageSize, total);
    }

    public void Add(StockItem stock) => db.StockItems.Add(stock);

    public void Add(StockMovement movement) => db.Movements.Add(movement);

    public async Task<PagedResult<StockMovement>> KardexAsync(Guid itemId, Guid? variantId, Guid? locationId, PageRequest page, CancellationToken cancellationToken)
    {
        var query = db.Movements.AsNoTracking().Where(m => m.ItemId == itemId && (variantId == null || m.VariantId == variantId) && (locationId == null || m.LocationId == locationId));
        var total = await query.LongCountAsync(cancellationToken);
        var items = await query.OrderByDescending(m => m.OccurredAt).ThenByDescending(m => m.Id).Skip(page.Skip).Take(page.SafePageSize).ToListAsync(cancellationToken);
        return new PagedResult<StockMovement>(items, page.SafePage, page.SafePageSize, total);
    }

    public async Task<IReadOnlyList<Lot>> ListLotsAsync(Guid itemId, Guid? variantId, Guid? locationId, CancellationToken cancellationToken) =>
        await db.Lots.Where(l => l.ItemId == itemId && l.VariantId == variantId && (locationId == null || l.LocationId == locationId)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Lot>> ExpiringLotsAsync(DateOnly until, CancellationToken cancellationToken) =>
        await db.Lots.AsNoTracking().Where(l => l.Quantity > 0 && l.ExpiresOn != null && l.ExpiresOn <= until).OrderBy(l => l.ExpiresOn).Take(200).ToListAsync(cancellationToken);

    public void Add(Lot lot) => db.Lots.Add(lot);

    public async Task<IReadOnlyList<SerialNumber>> FindSerialsAsync(IReadOnlyCollection<string> serials, CancellationToken cancellationToken) =>
        await db.Serials.Where(s => serials.Contains(s.Serial)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<SerialNumber>> SearchSerialsAsync(string? text, Guid? itemId, CancellationToken cancellationToken)
    {
        var normalized = SerialNumber.NormalizeSerial(text);
        return await db.Serials.AsNoTracking()
            .Where(s => (itemId == null || s.ItemId == itemId) && (normalized == string.Empty || s.Serial.Contains(normalized)))
            .OrderBy(s => s.Serial).Take(100).ToListAsync(cancellationToken);
    }

    public void Add(SerialNumber serial) => db.Serials.Add(serial);

    public Task<Supplier?> GetSupplierAsync(Guid id, CancellationToken cancellationToken) => db.Suppliers.SingleOrDefaultAsync(s => s.Id == id, cancellationToken);

    public Task<Supplier?> FindSupplierByDocumentAsync(string document, CancellationToken cancellationToken)
    {
        var normalized = new string(document.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
        return db.Suppliers.FirstOrDefaultAsync(s => s.Document == normalized, cancellationToken);
    }

    public async Task<PagedResult<Supplier>> SearchSuppliersAsync(string? text, PageRequest page, CancellationToken cancellationToken)
    {
        var query = db.Suppliers.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(text))
        {
            var like = $"%{text.Trim()}%";
            var digits = Normalize.DigitsOnly(text);
            query = query.Where(s => EF.Functions.ILike(s.Name, like)
                || (s.TradeName != null && EF.Functions.ILike(s.TradeName, like))
                || (digits.Length >= 4 && s.Document != null && s.Document.Contains(digits)));
        }

        var total = await query.LongCountAsync(cancellationToken);
        var items = await query.OrderBy(s => s.Name).Skip(page.Skip).Take(page.SafePageSize).ToListAsync(cancellationToken);
        return new PagedResult<Supplier>(items, page.SafePage, page.SafePageSize, total);
    }

    public void Add(Supplier supplier) => db.Suppliers.Add(supplier);

    public async Task<IReadOnlyList<SupplierItemLink>> FindLinksAsync(Guid supplierId, IReadOnlyCollection<string> supplierCodes, CancellationToken cancellationToken) =>
        await db.SupplierLinks.Where(l => l.SupplierId == supplierId && supplierCodes.Contains(l.SupplierCode)).ToListAsync(cancellationToken);

    public void Add(SupplierItemLink link) => db.SupplierLinks.Add(link);

    public Task<PurchaseEntry?> GetEntryAsync(Guid id, CancellationToken cancellationToken) => db.PurchaseEntries.SingleOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<bool> AccessKeyExistsAsync(string accessKey, CancellationToken cancellationToken) =>
        db.PurchaseEntries.AnyAsync(e => e.AccessKey == accessKey && e.Status != PurchaseEntryStatus.Cancelled, cancellationToken);

    public async Task<PagedResult<PurchaseEntry>> ListEntriesAsync(string? status, PageRequest page, CancellationToken cancellationToken)
    {
        var query = db.PurchaseEntries.AsNoTracking();
        if (Enum.TryParse<PurchaseEntryStatus>(status, true, out var s))
        {
            query = query.Where(e => e.Status == s);
        }

        var total = await query.LongCountAsync(cancellationToken);
        var items = await query.OrderByDescending(e => e.Id).Skip(page.Skip).Take(page.SafePageSize).ToListAsync(cancellationToken);
        return new PagedResult<PurchaseEntry>(items, page.SafePage, page.SafePageSize, total);
    }

    public void Add(PurchaseEntry entry) => db.PurchaseEntries.Add(entry);

    public Task<InventoryCount?> GetCountAsync(Guid id, CancellationToken cancellationToken) => db.Counts.SingleOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<IReadOnlyList<InventoryCount>> ListCountsAsync(CancellationToken cancellationToken) =>
        await db.Counts.AsNoTracking().OrderByDescending(c => c.Id).Take(100).ToListAsync(cancellationToken);

    public void Add(InventoryCount count) => db.Counts.Add(count);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

internal sealed class InventoryDbContextDesignFactory : IDesignTimeDbContextFactory<InventoryDbContext>
{
    public InventoryDbContext CreateDbContext(string[] args)
    {
        var services = new ServiceCollection().AddMawiInfrastructure().BuildServiceProvider();
        var options = new DbContextOptionsBuilder<InventoryDbContext>()
            .UseNpgsql("Host=localhost;Database=mawi", o => o.MigrationsHistoryTable("__ef_migrations_history", InventoryModuleInfo.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        return new InventoryDbContext(options, services);
    }
}

public sealed partial class InventoryModule : IModule, IModuleMigrator
{
    public string Code => InventoryModuleInfo.Code;

    public bool IsCore => true;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<InventoryDbContext>(InventoryModuleInfo.Schema, sp => sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString);
        services.AddScoped<IInventoryRepository, InventoryRepository>();
        services.AddScoped<StockPoster>();
        services.AddScoped<IInventoryService, InventoryService>();
        services.AddHandlersFromAssembly(typeof(IInventoryRepository).Assembly);

        if (configuration.GetValue("Outbox:Enabled", true))
        {
            services.AddSingleton<IHostedService, OutboxProcessor<InventoryDbContext>>();
        }
    }

    public async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        await services.GetRequiredService<InventoryDbContext>().Database.MigrateAsync(cancellationToken);
}
