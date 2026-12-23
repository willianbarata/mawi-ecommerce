using Mawi.Application.Abstractions;
using Mawi.Application.Messaging;
using Mawi.Application.Pagination;
using Mawi.Modules.Catalog.Domain;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.Time;

namespace Mawi.Modules.Catalog.Application;

// ---------- Portas ----------

public sealed record ItemSearchFilter(
    string? Text,
    Guid? CategoryId,
    ItemType? Type,
    ItemStatus? Status,
    string? Channel,
    string? VehicleMake,
    string? VehicleModel,
    int? VehicleYear);

public interface ICatalogRepository
{
    Task<CatalogItem?> GetItemAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Item ativo pelo slug (loja virtual). Slugs repetidos: o mais antigo.</summary>
    Task<CatalogItem?> GetItemBySlugAsync(string slug, CancellationToken cancellationToken);

    Task<bool> SkuExistsAsync(string sku, Guid? exceptItemId, CancellationToken cancellationToken);

    Task<bool> BarcodeExistsAsync(IEnumerable<string> barcodes, Guid? exceptItemId, CancellationToken cancellationToken);

    Task<PagedResult<CatalogItem>> SearchAsync(ItemSearchFilter filter, PageRequest page, CancellationToken cancellationToken);

    Task<IReadOnlyList<CatalogItem>> GetItemsAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Itens pelo SKU exato. Sem <paramref name="track"/>, servem só para simular: nada do que mudar neles é gravado.</summary>
    Task<IReadOnlyList<CatalogItem>> GetItemsBySkuAsync(IReadOnlyCollection<string> skus, bool track, CancellationToken cancellationToken);

    void AddItem(CatalogItem item);

    Task<IReadOnlyList<Category>> GetCategoriesAsync(CancellationToken cancellationToken);

    Task<Category?> GetCategoryAsync(Guid id, CancellationToken cancellationToken);

    void AddCategory(Category category);

    Task<IReadOnlyList<Brand>> GetBrandsAsync(CancellationToken cancellationToken);

    void AddBrand(Brand brand);

    Task<IReadOnlyList<ModifierGroup>> GetModifierGroupsAsync(CancellationToken cancellationToken);

    Task<ModifierGroup?> GetModifierGroupAsync(Guid id, CancellationToken cancellationToken);

    void AddModifierGroup(ModifierGroup group);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

// ---------- DTOs ----------

public sealed record VariantDto(Guid Id, IReadOnlyDictionary<string, string> Attributes, string Label, string? Sku, string? Barcode, decimal? Price, bool IsActive);

public sealed record FiscalDto(string? Ncm, string? Cest, string? Cfop, int Origin, string? TaxCode, string? ServiceCode, string? CbsIbsClass);

public sealed record ServiceDto(int DurationMinutes, int BufferBeforeMinutes, int BufferAfterMinutes, bool RequiresDeposit, int? ReturnInDays);

public sealed record VehicleApplicationDto(string Make, string Model, int? YearFrom, int? YearTo, string? Engine);

public sealed record KitComponentDto(Guid ItemId, decimal Quantity, bool Selectable);

public sealed record ItemSummaryDto(
    Guid Id,
    string Type,
    string Name,
    string? Sku,
    decimal Price,
    decimal? CompareAtPrice,
    string Unit,
    string Status,
    Guid? CategoryId,
    string? Image,
    int Variants,
    IReadOnlyList<string> Channels);

public sealed record ItemDto(
    Guid Id,
    string Type,
    string Name,
    string Slug,
    string? Sku,
    string? ShortDescription,
    string? Description,
    Guid? CategoryId,
    Guid? BrandId,
    string Unit,
    bool Fractional,
    bool TrackStock,
    decimal Price,
    decimal? CostPrice,
    decimal? CompareAtPrice,
    string Status,
    decimal? WeightKg,
    IReadOnlyList<string> Barcodes,
    IReadOnlyList<string> Channels,
    IReadOnlyList<string> Tags,
    IReadOnlyList<string> Images,
    IReadOnlyList<Guid> ModifierGroupIds,
    IReadOnlyList<VehicleApplicationDto> VehicleApplications,
    IReadOnlyList<string> CrossReferences,
    IReadOnlyList<KitComponentDto> KitComponents,
    IReadOnlyDictionary<string, string> CustomFields,
    FiscalDto Fiscal,
    ServiceDto? Service,
    IReadOnlyList<VariantDto> Variants,
    IReadOnlyList<PriceChange> PriceHistory)
{
    /// <summary>Imagens com as URLs das versões (na mesma ordem de <see cref="Images"/>).</summary>
    public IReadOnlyList<ItemImageDto> Gallery { get; init; } = [];
}

internal static class CatalogMapping
{
    public static ItemSummaryDto ToSummary(CatalogItem i) => new(
        i.Id, i.Type.ToString(), i.Name, i.Sku, i.Price, i.CompareAtPrice, i.Unit, i.Status.ToString(), i.CategoryId, i.Images.FirstOrDefault(), i.Variants.Count, i.Channels);

