using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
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
using Mawi.Modules.Catalog.Application;
using Mawi.Modules.Catalog.Contracts;
using Mawi.Modules.Catalog.Domain;
using Mawi.SharedKernel.ValueObjects;
using Mawi.Web.Auth;
using Mawi.Web.Http;
using Mawi.Web.Modules;

namespace Mawi.Modules.Catalog.Infrastructure;

public sealed class CatalogDbContext(DbContextOptions<CatalogDbContext> options, IServiceProvider services) : ModuleDbContext(options, services)
{
    public const string SearchText = "SearchText";

    public override string Schema => CatalogModuleInfo.Schema;

    public DbSet<CatalogItem> Items => Set<CatalogItem>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<Brand> Brands => Set<Brand>();

    public DbSet<ModifierGroup> ModifierGroups => Set<ModifierGroup>();

    /// <summary>
    /// Texto de busca normalizado (minúsculas, sem acento): nome, SKU, códigos, tags, variações e aplicação veicular.
    /// Tudo o que a busca livre encontra fica aqui, para uma única condição LIKE usar o índice trigram (F2-QA-02).
    /// </summary>
    public static string BuildSearchText(CatalogItem item) =>
        Normalize.RemoveDiacritics(string.Join(' ', new[] { item.Name, item.Sku ?? string.Empty }
            .Concat(item.Barcodes)
            .Concat(item.CrossReferences)
            .Concat(item.Tags)
            .Concat(item.Variants.Select(v => $"{v.Sku} {v.Barcode}"))
            .Concat(item.VehicleApplications.Select(a => $"{a.Make} {a.Model}")))).ToLowerInvariant();

    public static string NormalizeQuery(string text) => Normalize.RemoveDiacritics(text.Trim()).ToLowerInvariant();

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        foreach (var entry in ChangeTracker.Entries<CatalogItem>().Where(e => e.State is EntityState.Added or EntityState.Modified))
        {
            entry.Property(SearchText).CurrentValue = BuildSearchText(entry.Entity);
        }

        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    protected override void BeforeConfigurations(ModelBuilder modelBuilder)
    {
        modelBuilder.Ignore<PriceChange>();
        modelBuilder.Ignore<KitComponent>();
        modelBuilder.Ignore<Modifier>();
        modelBuilder.Ignore<ModifierVariantPrice>();
        modelBuilder.Ignore<ModifierVariantLimit>();
        modelBuilder.Ignore<PriceListEntry>();
    }
}

internal sealed class CatalogItemConfiguration : IEntityTypeConfiguration<CatalogItem>
{
    public void Configure(EntityTypeBuilder<CatalogItem> b)
    {
        b.ToTable("items");
        b.HasKey(x => x.Id);
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Name).HasMaxLength(CatalogItem.NameMaxLength);
        b.Property(x => x.Slug).HasMaxLength(180);
        b.Property(x => x.Sku).HasMaxLength(60);
        b.Property(x => x.ShortDescription).HasMaxLength(300);
        b.Property(x => x.Description).HasMaxLength(5000);
        b.Property(x => x.Unit).HasMaxLength(5);
        b.Property(x => x.Price).HasPrecision(18, 4);
        b.Property(x => x.CostPrice).HasPrecision(18, 4);
        b.Property(x => x.CompareAtPrice).HasPrecision(18, 4);
        b.Property(x => x.WeightKg).HasPrecision(10, 3);
        b.Property<string>(CatalogDbContext.SearchText).HasMaxLength(4000);

