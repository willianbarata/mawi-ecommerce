using Mawi.Application.Abstractions;
using Mawi.Application.Messaging;
using Mawi.Modules.Catalog.Contracts;
using Mawi.Modules.Catalog.Domain;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.Time;

namespace Mawi.Modules.Catalog.Application;

public interface IPricingRepository
{
    Task<IReadOnlyList<PriceList>> ListPriceListsAsync(bool onlyActive, CancellationToken cancellationToken);

    Task<PriceList?> GetPriceListAsync(Guid id, CancellationToken cancellationToken);

    void Add(PriceList list);

    Task<IReadOnlyList<Promotion>> ListPromotionsAsync(bool onlyActive, CancellationToken cancellationToken);

    Task<Promotion?> GetPromotionAsync(Guid id, CancellationToken cancellationToken);

    void Add(Promotion promotion);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

// ---------- DTOs ----------

public sealed record PriceListEntryDto(Guid ItemId, Guid? VariantId, decimal MinQuantity, decimal Price);

public sealed record PriceListDto(Guid Id, string Name, Guid? CustomerId, string? CustomerTag, string? Channel, Guid? EstablishmentId, DateTimeOffset? ValidFrom, DateTimeOffset? ValidUntil, bool IsActive, IReadOnlyList<PriceListEntryDto> Entries);

public sealed record PromotionDto(
    Guid Id,
    string Name,
    string Kind,
    decimal Value,
    int? BuyQuantity,
    int? PayQuantity,
    IReadOnlyList<Guid> ItemIds,
    IReadOnlyList<Guid> CategoryIds,
    IReadOnlyList<string> Channels,
    IReadOnlyList<int> DaysOfWeek,
    TimeOnly? StartTime,
    TimeOnly? EndTime,
    DateTimeOffset? ValidFrom,
    DateTimeOffset? ValidUntil,
    int? MaxUnitsPerOrder,
    bool IsActive);

internal static class PricingMapping
{
    public static PriceListDto ToDto(PriceList l) => new(l.Id, l.Name, l.CustomerId, l.CustomerTag, l.Channel, l.EstablishmentId, l.ValidFrom, l.ValidUntil, l.IsActive,
        l.Entries.Select(e => new PriceListEntryDto(e.ItemId, e.VariantId, e.MinQuantity, e.Price)).ToList());