    public static ItemDto ToDto(CatalogItem i) => new(
        i.Id,
        i.Type.ToString(),
        i.Name,
        i.Slug,
        i.Sku,
        i.ShortDescription,
        i.Description,
        i.CategoryId,
        i.BrandId,
        i.Unit,
        i.Fractional,
        i.TrackStock,
        i.Price,
        i.CostPrice,
        i.CompareAtPrice,
        i.Status.ToString(),
        i.WeightKg,
        i.Barcodes,
        i.Channels,
        i.Tags,
        i.Images,
        i.ModifierGroupIds,
        i.VehicleApplications.Select(a => new VehicleApplicationDto(a.Make, a.Model, a.YearFrom, a.YearTo, a.Engine)).ToList(),
        i.CrossReferences,
        i.KitComponents.Select(k => new KitComponentDto(k.ItemId, k.Quantity, k.Selectable)).ToList(),
        i.CustomFields,
        new FiscalDto(i.Fiscal.Ncm, i.Fiscal.Cest, i.Fiscal.Cfop, i.Fiscal.Origin, i.Fiscal.TaxCode, i.Fiscal.ServiceCode, i.Fiscal.CbsIbsClass),
        i.Service is { } s ? new ServiceDto(s.DurationMinutes, s.BufferBeforeMinutes, s.BufferAfterMinutes, s.RequiresDeposit, s.ReturnInDays) : null,
        i.Variants.Select(v => new VariantDto(v.Id, v.Attributes, v.Label, v.Sku, v.Barcode, v.Price, v.IsActive)).ToList(),
        i.PriceHistory.OrderByDescending(p => p.At).Take(20).ToList());
}

// ---------- Itens ----------

/// <summary>Cadastro/edição completo do item (formulário em abas — docs/20 §20.4).</summary>
public sealed record SaveItemCommand(
    Guid? Id,
    string Type,
    string Name,
    string? Sku,
    decimal Price,
    string Unit,
    string? ShortDescription = null,
    string? Description = null,
    Guid? CategoryId = null,
    Guid? BrandId = null,
    bool? Fractional = null,
    bool? TrackStock = null,
    decimal? CostPrice = null,
    decimal? CompareAtPrice = null,
    decimal? WeightKg = null,
    IReadOnlyList<string>? Barcodes = null,
    IReadOnlyList<string>? Channels = null,
    IReadOnlyList<string>? Tags = null,
    IReadOnlyList<string>? Images = null,
    IReadOnlyList<Guid>? ModifierGroupIds = null,
    IReadOnlyList<VehicleApplicationDto>? VehicleApplications = null,
    IReadOnlyList<string>? CrossReferences = null,
    IReadOnlyList<KitComponentDto>? KitComponents = null,
    IReadOnlyDictionary<string, string>? CustomFields = null,
    FiscalDto? Fiscal = null,
    ServiceDto? Service = null) : ICommand<Guid>;

internal sealed class SaveItemHandler(ITenantContext tenant, ICatalogRepository repository, IClock clock, ICurrentUser user, ItemImageResolver images)
    : ICommandHandler<SaveItemCommand, Guid>
{
    public async Task<Result<Guid>> Handle(SaveItemCommand r, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<ItemType>(r.Type, true, out var type))
        {
            return Error.Validation("catalog.invalid_type", "Tipo de item inválido.");
        }

        CatalogItem item;
        if (r.Id is { } id)
        {
            var found = await repository.GetItemAsync(id, cancellationToken);
            if (found is null)
            {
                return CatalogErrors.NotFound;
            }

            item = found;
        }
        else
        {
            var created = CatalogItem.Create(tenant.RequireTenantId(), type, r.Name, r.Sku, r.Price, r.Unit);
            if (created.IsFailure)
            {
                return created.Error;
            }

            item = created.Value;
            repository.AddItem(item);
        }

        // RN-CAT-01: SKU e códigos de barras únicos no tenant.
        if (!string.IsNullOrWhiteSpace(r.Sku) && await repository.SkuExistsAsync(r.Sku.Trim().ToUpperInvariant(), r.Id, cancellationToken))
        {
            return CatalogErrors.SkuDuplicated;
        }

        if (r.Barcodes is { Count: > 0 } && await repository.BarcodeExistsAsync(r.Barcodes, r.Id, cancellationToken))
        {
            return CatalogErrors.BarcodeDuplicated;
        }

        var steps = new List<Result>
        {
            item.UpdateDetails(r.Name, r.Sku, r.ShortDescription, r.Description, r.CategoryId, r.BrandId, r.Unit, r.Fractional ?? item.Fractional, r.TrackStock ?? item.TrackStock, r.WeightKg, r.Tags ?? []),
            item.ChangePrice(r.Price, r.CostPrice, r.CompareAtPrice, clock.UtcNow, user.UserId),
        };

        if (r.Barcodes is not null)
        {
            steps.Add(item.SetBarcodes(r.Barcodes));
        }

        if (r.Channels is not null)
        {
            steps.Add(item.SetChannels(r.Channels));
        }

        if (r.Fiscal is { } f)
        {
            steps.Add(item.SetFiscal(new FiscalData(Blank(f.Ncm), Blank(f.Cest), Blank(f.Cfop), f.Origin, Blank(f.TaxCode), Blank(f.ServiceCode), Blank(f.CbsIbsClass))));
        }

        if (r.Service is { } s && item.Type == ItemType.Service)
        {
            steps.Add(item.SetService(new ServiceSettings(s.DurationMinutes, s.BufferBeforeMinutes, s.BufferAfterMinutes, s.RequiresDeposit, s.ReturnInDays)));
        }

        if (r.KitComponents is not null && item.Type == ItemType.Kit)
        {
            steps.Add(item.SetKitComponents(r.KitComponents.Select(k => new KitComponent(k.ItemId, k.Quantity, k.Selectable))));
        }

        var failure = steps.FirstOrDefault(x => x.IsFailure);
        if (failure is not null)
        {
            return failure.Error;
        }

        if (r.Images is not null)
        {
            var valid = await images.ValidateAsync(r.Images, cancellationToken);
            if (valid.IsFailure)
            {
                return valid.Error;
            }

            item.SetImages(r.Images);
        }

        if (r.ModifierGroupIds is not null)
        {
            item.SetModifierGroups(r.ModifierGroupIds);
        }

        if (r.VehicleApplications is not null)
        {
            item.SetVehicleApplications(r.VehicleApplications.Select(a => new VehicleApplication(a.Make, a.Model, a.YearFrom, a.YearTo, a.Engine)));
        }

        if (r.CrossReferences is not null)
        {
            item.SetCrossReferences(r.CrossReferences);
        }

        if (r.CustomFields is not null)
        {
            item.SetCustomFields(r.CustomFields);
        }

        item.MarkUpdated();
        await repository.SaveChangesAsync(cancellationToken);
        return item.Id;
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : new string(value.Where(char.IsLetterOrDigit).ToArray());
}

public sealed record GetItemQuery(Guid Id) : IQuery<ItemDto>;

internal sealed class GetItemHandler(ICatalogRepository repository, ItemImageResolver images) : IQueryHandler<GetItemQuery, ItemDto>
{
    public async Task<Result<ItemDto>> Handle(GetItemQuery request, CancellationToken cancellationToken) =>
        await repository.GetItemAsync(request.Id, cancellationToken) is { } item ? await images.WithGalleryAsync(item, CatalogMapping.ToDto(item), cancellationToken) : CatalogErrors.NotFound;
}

public sealed record SearchItemsQuery(
    string? Q,
    Guid? CategoryId,
    string? Type,
    string? Status,
    string? Channel,
    string? VehicleMake,
    string? VehicleModel,
    int? VehicleYear,
    int Page = 1,
    int PageSize = 25) : IQuery<PagedResult<ItemSummaryDto>>;

internal sealed class SearchItemsHandler(ICatalogRepository repository, ItemImageResolver images) : IQueryHandler<SearchItemsQuery, PagedResult<ItemSummaryDto>>
{
    public async Task<Result<PagedResult<ItemSummaryDto>>> Handle(SearchItemsQuery r, CancellationToken cancellationToken)
    {
        var filter = new ItemSearchFilter(
            r.Q,
            r.CategoryId,
            Enum.TryParse<ItemType>(r.Type, true, out var t) ? t : null,
            Enum.TryParse<ItemStatus>(r.Status, true, out var s) ? s : null,
            r.Channel,
            r.VehicleMake,
            r.VehicleModel,
            r.VehicleYear);
        var page = await repository.SearchAsync(filter, new PageRequest(r.Page, r.PageSize), cancellationToken);
        var items = page.Items.ToList();
        var summaries = await images.WithThumbsAsync(items, items.Select(CatalogMapping.ToSummary).ToList(), cancellationToken);
        return new PagedResult<ItemSummaryDto>(summaries, page.Page, page.PageSize, page.TotalCount);
    }
}

public sealed record SetItemStatusCommand(Guid Id, bool Active) : ICommand;

internal sealed class SetItemStatusHandler(ICatalogRepository repository) : ICommandHandler<SetItemStatusCommand>
{
    public async Task<Result> Handle(SetItemStatusCommand request, CancellationToken cancellationToken)
    {
        var item = await repository.GetItemAsync(request.Id, cancellationToken);
        if (item is null)
        {
            return CatalogErrors.NotFound;
        }

        if (request.Active)
        {
            item.Activate();
        }
        else
        {
            item.Deactivate();
        }

        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed record GridAttributeDto(string Attribute, IReadOnlyList<string> Values);

public sealed record GenerateGridCommand(Guid ItemId, IReadOnlyList<GridAttributeDto> Attributes) : ICommand<IReadOnlyList<VariantDto>>;

internal sealed class GenerateGridHandler(ICatalogRepository repository) : ICommandHandler<GenerateGridCommand, IReadOnlyList<VariantDto>>
{
    public async Task<Result<IReadOnlyList<VariantDto>>> Handle(GenerateGridCommand request, CancellationToken cancellationToken)
    {
        var item = await repository.GetItemAsync(request.ItemId, cancellationToken);
        if (item is null)
        {
            return CatalogErrors.NotFound;
        }

        var result = item.GenerateGrid(request.Attributes.Select(a => (a.Attribute, a.Values)).ToList());
        if (result.IsFailure)
        {
            return result.Error;
        }

        item.MarkUpdated();
        await repository.SaveChangesAsync(cancellationToken);
        IReadOnlyList<VariantDto> dtos = result.Value.Select(v => new VariantDto(v.Id, v.Attributes, v.Label, v.Sku, v.Barcode, v.Price, v.IsActive)).ToList();
        return Result.Success(dtos);
    }
}

public sealed record UpdateVariantCommand(Guid ItemId, Guid VariantId, string? Sku, string? Barcode, decimal? Price, bool IsActive) : ICommand;

internal sealed class UpdateVariantHandler(ICatalogRepository repository, IClock clock, ICurrentUser user) : ICommandHandler<UpdateVariantCommand>
{
    public async Task<Result> Handle(UpdateVariantCommand r, CancellationToken cancellationToken)
    {
        var item = await repository.GetItemAsync(r.ItemId, cancellationToken);
        if (item is null)
        {
            return CatalogErrors.NotFound;
        }

        if (!string.IsNullOrWhiteSpace(r.Barcode) && await repository.BarcodeExistsAsync([r.Barcode], item.Id, cancellationToken))
        {
            return CatalogErrors.BarcodeDuplicated;
        }

        var result = item.UpdateVariant(r.VariantId, r.Sku, r.Barcode, r.Price, r.IsActive, clock.UtcNow, user.UserId);
        if (result.IsFailure)
        {
            return result;
        }

        item.MarkUpdated();
        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

// ---------- Categorias, marcas e complementos ----------

public sealed record CategoryDto(Guid Id, string Name, string Slug, Guid? ParentId, int Order, bool IsActive, string? ImageUrl);

public sealed record ListCategoriesQuery : IQuery<IReadOnlyList<CategoryDto>>;

internal sealed class ListCategoriesHandler(ICatalogRepository repository) : IQueryHandler<ListCategoriesQuery, IReadOnlyList<CategoryDto>>
{
    public async Task<Result<IReadOnlyList<CategoryDto>>> Handle(ListCategoriesQuery request, CancellationToken cancellationToken)
    {
        IReadOnlyList<CategoryDto> list = (await repository.GetCategoriesAsync(cancellationToken))
            .OrderBy(c => c.Order).ThenBy(c => c.Name)
            .Select(c => new CategoryDto(c.Id, c.Name, c.Slug, c.ParentId, c.Order, c.IsActive, c.ImageUrl))
            .ToList();
        return Result.Success(list);
    }
}

public sealed record SaveCategoryCommand(Guid? Id, string Name, Guid? ParentId, int Order, bool IsActive = true, string? ImageUrl = null) : ICommand<Guid>;

internal sealed class SaveCategoryHandler(ITenantContext tenant, ICatalogRepository repository) : ICommandHandler<SaveCategoryCommand, Guid>
{
    public async Task<Result<Guid>> Handle(SaveCategoryCommand r, CancellationToken cancellationToken)
    {
        if (r.ParentId is { } parentId && await repository.GetCategoryAsync(parentId, cancellationToken) is null)
        {
            return CatalogErrors.NotFound;
        }

        Category category;
        if (r.Id is { } id)
        {
            var found = await repository.GetCategoryAsync(id, cancellationToken);
            if (found is null)
            {
                return CatalogErrors.NotFound;
            }

            category = found;
        }
        else
        {
            var created = Category.Create(tenant.RequireTenantId(), r.Name, r.ParentId, r.Order);
            if (created.IsFailure)
            {
                return created.Error;
            }

            category = created.Value;
            repository.AddCategory(category);
        }

        var updated = category.Update(r.Name, r.ParentId, r.Order, r.IsActive, r.ImageUrl);
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return category.Id;
    }
}

public sealed record BrandDto(Guid Id, string Name);

public sealed record ListBrandsQuery : IQuery<IReadOnlyList<BrandDto>>;

internal sealed class ListBrandsHandler(ICatalogRepository repository) : IQueryHandler<ListBrandsQuery, IReadOnlyList<BrandDto>>
{
    public async Task<Result<IReadOnlyList<BrandDto>>> Handle(ListBrandsQuery request, CancellationToken cancellationToken)
    {
        IReadOnlyList<BrandDto> list = (await repository.GetBrandsAsync(cancellationToken)).OrderBy(b => b.Name).Select(b => new BrandDto(b.Id, b.Name)).ToList();
        return Result.Success(list);
    }
}

public sealed record CreateBrandCommand(string Name) : ICommand<Guid>;

internal sealed class CreateBrandHandler(ITenantContext tenant, ICatalogRepository repository) : ICommandHandler<CreateBrandCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreateBrandCommand request, CancellationToken cancellationToken)
    {
        var existing = (await repository.GetBrandsAsync(cancellationToken)).FirstOrDefault(b => string.Equals(b.Name, request.Name?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            return existing.Id;
        }

        var brand = Brand.Create(tenant.RequireTenantId(), request.Name ?? string.Empty);
        if (brand.IsFailure)
        {
            return brand.Error;
        }

        repository.AddBrand(brand.Value);
        await repository.SaveChangesAsync(cancellationToken);
        return brand.Value.Id;
    }
}

public sealed record ModifierDto(Guid Id, string Name, decimal Price, Guid? LinkedItemId, bool Available, IReadOnlyList<ModifierVariantPrice>? VariantPrices = null);

public sealed record ModifierGroupDto(Guid Id, string Name, int Min, int Max, bool AllowRepeat, string Pricing, IReadOnlyList<ModifierDto> Options, string Kind = "Standard", IReadOnlyList<ModifierVariantLimit>? VariantLimits = null);

public sealed record ListModifierGroupsQuery : IQuery<IReadOnlyList<ModifierGroupDto>>;

internal sealed class ListModifierGroupsHandler(ICatalogRepository repository) : IQueryHandler<ListModifierGroupsQuery, IReadOnlyList<ModifierGroupDto>>
{
    public async Task<Result<IReadOnlyList<ModifierGroupDto>>> Handle(ListModifierGroupsQuery request, CancellationToken cancellationToken)
    {
        IReadOnlyList<ModifierGroupDto> list = (await repository.GetModifierGroupsAsync(cancellationToken))
            .OrderBy(g => g.Name)
            .Select(g => new ModifierGroupDto(g.Id, g.Name, g.Min, g.Max, g.AllowRepeat, g.Pricing.ToString(), g.Options.Select(o => new ModifierDto(o.Id, o.Name, o.Price, o.LinkedItemId, o.Available, o.VariantPrices)).ToList(), g.Kind.ToString(), g.VariantLimits))
            .ToList();
        return Result.Success(list);
    }
}

public sealed record SaveModifierGroupCommand(Guid? Id, string Name, int Min, int Max, bool AllowRepeat, string Pricing, IReadOnlyList<ModifierDto> Options, string? Kind = null, IReadOnlyList<ModifierVariantLimit>? VariantLimits = null) : ICommand<Guid>;

internal sealed class SaveModifierGroupHandler(ITenantContext tenant, ICatalogRepository repository) : ICommandHandler<SaveModifierGroupCommand, Guid>
{
    public async Task<Result<Guid>> Handle(SaveModifierGroupCommand r, CancellationToken cancellationToken)
    {
        var pricing = Enum.TryParse<ModifierPricing>(r.Pricing, true, out var p) ? p : ModifierPricing.Sum;
        var options = r.Options.Select(o => new Modifier(o.Id, o.Name, o.Price, o.LinkedItemId, o.Available, o.VariantPrices is { Count: > 0 } vp ? vp : null));
        var kind = Enum.TryParse<ModifierGroupKind>(r.Kind, true, out var k) ? k : ModifierGroupKind.Standard;
        if (r.Id is { } id)
        {
            var group = await repository.GetModifierGroupAsync(id, cancellationToken);
            if (group is null)
            {
                return CatalogErrors.NotFound;
            }

            var updated = group.Update(r.Name, r.Min, r.Max, r.AllowRepeat, pricing, options);
            if (updated.IsFailure)
            {
                return updated.Error;
            }

            var configured = group.Configure(kind, r.VariantLimits);
            if (configured.IsFailure)
            {
                return configured.Error;
            }

            await repository.SaveChangesAsync(cancellationToken);
            return group.Id;
        }

        var created = ModifierGroup.Create(tenant.RequireTenantId(), r.Name, r.Min, r.Max, r.AllowRepeat, pricing, options);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var setup = created.Value.Configure(kind, r.VariantLimits);
        if (setup.IsFailure)
        {
            return setup.Error;
        }

        repository.AddModifierGroup(created.Value);
        await repository.SaveChangesAsync(cancellationToken);
        return created.Value.Id;
    }
}