        b.OwnsOne(x => x.Fiscal, f =>
        {
            f.Property(p => p.Ncm).HasMaxLength(8).HasColumnName("ncm");
            f.Property(p => p.Cest).HasMaxLength(7).HasColumnName("cest");
            f.Property(p => p.Cfop).HasMaxLength(4).HasColumnName("cfop");
            f.Property(p => p.Origin).HasColumnName("origin");
            f.Property(p => p.TaxCode).HasMaxLength(4).HasColumnName("tax_code");
            f.Property(p => p.ServiceCode).HasMaxLength(10).HasColumnName("service_code");
            f.Property(p => p.CbsIbsClass).HasMaxLength(10).HasColumnName("cbs_ibs_class");
        });
        b.Navigation(x => x.Fiscal).IsRequired();
        b.OwnsOne(x => x.Service, s =>
        {
            s.Property(p => p.DurationMinutes).HasColumnName("service_duration_minutes");
            s.Property(p => p.BufferBeforeMinutes).HasColumnName("service_buffer_before");
            s.Property(p => p.BufferAfterMinutes).HasColumnName("service_buffer_after");
            s.Property(p => p.RequiresDeposit).HasColumnName("service_requires_deposit");
            s.Property(p => p.ReturnInDays).HasColumnName("service_return_in_days");
        });

        b.HasMany(x => x.Variants).WithOne().HasForeignKey("ItemId").OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Variants).HasField("_variants").AutoInclude();

        b.OwnsMany(x => x.VehicleApplications, v =>
        {
            v.ToTable("vehicle_applications");
            v.WithOwner().HasForeignKey("ItemId");
            v.Property<int>("Id").ValueGeneratedOnAdd();
            v.HasKey("Id");
            v.Property(p => p.Make).HasMaxLength(60);
            v.Property(p => p.Model).HasMaxLength(80);
            v.Property(p => p.Engine).HasMaxLength(40);
            v.HasIndex(p => new { p.Make, p.Model });
        });
        b.Navigation(x => x.VehicleApplications).HasField("_vehicleApplications");

        b.PrimitiveCollection<List<string>>("_barcodes").HasColumnName("barcodes");
        b.PrimitiveCollection<List<string>>("_channels").HasColumnName("channels");
        b.PrimitiveCollection<List<string>>("_tags").HasColumnName("tags");
        b.PrimitiveCollection<List<string>>("_images").HasColumnName("images");
        b.PrimitiveCollection<List<Guid>>("_modifierGroupIds").HasColumnName("modifier_group_ids");
        b.PrimitiveCollection<List<string>>("_crossReferences").HasColumnName("cross_references");
        b.Property<List<KitComponent>>("_kitComponents").HasColumnName("kit_components").HasJsonConversion();
        b.Property<List<PriceChange>>("_priceHistory").HasColumnName("price_history").HasJsonConversion();
        b.Property<Dictionary<string, string>>("_customFields").HasColumnName("custom_fields").HasJsonConversion();
        b.Ignore(x => x.Barcodes);
        b.Ignore(x => x.Channels);
        b.Ignore(x => x.Tags);
        b.Ignore(x => x.Images);
        b.Ignore(x => x.ModifierGroupIds);
        b.Ignore(x => x.CrossReferences);
        b.Ignore(x => x.KitComponents);
        b.Ignore(x => x.PriceHistory);
        b.Ignore(x => x.CustomFields);

        b.HasIndex(x => new { x.TenantId, x.Sku }).IsUnique().HasFilter("sku IS NOT NULL");
        b.HasIndex(x => new { x.TenantId, x.Status });
        b.HasIndex(x => new { x.TenantId, x.Name });
        b.HasIndex(x => new { x.TenantId, x.CategoryId });
    }
}

internal sealed class VariantConfiguration : IEntityTypeConfiguration<Variant>
{
    public void Configure(EntityTypeBuilder<Variant> b)
    {
        b.ToTable("variants");
        b.HasKey(x => x.Id);
        b.Property(x => x.Sku).HasMaxLength(60);
        b.Property(x => x.Barcode).HasMaxLength(30);
        b.Property(x => x.Price).HasPrecision(18, 4);
        b.Property(x => x.Attributes).HasJsonConversion();
        b.Property(x => x.Label).HasMaxLength(200);
    }
}