    public static PromotionDto ToDto(Promotion p) => new(p.Id, p.Name, p.Kind.ToString(), p.Value, p.BuyQuantity, p.PayQuantity, p.ItemIds, p.CategoryIds, p.Channels, p.DaysOfWeek, p.StartTime, p.EndTime, p.ValidFrom, p.ValidUntil, p.MaxUnitsPerOrder, p.IsActive);
}

// ---------- Tabelas de preço ----------

public sealed record ListPriceListsQuery : IQuery<IReadOnlyList<PriceListDto>>;

internal sealed class ListPriceListsHandler(IPricingRepository repository) : IQueryHandler<ListPriceListsQuery, IReadOnlyList<PriceListDto>>
{
    public async Task<Result<IReadOnlyList<PriceListDto>>> Handle(ListPriceListsQuery request, CancellationToken cancellationToken)
    {
        IReadOnlyList<PriceListDto> list = (await repository.ListPriceListsAsync(false, cancellationToken)).Select(PricingMapping.ToDto).ToList();
        return Result.Success(list);
    }
}

public sealed record GetPriceListQuery(Guid Id) : IQuery<PriceListDto>;

internal sealed class GetPriceListHandler(IPricingRepository repository) : IQueryHandler<GetPriceListQuery, PriceListDto>
{
    public async Task<Result<PriceListDto>> Handle(GetPriceListQuery r, CancellationToken cancellationToken) =>
        await repository.GetPriceListAsync(r.Id, cancellationToken) is { } l ? PricingMapping.ToDto(l) : PricingErrors.PriceListNotFound;
}

public sealed record SavePriceListCommand(
    Guid? Id,
    string Name,
    Guid? CustomerId,
    string? CustomerTag,
    string? Channel,
    Guid? EstablishmentId,
    DateTimeOffset? ValidFrom,
    DateTimeOffset? ValidUntil,
    IReadOnlyList<PriceListEntryDto> Entries,
    bool IsActive = true) : ICommand<Guid>;

internal sealed class SavePriceListHandler(ITenantContext tenant, IPricingRepository repository, ICatalogRepository catalog) : ICommandHandler<SavePriceListCommand, Guid>
{
    public async Task<Result<Guid>> Handle(SavePriceListCommand r, CancellationToken cancellationToken)
    {
        var entries = (r.Entries ?? []).Select(e => new PriceListEntry(e.ItemId, e.VariantId, e.MinQuantity <= 0 ? 1 : e.MinQuantity, e.Price)).ToList();
        var known = (await catalog.GetItemsAsync(entries.Select(e => e.ItemId).Distinct(), cancellationToken)).Select(i => i.Id).ToHashSet();
        if (entries.Any(e => !known.Contains(e.ItemId)))
        {
            return CatalogErrors.NotFound;
        }

        if (r.Id is { } id)
        {
            var list = await repository.GetPriceListAsync(id, cancellationToken);
            if (list is null)
            {
                return PricingErrors.PriceListNotFound;
            }

            var updated = list.Update(r.Name, r.CustomerId, r.CustomerTag, r.Channel, r.EstablishmentId, r.ValidFrom, r.ValidUntil, r.IsActive, entries);
            if (updated.IsFailure)
            {
                return updated.Error;
            }

            await repository.SaveChangesAsync(cancellationToken);
            return list.Id;
        }

        var created = PriceList.Create(tenant.RequireTenantId(), r.Name, r.CustomerId, r.CustomerTag, r.Channel, r.EstablishmentId, r.ValidFrom, r.ValidUntil, entries);
        if (created.IsFailure)
        {
            return created.Error;
        }

        repository.Add(created.Value);
        await repository.SaveChangesAsync(cancellationToken);
        return created.Value.Id;
    }
}

// ---------- Promoções ----------

public sealed record ListPromotionsQuery : IQuery<IReadOnlyList<PromotionDto>>;

internal sealed class ListPromotionsHandler(IPricingRepository repository) : IQueryHandler<ListPromotionsQuery, IReadOnlyList<PromotionDto>>
{
    public async Task<Result<IReadOnlyList<PromotionDto>>> Handle(ListPromotionsQuery request, CancellationToken cancellationToken)
    {
        IReadOnlyList<PromotionDto> list = (await repository.ListPromotionsAsync(false, cancellationToken)).Select(PricingMapping.ToDto).ToList();
        return Result.Success(list);
    }
}

public sealed record GetPromotionQuery(Guid Id) : IQuery<PromotionDto>;

internal sealed class GetPromotionHandler(IPricingRepository repository) : IQueryHandler<GetPromotionQuery, PromotionDto>
{
    public async Task<Result<PromotionDto>> Handle(GetPromotionQuery r, CancellationToken cancellationToken) =>
        await repository.GetPromotionAsync(r.Id, cancellationToken) is { } p ? PricingMapping.ToDto(p) : PricingErrors.PromotionNotFound;
}

public sealed record SavePromotionCommand(
    Guid? Id,
    string Name,
    string Kind,
    decimal Value,
    int? BuyQuantity = null,
    int? PayQuantity = null,
    IReadOnlyList<Guid>? ItemIds = null,
    IReadOnlyList<Guid>? CategoryIds = null,
    IReadOnlyList<string>? Channels = null,
    IReadOnlyList<int>? DaysOfWeek = null,
    TimeOnly? StartTime = null,
    TimeOnly? EndTime = null,
    DateTimeOffset? ValidFrom = null,
    DateTimeOffset? ValidUntil = null,
    int? MaxUnitsPerOrder = null,
    bool IsActive = true) : ICommand<Guid>;

internal sealed class SavePromotionHandler(ITenantContext tenant, IPricingRepository repository) : ICommandHandler<SavePromotionCommand, Guid>
{
    public async Task<Result<Guid>> Handle(SavePromotionCommand r, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<PromotionKind>(r.Kind, true, out var kind))
        {
            return PricingErrors.InvalidPromotionValue;
        }

