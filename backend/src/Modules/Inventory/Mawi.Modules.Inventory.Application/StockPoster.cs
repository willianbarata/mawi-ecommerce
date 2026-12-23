using Mawi.Application.Abstractions;
using Mawi.Modules.Catalog.Contracts;
using Mawi.Modules.Inventory.Domain;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.Time;

namespace Mawi.Modules.Inventory.Application;

/// <summary>Pedido de movimento. Quantidade com sinal: positiva entra, negativa sai.</summary>
internal sealed record PostRequest(
    Guid ItemId,
    Guid? VariantId,
    Guid LocationId,
    MovementKind Kind,
    decimal Quantity,
    decimal? UnitCost = null,
    MovementSource? Source = null,
    string? LotNumber = null,
    DateOnly? LotExpiresOn = null,
    DateOnly? LotManufacturedOn = null,
    IReadOnlyList<string>? Serials = null);

/// <summary>
/// Serviço de aplicação que faz todo movimento de estoque (RN-INV-01): saldo, custo médio, lotes FEFO e séries.
/// Mantém cache da unidade de trabalho para não duplicar saldo/lote criado na mesma operação.
/// </summary>
internal sealed class StockPoster(ITenantContext tenant, ICurrentUser user, IClock clock, IInventoryRepository repository, ICatalogQueries catalog)
{
    private readonly Dictionary<(Guid, Guid?, Guid), StockItem> _stock = [];
    private readonly Dictionary<Guid, StockLocation> _locations = [];
    private readonly Dictionary<(Guid, Guid?, Guid), List<Lot>> _lots = [];
    private readonly Dictionary<(Guid, Guid?), CatalogItemSnapshot?> _items = [];

    /// <summary>Local informado ou o padrão (criado na primeira vez como "Estoque principal").</summary>
    public async Task<Result<StockLocation>> ResolveLocationAsync(Guid? locationId, CancellationToken cancellationToken)
    {
        if (locationId is { } id)
        {
            if (_locations.TryGetValue(id, out var cached))
            {
                return cached;
            }

            var found = await repository.GetLocationAsync(id, cancellationToken);
            if (found is null)
            {
                return InventoryErrors.LocationNotFound;
            }

            if (!found.IsActive)
            {
                return InventoryErrors.LocationInactive;
            }

            return _locations[id] = found;
        }

        var cachedDefault = _locations.Values.FirstOrDefault(l => l.IsDefault);
        if (cachedDefault is not null)
        {
            return cachedDefault;
        }

        var all = await repository.ListLocationsAsync(false, cancellationToken);
        var location = all.FirstOrDefault(l => l.IsDefault) ?? all.FirstOrDefault();
        if (location is null)
        {
            location = StockLocation.Create(tenant.RequireTenantId(), "Estoque principal", LocationKind.Store, null).Value;
            location.SetDefault(true);
            repository.Add(location);
        }

        return _locations[location.Id] = location;
    }

    public async Task<Result<CatalogItemSnapshot>> GetItemAsync(Guid itemId, Guid? variantId, CancellationToken cancellationToken)
    {
        if (!_items.TryGetValue((itemId, variantId), out var snapshot))
        {
            snapshot = (await catalog.GetForSaleAsync([(itemId, variantId)], cancellationToken)).FirstOrDefault();
            if (snapshot is not null && variantId is not null && snapshot.VariantId != variantId)
            {
                snapshot = null;
            }

            _items[(itemId, variantId)] = snapshot;
        }

        if (snapshot is null)
        {
            return InventoryErrors.ItemNotFound;
        }

        return snapshot.TrackStock ? snapshot : InventoryErrors.ItemNotTracked;
    }