internal sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> b)
    {
        b.ToTable("categories");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(80);
        b.Property(x => x.Slug).HasMaxLength(100);
        b.Property(x => x.ImageUrl).HasMaxLength(500);
    }
}

internal sealed class BrandConfiguration : IEntityTypeConfiguration<Brand>
{
    public void Configure(EntityTypeBuilder<Brand> b)
    {
        b.ToTable("brands");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(80);
    }
}

internal sealed class ModifierGroupConfiguration : IEntityTypeConfiguration<ModifierGroup>
{
    public void Configure(EntityTypeBuilder<ModifierGroup> b)
    {
        b.ToTable("modifier_groups");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(80);
        b.Property(x => x.Pricing).HasConversion<string>().HasMaxLength(20);
        b.Property<List<Modifier>>("_options").HasColumnName("options").HasJsonConversion();
        b.Ignore(x => x.Options);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        b.Ignore(x => x.VariantLimits);
        b.Property<List<ModifierVariantLimit>>("_sizeLimits").HasColumnName("variant_limits").HasJsonConversion();
        b.Ignore(x => x.Required);
    }
}

internal sealed class CatalogRepository(CatalogDbContext db) : ICatalogRepository
{
    public Task<CatalogItem?> GetItemAsync(Guid id, CancellationToken cancellationToken) =>
        db.Items.Include(i => i.VehicleApplications).SingleOrDefaultAsync(i => i.Id == id, cancellationToken);

    public Task<bool> SkuExistsAsync(string sku, Guid? exceptItemId, CancellationToken cancellationToken) =>
        db.Items.AnyAsync(i => i.Sku == sku && i.Id != exceptItemId, cancellationToken);

    public async Task<bool> BarcodeExistsAsync(IEnumerable<string> barcodes, Guid? exceptItemId, CancellationToken cancellationToken)
    {
        var codes = barcodes.Select(b => b.Trim()).Where(b => b.Length > 0).ToList();
        if (codes.Count == 0)
        {
            return false;
        }

        return await db.Items.AnyAsync(
            i => i.Id != exceptItemId &&
                 (EF.Property<List<string>>(i, "_barcodes").Any(b => codes.Contains(b)) || i.Variants.Any(v => v.Barcode != null && codes.Contains(v.Barcode))),
            cancellationToken);
    }

    public async Task<PagedResult<CatalogItem>> SearchAsync(ItemSearchFilter filter, PageRequest page, CancellationToken cancellationToken)
    {
        var query = db.Items.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(filter.Text))
        {
            // Cada palavra precisa aparecer (ordem livre, sem acento): "pastilha freio gol".
            foreach (var term in CatalogDbContext.NormalizeQuery(filter.Text).Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var like = $"%{term}%";
                var code = CatalogItem.NormalizeCode(term);
                // Marca/modelo do veículo já estão no texto de busca: sem subconsulta por linha (F2-QA-02).
                query = query.Where(i =>
                    EF.Functions.Like(EF.Property<string>(i, CatalogDbContext.SearchText), like) ||
                    (code.Length > 0 && EF.Property<List<string>>(i, "_crossReferences").Contains(code)));
            }
        }

        if (filter.CategoryId is { } category)
        {
            query = query.Where(i => i.CategoryId == category);
        }

        if (filter.Type is { } type)
        {
            query = query.Where(i => i.Type == type);
        }

        query = filter.Status is { } status ? query.Where(i => i.Status == status) : query.Where(i => i.Status != ItemStatus.Inactive);

        if (!string.IsNullOrWhiteSpace(filter.Channel))
        {
            query = query.Where(i => EF.Property<List<string>>(i, "_channels").Contains(filter.Channel));
        }

