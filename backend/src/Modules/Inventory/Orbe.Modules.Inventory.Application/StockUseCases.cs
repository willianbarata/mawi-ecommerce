using Orbe.Application.Abstractions;
using Orbe.Application.Events;
using Orbe.Application.Messaging;
using Orbe.Application.Pagination;
using Orbe.Modules.Catalog.Contracts;
using Orbe.Modules.Inventory.Contracts;
using Orbe.Modules.Inventory.Domain;
using Orbe.SharedKernel.Domain;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.Time;

namespace Orbe.Modules.Inventory.Application;

// ---------- DTOs ----------

public sealed record LocationDto(Guid Id, string Name, string Kind, Guid? EstablishmentId, bool IsDefault, bool IsActive, bool AllowNegative);

public sealed record StockItemDto(Guid Id, Guid ItemId, Guid? VariantId, string ItemName, string? Sku, string Unit, Guid LocationId, string LocationName, decimal OnHand, decimal Reserved, decimal Available, decimal? Minimum, decimal? Maximum, decimal AverageCost, decimal StockValue, string? Bin, bool BelowMinimum);

public sealed record MovementDto(Guid Id, DateTimeOffset OccurredAt, string Kind, Guid LocationId, decimal Quantity, decimal UnitCost, decimal BalanceAfter, decimal AverageCostAfter, string? DocumentType, Guid? DocumentId, string? Reason, string? LotNumber, string? Serial, Guid? UserId);

public sealed record LotDto(Guid Id, Guid ItemId, Guid? VariantId, Guid LocationId, string Number, DateOnly? ManufacturedOn, DateOnly? ExpiresOn, decimal Quantity);

public sealed record SerialDto(Guid Id, Guid ItemId, Guid? VariantId, Guid? LocationId, string Serial, string Status);

public sealed record AlertDto(string Kind, Guid ItemId, Guid? VariantId, string ItemName, Guid LocationId, string LocationName, decimal OnHand, decimal? Minimum, decimal? SuggestedPurchase, string? LotNumber, DateOnly? ExpiresOn);

internal static class InventoryMapping
{
    public static LocationDto ToDto(StockLocation l) => new(l.Id, l.Name, l.Kind.ToString(), l.EstablishmentId, l.IsDefault, l.IsActive, l.AllowNegative);

    public static LotDto ToDto(Lot l) => new(l.Id, l.ItemId, l.VariantId, l.LocationId, l.Number, l.ManufacturedOn, l.ExpiresOn, l.Quantity);

    public static SerialDto ToDto(SerialNumber s) => new(s.Id, s.ItemId, s.VariantId, s.LocationId, s.Serial, s.Status.ToString());

    /// <summary>Junta nomes do catálogo e dos locais (consultas em lote, sem N+1).</summary>
    public static async Task<IReadOnlyList<StockItemDto>> ToDtosAsync(IReadOnlyList<StockItem> items, ICatalogQueries catalog, IInventoryRepository repository, CancellationToken cancellationToken)
    {
        var snapshots = (await catalog.GetForSaleAsync(items.Select(i => (i.ItemId, i.VariantId)).Distinct(), cancellationToken)).ToDictionary(s => (s.ItemId, s.VariantId));
        var locations = (await repository.ListLocationsAsync(true, cancellationToken)).ToDictionary(l => l.Id);
        return items.Select(i =>
        {
            snapshots.TryGetValue((i.ItemId, i.VariantId), out var s);
            return new StockItemDto(i.Id, i.ItemId, i.VariantId, s?.Name ?? "(item removido)", s?.Sku, s?.Unit ?? "UN", i.LocationId, locations.TryGetValue(i.LocationId, out var l) ? l.Name : "-", i.OnHand, i.Reserved, i.Available, i.Minimum, i.Maximum, i.AverageCost, decimal.Round(Math.Max(0, i.OnHand) * i.AverageCost, 2), i.Bin, i.IsBelowMinimum);
        }).ToList();
    }
}