    public async Task<StockItem> GetOrCreateStockAsync(Guid itemId, Guid? variantId, Guid locationId, CancellationToken cancellationToken)
    {
        var key = (itemId, variantId, locationId);
        if (_stock.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var stock = await repository.GetStockAsync(itemId, variantId, locationId, cancellationToken);
        if (stock is null)
        {
            stock = StockItem.Create(tenant.RequireTenantId(), itemId, variantId, locationId);
            repository.Add(stock);
        }

        return _stock[key] = stock;
    }

    /// <summary>Carrega de uma vez itens e saldos de quem nunca teve movimento (portanto sem lotes), para lançar muitos saldos iniciais.</summary>
    public async Task PreloadNewAsync(IReadOnlyCollection<(Guid ItemId, Guid? VariantId)> keys, Guid locationId, CancellationToken cancellationToken)
    {
        foreach (var snapshot in await catalog.GetForSaleAsync(keys, cancellationToken))
        {
            _items[(snapshot.ItemId, snapshot.VariantId)] = snapshot;
        }

        var stock = (await repository.LoadStockAsync(keys.Select(k => k.ItemId).Distinct().ToList(), locationId, cancellationToken))
            .ToDictionary(s => (s.ItemId, s.VariantId));
        foreach (var (itemId, variantId) in keys)
        {
            if (!stock.TryGetValue((itemId, variantId), out var current))
            {
                current = StockItem.Create(tenant.RequireTenantId(), itemId, variantId, locationId);
                repository.Add(current);
            }

            _stock[(itemId, variantId, locationId)] = current;
            _lots[(itemId, variantId, locationId)] = [];
        }
    }

    public async Task<Result<IReadOnlyList<StockMovement>>> PostAsync(PostRequest r, CancellationToken cancellationToken)
    {
        var item = await GetItemAsync(r.ItemId, r.VariantId, cancellationToken);
        if (item.IsFailure)
        {
            return item.Error;
        }

        if (!item.Value.Fractional && decimal.Truncate(r.Quantity) != r.Quantity)
        {
            return InventoryErrors.InvalidQuantity;
        }

        var location = await ResolveLocationAsync(r.LocationId, cancellationToken);
        if (location.IsFailure)
        {
            return location.Error;
        }

        var stock = await GetOrCreateStockAsync(r.ItemId, r.VariantId, r.LocationId, cancellationToken);
        var source = (r.Source ?? new MovementSource()) with { UserId = r.Source?.UserId ?? user.UserId };

        // Séries (IMEI): uma por unidade, validadas antes de mexer no saldo.
        var serialResult = await ApplySerialsAsync(r, cancellationToken);
        if (serialResult.IsFailure)
        {
            return serialResult.Error;
        }

        var parts = await SplitByLotAsync(r, cancellationToken);
        if (parts.IsFailure)
        {
            return parts.Error;
        }

        var movements = new List<StockMovement>();
        foreach (var (lot, quantity) in parts.Value)
        {
            if (lot is not null)
            {
                var changed = lot.Change(quantity);
                if (changed.IsFailure)
                {
                    return changed.Error;
                }
            }

            var serial = r.Serials is { Count: 1 } ? SerialNumber.NormalizeSerial(r.Serials[0]) : null;
            var applied = stock.Apply(r.Kind, quantity, r.UnitCost, location.Value.AllowNegative, source with { LotId = lot?.Id, Serial = serial }, clock.UtcNow);
            if (applied.IsFailure)
            {
                return applied.Error;
            }

            repository.Add(applied.Value);
            movements.Add(applied.Value);
        }

        return movements;
    }

    /// <summary>Entrada com lote: cria/soma o lote. Saída: lote informado ou FEFO; o que não tiver lote sai sem lote.</summary>
    private async Task<Result<IReadOnlyList<(Lot? Lot, decimal Quantity)>>> SplitByLotAsync(PostRequest r, CancellationToken cancellationToken)
    {
        var lots = await LotsAsync(r.ItemId, r.VariantId, r.LocationId, cancellationToken);
        var number = string.IsNullOrWhiteSpace(r.LotNumber) ? null : r.LotNumber.Trim().ToUpperInvariant();
        if (r.Quantity > 0)
        {
            if (number is null)
            {
                return new List<(Lot?, decimal)> { (null, r.Quantity) };
            }

            var lot = lots.FirstOrDefault(l => l.Number == number);
            if (lot is null)
            {
                var created = Lot.Create(tenant.RequireTenantId(), r.ItemId, r.VariantId, r.LocationId, number, r.LotManufacturedOn, r.LotExpiresOn);
                if (created.IsFailure)
                {
                    return created.Error;
                }

                lot = created.Value;
                repository.Add(lot);
                lots.Add(lot);
            }

            return new List<(Lot?, decimal)> { (lot, r.Quantity) };
        }

        var wanted = -r.Quantity;
        if (number is not null)
        {
            var lot = lots.FirstOrDefault(l => l.Number == number);
            return lot is null ? InventoryErrors.InvalidLot : new List<(Lot?, decimal)> { (lot, r.Quantity) };
        }

        if (lots.Count == 0)
        {
            return new List<(Lot?, decimal)> { (null, r.Quantity) };
        }

        // RN-INV-06: FEFO.
        var parts = Lot.AllocateFefo(lots, wanted).Select(p => ((Lot?)p.Lot, -p.Quantity)).ToList();
        var allocated = -parts.Sum(p => p.Item2);
        if (allocated < wanted)
        {
            parts.Add((null, -(wanted - allocated)));
        }

        return parts;
    }

    private async Task<List<Lot>> LotsAsync(Guid itemId, Guid? variantId, Guid locationId, CancellationToken cancellationToken)
    {
        var key = (itemId, variantId, locationId);
        if (!_lots.TryGetValue(key, out var lots))
        {
            lots = (await repository.ListLotsAsync(itemId, variantId, locationId, cancellationToken)).ToList();
            _lots[key] = lots;
        }

        return lots;
    }

    private async Task<Result> ApplySerialsAsync(PostRequest r, CancellationToken cancellationToken)
    {
        if (r.Serials is not { Count: > 0 })
        {
            return Result.Success();
        }

        var normalized = r.Serials.Select(SerialNumber.NormalizeSerial).ToList();
        if (normalized.Count != Math.Abs(r.Quantity) || normalized.Distinct().Count() != normalized.Count)
        {
            return InventoryErrors.SerialCountMismatch;
        }

        var existing = (await repository.FindSerialsAsync(normalized, cancellationToken)).Where(s => s.ItemId == r.ItemId).ToDictionary(s => s.Serial);
        foreach (var serial in normalized)
        {
            existing.TryGetValue(serial, out var found);
            Result result;
            if (r.Quantity > 0)
            {
                if (found is null)
                {
                    var created = SerialNumber.Receive(tenant.RequireTenantId(), r.ItemId, r.VariantId, r.LocationId, serial);
                    if (created.IsFailure)
                    {
                        return created.Error;
                    }

                    repository.Add(created.Value);
                    result = Result.Success();
                }
                else
                {
                    result = found.Status == SerialStatus.InStock && r.Kind != MovementKind.TransferIn ? InventoryErrors.SerialDuplicated
                        : r.Kind == MovementKind.TransferIn ? found.MoveTo(r.LocationId) : found.ReturnToStock(r.LocationId);
                }
            }
            else
            {
                if (found is null || found.Status != SerialStatus.InStock || found.LocationId != r.LocationId)
                {
                    return InventoryErrors.SerialUnavailable;
                }

                result = r.Kind == MovementKind.TransferOut ? Result.Success()
                    : r.Kind == MovementKind.Sale ? found.MarkSold(r.Source?.DocumentId)
                    : SetOut(found);
            }

            if (result.IsFailure)
            {
                return result;
            }
        }

        return Result.Success();
    }

    private static Result SetOut(SerialNumber serial)
    {
        serial.SetStatus(SerialStatus.Defective);
        return Result.Success();
    }
}