        // CA-CAT-03: busca por aplicação veicular (marca/modelo/ano dentro da faixa).
        if (!string.IsNullOrWhiteSpace(filter.VehicleMake) || !string.IsNullOrWhiteSpace(filter.VehicleModel) || filter.VehicleYear is not null)
        {
            var make = string.IsNullOrWhiteSpace(filter.VehicleMake) ? null : $"%{filter.VehicleMake.Trim()}%";
            var model = string.IsNullOrWhiteSpace(filter.VehicleModel) ? null : $"%{filter.VehicleModel.Trim()}%";
            var year = filter.VehicleYear;
            query = query.Where(i => i.VehicleApplications.Any(a =>
                (make == null || EF.Functions.ILike(a.Make, make)) &&
                (model == null || EF.Functions.ILike(a.Model, model)) &&
                (year == null || ((a.YearFrom == null || a.YearFrom <= year) && (a.YearTo == null || a.YearTo >= year)))));
        }

        // Página primeiro: busca seletiva (SKU, nome exato, sem resultado) cabe numa página e dispensa a contagem,
        // que custaria uma segunda varredura (F2-QA-02).
        var items = await query.OrderBy(i => i.Name).Skip(page.Skip).Take(page.SafePageSize).ToListAsync(cancellationToken);
        var total = page.Skip == 0 && items.Count < page.SafePageSize ? items.Count : await query.LongCountAsync(cancellationToken);
        return new PagedResult<CatalogItem>(items, page.SafePage, page.SafePageSize, total);
    }

    public Task<CatalogItem?> GetItemBySlugAsync(string slug, CancellationToken cancellationToken) =>
        db.Items.Where(i => i.Slug == slug && i.Status == ItemStatus.Active).OrderBy(i => i.Id).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<CatalogItem>> GetItemsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var list = ids.Distinct().ToList();
        return await db.Items.AsNoTracking().Where(i => list.Contains(i.Id)).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<CatalogItem>> GetItemsBySkuAsync(IReadOnlyCollection<string> skus, bool track, CancellationToken cancellationToken) =>
        skus.Count == 0 ? [] : await (track ? db.Items : db.Items.AsNoTracking()).Where(i => i.Sku != null && skus.Contains(i.Sku)).ToListAsync(cancellationToken);

    public void AddItem(CatalogItem item) => db.Items.Add(item);

    public async Task<IReadOnlyList<Category>> GetCategoriesAsync(CancellationToken cancellationToken) => await db.Categories.ToListAsync(cancellationToken);

    public Task<Category?> GetCategoryAsync(Guid id, CancellationToken cancellationToken) => db.Categories.SingleOrDefaultAsync(c => c.Id == id, cancellationToken);

    public void AddCategory(Category category) => db.Categories.Add(category);

    public async Task<IReadOnlyList<Brand>> GetBrandsAsync(CancellationToken cancellationToken) => await db.Brands.ToListAsync(cancellationToken);

    public void AddBrand(Brand brand) => db.Brands.Add(brand);

    public async Task<IReadOnlyList<ModifierGroup>> GetModifierGroupsAsync(CancellationToken cancellationToken) => await db.ModifierGroups.ToListAsync(cancellationToken);

    public Task<ModifierGroup?> GetModifierGroupAsync(Guid id, CancellationToken cancellationToken) => db.ModifierGroups.SingleOrDefaultAsync(g => g.Id == id, cancellationToken);

    public void AddModifierGroup(ModifierGroup group) => db.ModifierGroups.Add(group);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