        var definition = new PromotionDefinition(r.Name, kind, r.Value, r.BuyQuantity, r.PayQuantity, r.ItemIds, r.CategoryIds, r.Channels, r.DaysOfWeek, r.StartTime, r.EndTime, r.ValidFrom, r.ValidUntil, r.MaxUnitsPerOrder);
        if (r.Id is { } id)
        {
            var promotion = await repository.GetPromotionAsync(id, cancellationToken);
            if (promotion is null)
            {
                return PricingErrors.PromotionNotFound;
            }

            var updated = promotion.Update(definition, r.IsActive);
            if (updated.IsFailure)
            {
                return updated.Error;
            }

            await repository.SaveChangesAsync(cancellationToken);
            return promotion.Id;
        }

        var created = Promotion.Create(tenant.RequireTenantId(), definition);
        if (created.IsFailure)
        {
            return created.Error;
        }

        repository.Add(created.Value);
        await repository.SaveChangesAsync(cancellationToken);
        return created.Value.Id;
    }
}

// ---------- Cotação ----------

public sealed record QuotePricesQuery(PriceRequest Request) : IQuery<PriceQuote>;

internal sealed class QuotePricesHandler(IPricingService pricing) : IQueryHandler<QuotePricesQuery, PriceQuote>
{
    public async Task<Result<PriceQuote>> Handle(QuotePricesQuery r, CancellationToken cancellationToken) => await pricing.QuoteAsync(r.Request, cancellationToken);
}

internal sealed class PricingService(ICatalogRepository catalog, IPricingRepository repository, IClock clock) : IPricingService
{
    /// <summary>Fuso padrão do negócio para horários de promoção (configuração por unidade virá com Organização).</summary>
    private static readonly TimeZoneInfo DefaultTimeZone = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    public async Task<PriceQuote> QuoteAsync(PriceRequest request, CancellationToken cancellationToken)
    {
        var items = (await catalog.GetItemsAsync(request.Lines.Select(l => l.ItemId).Distinct(), cancellationToken)).ToDictionary(i => i.Id);
        var lines = request.Lines
            .Select((l, index) => (Line: l, Index: index))
            .Where(x => items.ContainsKey(x.Line.ItemId) && x.Line.Quantity > 0)
            .Select(x => new PricedLine(x.Index, x.Line.ItemId, x.Line.VariantId, items[x.Line.ItemId].CategoryId, x.Line.Quantity, items[x.Line.ItemId].PriceOf(x.Line.VariantId)))
            .ToList();

        var context = new PricingContext(
            request.At ?? clock.UtcNow,
            string.IsNullOrWhiteSpace(request.Channel) ? null : request.Channel.Trim().ToLowerInvariant(),
            request.EstablishmentId,
            request.CustomerId,
            (request.CustomerTags ?? []).Select(t => t.Trim().ToLowerInvariant()).ToHashSet(),
            DefaultTimeZone);

        var result = PriceEngine.Quote(context, lines, await repository.ListPriceListsAsync(true, cancellationToken), await repository.ListPromotionsAsync(true, cancellationToken));
        var byIndex = request.Lines.Select((l, i) => (l, i)).ToDictionary(x => x.i, x => x.l);
        return new PriceQuote(
            result.Lines.Select(q =>
            {
                var item = items[q.ItemId];
                var variant = q.VariantId is { } v ? item.Variants.FirstOrDefault(x => x.Id == v) : null;
                return new PricedLineResult(q.ItemId, q.VariantId, variant is null ? item.Name : $"{item.Name} ({variant.Label})", q.Quantity, q.BasePrice, q.UnitPrice, q.PriceListId, q.Discount, q.PromotionId, q.PromotionName, q.Total);
            }).ToList(),
            result.Subtotal,
            result.Discount,
            result.Total,
            result.FreeShipping,
            result.AppliedPromotions);
    }
}