// ---------- Locais ----------

public sealed record ListLocationsQuery(bool IncludeInactive = false) : IQuery<IReadOnlyList<LocationDto>>;

internal sealed class ListLocationsHandler(IInventoryRepository repository, StockPoster poster) : IQueryHandler<ListLocationsQuery, IReadOnlyList<LocationDto>>
{
    public async Task<Result<IReadOnlyList<LocationDto>>> Handle(ListLocationsQuery request, CancellationToken cancellationToken)
    {
        var list = await repository.ListLocationsAsync(request.IncludeInactive, cancellationToken);
        if (list.Count == 0)
        {
            // Primeiro acesso: cria o local padrão para o negócio já poder lançar.
            await poster.ResolveLocationAsync(null, cancellationToken);
            await repository.SaveChangesAsync(cancellationToken);
            list = await repository.ListLocationsAsync(request.IncludeInactive, cancellationToken);
        }

        IReadOnlyList<LocationDto> dtos = list.Select(InventoryMapping.ToDto).ToList();
        return Result.Success(dtos);
    }
}

public sealed record SaveLocationCommand(Guid? Id, string Name, string Kind, Guid? EstablishmentId, bool AllowNegative = true, bool IsActive = true, bool IsDefault = false) : ICommand<Guid>;

internal sealed class SaveLocationHandler(ITenantContext tenant, IInventoryRepository repository) : ICommandHandler<SaveLocationCommand, Guid>
{
    public async Task<Result<Guid>> Handle(SaveLocationCommand r, CancellationToken cancellationToken)
    {
        var kind = Enum.TryParse<LocationKind>(r.Kind, true, out var k) ? k : LocationKind.Store;
        var all = await repository.ListLocationsAsync(true, cancellationToken);
        StockLocation location;
        if (r.Id is { } id)
        {
            var found = all.FirstOrDefault(l => l.Id == id);
            if (found is null)
            {
                return InventoryErrors.LocationNotFound;
            }

            location = found;
        }
        else
        {
            var created = StockLocation.Create(tenant.RequireTenantId(), r.Name, kind, r.EstablishmentId);
            if (created.IsFailure)
            {
                return created.Error;
            }

            location = created.Value;
            repository.Add(location);
        }

        if (r.IsDefault || !all.Any(l => l.IsDefault && l.Id != location.Id))
        {
            foreach (var other in all.Where(l => l.Id != location.Id))
            {
                other.SetDefault(false);
            }

            location.SetDefault(true);
        }

        var updated = location.Update(r.Name, kind, r.EstablishmentId, r.AllowNegative, r.IsActive);
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return location.Id;
    }
}

// ---------- Saldos ----------

public sealed record SearchStockQuery(Guid? ItemId, Guid? LocationId, bool BelowMinimum = false, int Page = 1, int PageSize = 50) : IQuery<PagedResult<StockItemDto>>;

internal sealed class SearchStockHandler(IInventoryRepository repository, ICatalogQueries catalog) : IQueryHandler<SearchStockQuery, PagedResult<StockItemDto>>
{
    public async Task<Result<PagedResult<StockItemDto>>> Handle(SearchStockQuery r, CancellationToken cancellationToken)
    {
        var page = await repository.SearchStockAsync(r.ItemId, r.LocationId, r.BelowMinimum, new PageRequest(r.Page, r.PageSize), cancellationToken);
        var dtos = await InventoryMapping.ToDtosAsync(page.Items, catalog, repository, cancellationToken);
        return new PagedResult<StockItemDto>(dtos, page.Page, page.PageSize, page.TotalCount);
    }
}

public sealed record SetStockLimitsCommand(Guid ItemId, Guid? VariantId, Guid? LocationId, decimal? Minimum, decimal? Maximum, string? Bin) : ICommand;