internal sealed class CatalogDbContextDesignFactory : IDesignTimeDbContextFactory<CatalogDbContext>
{
    public CatalogDbContext CreateDbContext(string[] args)
    {
        var services = new ServiceCollection().AddMawiInfrastructure().BuildServiceProvider();
        var options = new DbContextOptionsBuilder<CatalogDbContext>()
            .UseNpgsql("Host=localhost;Database=mawi", o => o.MigrationsHistoryTable("__ef_migrations_history", CatalogModuleInfo.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        return new CatalogDbContext(options, services);
    }
}

public sealed class CatalogModule : IModule, IModuleMigrator
{
    public string Code => CatalogModuleInfo.Code;

    public bool IsCore => true;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<CatalogDbContext>(CatalogModuleInfo.Schema, sp => sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString);
        services.AddScoped<ICatalogRepository, CatalogRepository>();
        services.AddScoped<IPricingRepository, PricingRepository>();
        services.AddScoped<ItemImageResolver>();
        services.AddScoped<PublicPricing>();
        services.AddScoped<PublicCards>();
        services.AddScoped<ICatalogMenu, CatalogMenuService>();
        services.AddScoped<IProductFeed, ProductFeed>();
        services.AddSingleton<ILabelRenderer, LabelRenderer>();
        services.AddScoped<IPricingService, PricingService>();
        services.AddScoped<ICatalogQueries>(sp => ActivatorUtilities.CreateInstance<CatalogQueriesAdapter>(sp));
        services.AddHandlersFromAssembly(typeof(ICatalogRepository).Assembly);

        if (configuration.GetValue("Outbox:Enabled", true))
        {
            services.AddSingleton<IHostedService, OutboxProcessor<CatalogDbContext>>();
        }
    }

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        var catalog = api.MapGroup("/catalog").WithTags("Catalog");
        PricingEndpoints.Map(catalog);

        catalog.MapGet("/items", async ([AsParameters] SearchItemsRequest q, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new SearchItemsQuery(q.Q, q.CategoryId, q.Type, q.Status, q.Channel, q.Make, q.Model, q.Year, q.Page ?? 1, q.PageSize ?? 25), ct)).ToHttp())
            .RequirePermission(CatalogPermissions.ItemsRead)
            .Produces<PagedResult<ItemSummaryDto>>()
            .WithName("SearchCatalogItems");

        catalog.MapGet("/items/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new GetItemQuery(id), ct)).ToHttp())
            .RequirePermission(CatalogPermissions.ItemsRead)
            .Produces<ItemDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("GetCatalogItem");

        catalog.MapPost("/items", async (SaveItemCommand body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(body with { Id = null }, ct)).ToCreated(id => $"/api/v1/catalog/items/{id}"))
            .RequirePermission(CatalogPermissions.ItemsWrite)
            .Produces<Guid>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("CreateCatalogItem");

        catalog.MapPut("/items/{id:guid}", async (Guid id, SaveItemCommand body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(body with { Id = id }, ct)).ToHttp())
            .RequirePermission(CatalogPermissions.ItemsWrite)
            .Produces<Guid>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("UpdateCatalogItem");

        catalog.MapPost("/items/{id:guid}/{action:regex(^(activate|deactivate)$)}", async (Guid id, string action, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new SetItemStatusCommand(id, action == "activate"), ct)).ToHttp())
            .RequirePermission(CatalogPermissions.ItemsWrite)
            .Produces(StatusCodes.Status204NoContent)
            .WithName("SetCatalogItemStatus");

        catalog.MapPost("/items/{id:guid}/grid", async (Guid id, GridRequest body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new GenerateGridCommand(id, body.Attributes), ct)).ToHttp())
            .RequirePermission(CatalogPermissions.ItemsWrite)
            .Produces<IReadOnlyList<VariantDto>>()
            .ProducesValidationProblem()
            .WithName("GenerateVariantGrid");

        catalog.MapPut("/items/{id:guid}/variants/{variantId:guid}", async (Guid id, Guid variantId, UpdateVariantRequest body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new UpdateVariantCommand(id, variantId, body.Sku, body.Barcode, body.Price, body.IsActive), ct)).ToHttp())
            .RequirePermission(CatalogPermissions.ItemsWrite)
            .Produces(StatusCodes.Status204NoContent)
            .WithName("UpdateVariant");

        catalog.MapPost("/items/import", async (ImportRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new ImportItemsCommand(body.Csv, body.DryRun, body.Images, body.Publish), ct)).ToHttp())
            .RequirePermission(CatalogPermissions.ItemsWrite)
            .Produces<ImportResult>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithName("ImportCatalogItems");

        catalog.MapPost("/labels", async (PrintLabelsCommand body, IDispatcher d, CancellationToken ct) =>
            {
                var result = await d.Send(body, ct);
                return result.IsSuccess ? Results.File(result.Value.Content, "application/pdf", result.Value.FileName) : result.ToHttp();
            })
            .RequirePermission(CatalogPermissions.ItemsRead)
            .Produces<Stream>(StatusCodes.Status200OK, "application/pdf")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("PrintCatalogLabels");

        // Catálogo público da loja virtual: tenant pelo host (rota /public), sem login.
        var pub = api.MapGroup("/public/catalog").WithTags("Public").AllowAnonymous();
        pub.MapGet("/categories", async (string? channel, IDispatcher d, CancellationToken ct) => (await d.Send(new PublicCategoriesQuery(channel ?? SalesChannels.Ecommerce), ct)).ToHttp())
            .Produces<IReadOnlyList<PublicCategoryDto>>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("PublicCatalogCategories");
        pub.MapGet("/products", async ([AsParameters] PublicProductsRequest q, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new PublicProductsQuery(q.Q, q.CategoryId, q.Page ?? 1, q.PageSize ?? 24, q.Channel ?? SalesChannels.Ecommerce,
                    new PublicProductFilters(q.MinPrice, q.MaxPrice, q.InStock ?? false, q.Attr, q.Sort)), ct)).ToHttp())
            .Produces<PagedResult<PublicProductCardDto>>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("PublicCatalogProducts");
        pub.MapGet("/images/{fileId:guid}/{variant}", async (Guid fileId, string variant, HttpContext http, IDispatcher d, CancellationToken ct) =>
            {
                var result = await d.Send(new PublicImageQuery(fileId, variant), ct);
                if (result.IsFailure)
                {
                    return result.ToHttp();
                }

                // O link assinado vale bem mais que isso; o navegador guarda o redirecionamento por 5 minutos.
                http.Response.Headers.CacheControl = "public, max-age=300";
                return Results.Redirect(result.Value.ToString());
            })
            .Produces(StatusCodes.Status302Found)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("PublicCatalogImage");
        pub.MapGet("/facets", async (string? q, Guid? categoryId, string? channel, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new PublicFacetsQuery(q, categoryId, channel ?? SalesChannels.Ecommerce), ct)).ToHttp())
            .Produces<PublicFacetsDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("PublicCatalogFacets");
        pub.MapGet("/products/{slugOrId}", async (string slugOrId, string? channel, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new PublicProductQuery(slugOrId, channel ?? SalesChannels.Ecommerce), ct)).ToHttp())
            .Produces<PublicProductDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("PublicCatalogProduct");

        catalog.MapGet("/categories", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ListCategoriesQuery(), ct)).ToHttp())
            .RequirePermission(CatalogPermissions.ItemsRead)
            .Produces<IReadOnlyList<CategoryDto>>()
            .WithName("ListCategories");

        catalog.MapPost("/categories", async (SaveCategoryCommand body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(body with { Id = null }, ct)).ToCreated(id => $"/api/v1/catalog/categories/{id}"))
            .RequirePermission(CatalogPermissions.ItemsWrite)
            .Produces<Guid>(StatusCodes.Status201Created)
            .WithName("CreateCategory");

        catalog.MapPut("/categories/{id:guid}", async (Guid id, SaveCategoryCommand body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(body with { Id = id }, ct)).ToHttp())
            .RequirePermission(CatalogPermissions.ItemsWrite)
            .Produces<Guid>()
            .WithName("UpdateCategory");

        catalog.MapGet("/brands", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ListBrandsQuery(), ct)).ToHttp())
            .RequirePermission(CatalogPermissions.ItemsRead)
            .Produces<IReadOnlyList<BrandDto>>()
            .WithName("ListBrands");

        catalog.MapPost("/brands", async (CreateBrandCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(CatalogPermissions.ItemsWrite)
            .Produces<Guid>()
            .WithName("CreateBrand");

        catalog.MapGet("/modifier-groups", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ListModifierGroupsQuery(), ct)).ToHttp())
            .RequirePermission(CatalogPermissions.ItemsRead)
            .Produces<IReadOnlyList<ModifierGroupDto>>()
            .WithName("ListModifierGroups");

        catalog.MapPost("/modifier-groups", async (SaveModifierGroupCommand body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(body with { Id = null }, ct)).ToCreated(id => $"/api/v1/catalog/modifier-groups/{id}"))
            .RequirePermission(CatalogPermissions.ItemsWrite)
            .Produces<Guid>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .WithName("CreateModifierGroup");

        catalog.MapPut("/modifier-groups/{id:guid}", async (Guid id, SaveModifierGroupCommand body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(body with { Id = id }, ct)).ToHttp())
            .RequirePermission(CatalogPermissions.ItemsWrite)
            .Produces<Guid>()
            .WithName("UpdateModifierGroup");
    }

    public async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        await services.GetRequiredService<CatalogDbContext>().Database.MigrateAsync(cancellationToken);
}