internal sealed class SetStockLimitsHandler(IInventoryRepository repository, StockPoster poster) : ICommandHandler<SetStockLimitsCommand>
{
    public async Task<Result> Handle(SetStockLimitsCommand r, CancellationToken cancellationToken)
    {
        var item = await poster.GetItemAsync(r.ItemId, r.VariantId, cancellationToken);
        if (item.IsFailure)
        {
            return item.Error;
        }

        var location = await poster.ResolveLocationAsync(r.LocationId, cancellationToken);
        if (location.IsFailure)
        {
            return location.Error;
        }

        var stock = await poster.GetOrCreateStockAsync(r.ItemId, r.VariantId, location.Value.Id, cancellationToken);
        var result = stock.SetLimits(r.Minimum, r.Maximum, r.Bin);
        if (result.IsFailure)
        {
            return result;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

// ---------- Movimentos manuais ----------

/// <summary>
/// Lançamento manual: entrada avulsa, saldo inicial, ajuste (com sinal) ou perda/quebra.
/// Vendas, devoluções e consumo de OS chegam pelo <see cref="IInventoryService"/>.
/// </summary>
public sealed record PostMovementCommand(
    Guid ItemId,
    Guid? VariantId,
    Guid? LocationId,
    string Kind,
    decimal Quantity,
    decimal? UnitCost = null,
    string? Reason = null,
    string? LotNumber = null,
    DateOnly? LotExpiresOn = null,
    IReadOnlyList<string>? Serials = null) : ICommand<IReadOnlyList<Guid>>;

internal sealed class PostMovementHandler(IInventoryRepository repository, StockPoster poster) : ICommandHandler<PostMovementCommand, IReadOnlyList<Guid>>
{
    private static readonly MovementKind[] Allowed = [MovementKind.PurchaseIn, MovementKind.InitialBalance, MovementKind.Adjustment, MovementKind.Loss];

    public async Task<Result<IReadOnlyList<Guid>>> Handle(PostMovementCommand r, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<MovementKind>(r.Kind, true, out var kind) || !Allowed.Contains(kind))
        {
            return InventoryErrors.KindNotAllowed;
        }

        if (kind is MovementKind.Adjustment or MovementKind.Loss && string.IsNullOrWhiteSpace(r.Reason))
        {
            return InventoryErrors.ReasonRequired;
        }

        // Perda sempre sai; entrada e saldo inicial sempre entram; ajuste respeita o sinal informado.
        var quantity = kind switch
        {
            MovementKind.Loss => -Math.Abs(r.Quantity),
            MovementKind.PurchaseIn or MovementKind.InitialBalance => Math.Abs(r.Quantity),
            _ => r.Quantity,
        };

        var location = await poster.ResolveLocationAsync(r.LocationId, cancellationToken);
        if (location.IsFailure)
        {
            return location.Error;
        }

        var posted = await poster.PostAsync(new PostRequest(r.ItemId, r.VariantId, location.Value.Id, kind, quantity, r.UnitCost, new MovementSource(Reason: r.Reason), r.LotNumber, r.LotExpiresOn, null, r.Serials), cancellationToken);
        if (posted.IsFailure)
        {
            return posted.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        IReadOnlyList<Guid> ids = posted.Value.Select(m => m.Id).ToList();
        return Result.Success(ids);
    }
}

public sealed record TransferStockCommand(Guid ItemId, Guid? VariantId, Guid FromLocationId, Guid ToLocationId, decimal Quantity, string? LotNumber = null, IReadOnlyList<string>? Serials = null, string? Reason = null) : ICommand<Guid>;

/// <summary>Transferência entre locais: saída e entrada pelo mesmo custo médio de origem, ligadas pelo mesmo id.</summary>
internal sealed class TransferStockHandler(IInventoryRepository repository, StockPoster poster) : ICommandHandler<TransferStockCommand, Guid>
{
    public async Task<Result<Guid>> Handle(TransferStockCommand r, CancellationToken cancellationToken)
    {
        if (r.FromLocationId == r.ToLocationId)
        {
            return InventoryErrors.SameLocation;
        }

        if (r.Quantity <= 0)
        {
            return InventoryErrors.InvalidQuantity;
        }

        var to = await poster.ResolveLocationAsync(r.ToLocationId, cancellationToken);
        if (to.IsFailure)
        {
            return to.Error;
        }

        var transferId = Ids.New();
        var source = new MovementSource(StockDocumentTypes.Transfer, transferId, r.Reason, TransferId: transferId);
        var outbound = await poster.PostAsync(new PostRequest(r.ItemId, r.VariantId, r.FromLocationId, MovementKind.TransferOut, -r.Quantity, null, source, r.LotNumber, Serials: r.Serials), cancellationToken);
        if (outbound.IsFailure)
        {
            return outbound.Error;
        }

        // O lote acompanha a mercadoria (cada parcela FEFO vira um lote no destino).
        var lots = (await repository.ListLotsAsync(r.ItemId, r.VariantId, r.FromLocationId, cancellationToken)).ToDictionary(l => l.Id);
        foreach (var movement in outbound.Value)
        {
            var lot = movement.LotId is { } lotId && lots.TryGetValue(lotId, out var l) ? l : null;
            var inbound = await poster.PostAsync(
                new PostRequest(r.ItemId, r.VariantId, r.ToLocationId, MovementKind.TransferIn, -movement.Quantity, movement.UnitCost, source, lot?.Number, lot?.ExpiresOn, lot?.ManufacturedOn, outbound.Value.Count == 1 ? r.Serials : null),
                cancellationToken);
            if (inbound.IsFailure)
            {
                return inbound.Error;
            }
        }

        await repository.SaveChangesAsync(cancellationToken);
        return transferId;
    }
}

// ---------- Consultas ----------

public sealed record KardexQuery(Guid ItemId, Guid? VariantId, Guid? LocationId, int Page = 1, int PageSize = 50) : IQuery<PagedResult<MovementDto>>;

internal sealed class KardexHandler(IInventoryRepository repository) : IQueryHandler<KardexQuery, PagedResult<MovementDto>>
{
    public async Task<Result<PagedResult<MovementDto>>> Handle(KardexQuery r, CancellationToken cancellationToken)
    {
        var page = await repository.KardexAsync(r.ItemId, r.VariantId, r.LocationId, new PageRequest(r.Page, r.PageSize), cancellationToken);
        var lots = (await repository.ListLotsAsync(r.ItemId, r.VariantId, null, cancellationToken)).ToDictionary(l => l.Id, l => l.Number);
        var items = page.Items.Select(m => new MovementDto(
            m.Id, m.OccurredAt, m.Kind.ToString(), m.LocationId, m.Quantity, m.UnitCost, m.BalanceAfter, m.AverageCostAfter, m.DocumentType, m.DocumentId, m.Reason,
            m.LotId is { } id && lots.TryGetValue(id, out var n) ? n : null, m.Serial, m.UserId)).ToList();
        return new PagedResult<MovementDto>(items, page.Page, page.PageSize, page.TotalCount);
    }
}

public sealed record ListLotsQuery(Guid ItemId, Guid? VariantId, Guid? LocationId) : IQuery<IReadOnlyList<LotDto>>;

internal sealed class ListLotsHandler(IInventoryRepository repository) : IQueryHandler<ListLotsQuery, IReadOnlyList<LotDto>>
{
    public async Task<Result<IReadOnlyList<LotDto>>> Handle(ListLotsQuery r, CancellationToken cancellationToken)
    {
        IReadOnlyList<LotDto> list = (await repository.ListLotsAsync(r.ItemId, r.VariantId, r.LocationId, cancellationToken))
            .OrderBy(l => l.ExpiresOn ?? DateOnly.MaxValue).Select(InventoryMapping.ToDto).ToList();
        return Result.Success(list);
    }
}

public sealed record SearchSerialsQuery(string? Q, Guid? ItemId) : IQuery<IReadOnlyList<SerialDto>>;

internal sealed class SearchSerialsHandler(IInventoryRepository repository) : IQueryHandler<SearchSerialsQuery, IReadOnlyList<SerialDto>>
{
    public async Task<Result<IReadOnlyList<SerialDto>>> Handle(SearchSerialsQuery r, CancellationToken cancellationToken)
    {
        IReadOnlyList<SerialDto> list = (await repository.SearchSerialsAsync(r.Q, r.ItemId, cancellationToken)).Select(InventoryMapping.ToDto).ToList();
        return Result.Success(list);
    }
}

/// <summary>RN-INV-07: abaixo do mínimo (com sugestão de compra até o máximo) e lotes vencendo em X dias.</summary>
public sealed record StockAlertsQuery(int ExpiringInDays = 30) : IQuery<IReadOnlyList<AlertDto>>;

internal sealed class StockAlertsHandler(IInventoryRepository repository, ICatalogQueries catalog, IClock clock) : IQueryHandler<StockAlertsQuery, IReadOnlyList<AlertDto>>
{
    public async Task<Result<IReadOnlyList<AlertDto>>> Handle(StockAlertsQuery r, CancellationToken cancellationToken)
    {
        var below = (await repository.SearchStockAsync(null, null, true, new PageRequest(1, 200), cancellationToken)).Items;
        var until = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime).AddDays(Math.Clamp(r.ExpiringInDays, 0, 365));
        var lots = await repository.ExpiringLotsAsync(until, cancellationToken);

        var keys = below.Select(s => (s.ItemId, s.VariantId)).Concat(lots.Select(l => (l.ItemId, l.VariantId))).Distinct();
        var names = (await catalog.GetForSaleAsync(keys, cancellationToken)).ToDictionary(s => (s.ItemId, s.VariantId), s => s.Name);
        var locations = (await repository.ListLocationsAsync(true, cancellationToken)).ToDictionary(l => l.Id, l => l.Name);
        string Name(Guid itemId, Guid? variantId) => names.TryGetValue((itemId, variantId), out var n) ? n : "(item removido)";
        string Loc(Guid id) => locations.TryGetValue(id, out var n) ? n : "-";

        var alerts = below.Select(s => new AlertDto("below_minimum", s.ItemId, s.VariantId, Name(s.ItemId, s.VariantId), s.LocationId, Loc(s.LocationId), s.OnHand, s.Minimum, (s.Maximum ?? s.Minimum) - s.OnHand, null, null))
            .Concat(lots.Select(l => new AlertDto("expiring_lot", l.ItemId, l.VariantId, Name(l.ItemId, l.VariantId), l.LocationId, Loc(l.LocationId), l.Quantity, null, null, l.Number, l.ExpiresOn)))
            .ToList();
        IReadOnlyList<AlertDto> result = alerts;
        return Result.Success(result);
    }
}

// ---------- Eventos ----------

internal sealed class PublishStockLevelChanged(IEventBus bus, ITenantContext tenant) : IDomainEventHandler<StockLevelChangedDomainEvent>
{
    public Task Handle(StockLevelChangedDomainEvent e, CancellationToken cancellationToken)
    {
        bus.Publish(new StockLevelChangedIntegrationEvent(tenant.RequireTenantId(), e.ItemId, e.VariantId, e.LocationId, e.OnHand, e.Available));
        return Task.CompletedTask;
    }
}

internal sealed class PublishStockBelowMinimum(IEventBus bus, ITenantContext tenant) : IDomainEventHandler<StockBelowMinimumDomainEvent>
{
    public Task Handle(StockBelowMinimumDomainEvent e, CancellationToken cancellationToken)
    {
        bus.Publish(new StockBelowMinimumIntegrationEvent(tenant.RequireTenantId(), e.ItemId, e.VariantId, e.LocationId, e.OnHand, e.Minimum));
        return Task.CompletedTask;
    }
}