/// <summary>Expõe a implementação interna da Application como contrato público.</summary>
internal sealed class CatalogQueriesAdapter(ICatalogRepository repository) : ICatalogQueries
{
    public async Task<IReadOnlyList<ItemCostSnapshot>> GetCostsAsync(IEnumerable<Guid> itemIds, CancellationToken cancellationToken) =>
        (await repository.GetItemsAsync(itemIds.Distinct(), cancellationToken))
            .Select(i => new ItemCostSnapshot(i.Id, i.Name, i.Type.ToString(), i.Unit, i.CostPrice, i.PriceOf(null), i.TrackStock)).ToList();

    public async Task<IReadOnlyList<CatalogItemSnapshot>> GetForSaleAsync(IEnumerable<(Guid ItemId, Guid? VariantId)> items, CancellationToken cancellationToken)
    {
        var requested = items.ToList();
        var found = (await repository.GetItemsAsync(requested.Select(i => i.ItemId), cancellationToken)).ToDictionary(i => i.Id);
        return requested.Where(r => found.ContainsKey(r.ItemId)).Select(r =>
        {
            var item = found[r.ItemId];
            var variant = r.VariantId is { } v ? item.Variants.FirstOrDefault(x => x.Id == v) : null;
            var components = item.Type == ItemType.Kit
                ? item.KitComponents.Select(k => new KitComponentSnapshot(k.ItemId, k.Quantity)).ToList()
                : null;
            return new CatalogItemSnapshot(item.Id, variant?.Id, variant is null ? item.Name : $"{item.Name} ({variant.Label})", variant?.Sku ?? item.Sku, item.Type.ToString(), item.Unit, item.Fractional, item.PriceOf(variant?.Id), item.Fiscal.Ncm, item.TrackStock, components);
        }).ToList();
    }

    public Task<Mawi.SharedKernel.Results.Result<PricedModifiers>> PriceModifiersAsync(Guid itemId, IReadOnlyList<ModifierChoice> choices, CancellationToken cancellationToken) =>
        PriceModifiersAsync(itemId, null, choices, cancellationToken);

    public async Task<Mawi.SharedKernel.Results.Result<PricedModifiers>> PriceModifiersAsync(Guid itemId, Guid? variantId, IReadOnlyList<ModifierChoice> choices, CancellationToken cancellationToken)
    {
        var item = (await repository.GetItemsAsync([itemId], cancellationToken)).FirstOrDefault();
        if (item is null)
        {
            return Mawi.SharedKernel.Results.Error.NotFound("catalog.item_not_found", "Item não encontrado.");
        }

        if (item.ModifierGroupIds.Count == 0)
        {
            return choices.Count == 0 ? PricedModifiers.None : CatalogErrors.OptionUnavailable;
        }

        var groups = (await repository.GetModifierGroupsAsync(cancellationToken)).Where(g => item.ModifierGroupIds.Contains(g.Id)).ToList();
        if (choices.Any(c => groups.All(g => g.Id != c.GroupId)))
        {
            return CatalogErrors.OptionUnavailable;
        }

        var extra = 0m;
        var priced = new List<PricedModifierChoice>();
        foreach (var group in item.ModifierGroupIds.Select(id => groups.FirstOrDefault(g => g.Id == id)).OfType<ModifierGroup>())
        {
            var selection = choices.Where(c => c.GroupId == group.Id)
                .GroupBy(c => c.OptionId)
                .Select(g => (g.Key, g.Sum(c => c.Quantity)))
                .ToList();
            var price = group.Price(selection, variantId);
            if (price.IsFailure)
            {
                return price.Error;
            }

            extra += price.Value;
            priced.AddRange(selection.Select(s => new PricedModifierChoice(group.Id, group.Name, s.Key, group.Options.First(o => o.Id == s.Key).Name, s.Item2)));
        }

        return new PricedModifiers(decimal.Round(extra, 2, MidpointRounding.AwayFromZero), priced);
    }
}

public sealed record SearchItemsRequest(
    [property: Microsoft.AspNetCore.Mvc.FromQuery(Name = "q")] string? Q,
    [property: Microsoft.AspNetCore.Mvc.FromQuery(Name = "categoryId")] Guid? CategoryId,
    [property: Microsoft.AspNetCore.Mvc.FromQuery(Name = "type")] string? Type,
    [property: Microsoft.AspNetCore.Mvc.FromQuery(Name = "status")] string? Status,
    [property: Microsoft.AspNetCore.Mvc.FromQuery(Name = "channel")] string? Channel,
    [property: Microsoft.AspNetCore.Mvc.FromQuery(Name = "make")] string? Make,
    [property: Microsoft.AspNetCore.Mvc.FromQuery(Name = "model")] string? Model,
    [property: Microsoft.AspNetCore.Mvc.FromQuery(Name = "year")] int? Year,
    [property: Microsoft.AspNetCore.Mvc.FromQuery(Name = "page")] int? Page,
    [property: Microsoft.AspNetCore.Mvc.FromQuery(Name = "pageSize")] int? PageSize);

public sealed record PublicProductsRequest(
    [property: Microsoft.AspNetCore.Mvc.FromQuery(Name = "q")] string? Q,
    [property: Microsoft.AspNetCore.Mvc.FromQuery(Name = "categoryId")] Guid? CategoryId,
    [property: Microsoft.AspNetCore.Mvc.FromQuery(Name = "page")] int? Page,
    [property: Microsoft.AspNetCore.Mvc.FromQuery(Name = "pageSize")] int? PageSize,
    [property: Microsoft.AspNetCore.Mvc.FromQuery(Name = "channel")] string? Channel,
    [property: Microsoft.AspNetCore.Mvc.FromQuery(Name = "minPrice")] decimal? MinPrice = null,
    [property: Microsoft.AspNetCore.Mvc.FromQuery(Name = "maxPrice")] decimal? MaxPrice = null,
    [property: Microsoft.AspNetCore.Mvc.FromQuery(Name = "inStock")] bool? InStock = null,
    [property: Microsoft.AspNetCore.Mvc.FromQuery(Name = "attr")] string[]? Attr = null,
    [property: Microsoft.AspNetCore.Mvc.FromQuery(Name = "sort")] string? Sort = null);

public sealed record GridRequest(IReadOnlyList<GridAttributeDto> Attributes);

public sealed record UpdateVariantRequest(string? Sku, string? Barcode, decimal? Price, bool IsActive);

/// <summary>Importação (SPEC-CAT-001). <c>Images</c>: nome do arquivo citado na planilha → id do arquivo já enviado.</summary>
public sealed record ImportRequest(string Csv, bool DryRun = false, IReadOnlyDictionary<string, Guid>? Images = null, bool Publish = true);
