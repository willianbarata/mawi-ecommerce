using Mawi.Application.Abstractions;
using Mawi.Application.Messaging;
using Mawi.Modules.Catalog.Contracts;
using Mawi.Modules.Inventory.Contracts;
using Mawi.Modules.Inventory.Domain;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.Time;

namespace Mawi.Modules.Inventory.Application;

public sealed record CountLineDto(Guid ItemId, Guid? VariantId, string ItemName, string? Sku, decimal? Expected, decimal? Counted, decimal? Difference);

public sealed record CountDto(Guid Id, string Name, Guid LocationId, bool Blind, string Status, int Lines, int CountedLines, int Divergences, DateTimeOffset? ApprovedAt, IReadOnlyList<CountLineDto> Items);

public sealed record CountListItemDto(Guid Id, string Name, Guid LocationId, bool Blind, string Status, int Lines, int CountedLines);

/// <summary>Abre o inventário tirando a "foto" do saldo atual do local (todos os itens ou só os escolhidos).</summary>
public sealed record OpenCountCommand(Guid? LocationId, string? Name, bool Blind = true, IReadOnlyList<Guid>? ItemIds = null) : ICommand<Guid>;

internal sealed class OpenCountHandler(ITenantContext tenant, IInventoryRepository repository, StockPoster poster) : ICommandHandler<OpenCountCommand, Guid>
{
    public async Task<Result<Guid>> Handle(OpenCountCommand r, CancellationToken cancellationToken)
    {
        var location = await poster.ResolveLocationAsync(r.LocationId, cancellationToken);
        if (location.IsFailure)
        {
            return location.Error;
        }

        var stock = await repository.ListStockAtLocationAsync(location.Value.Id, cancellationToken);
        if (r.ItemIds is { Count: > 0 } ids)
        {
            stock = stock.Where(s => ids.Contains(s.ItemId)).ToList();
        }

        var count = InventoryCount.Open(tenant.RequireTenantId(), location.Value.Id, r.Name, r.Blind, stock.Select(s => (s.ItemId, s.VariantId, s.OnHand)));
        if (count.IsFailure)
        {
            return count.Error;
        }

        repository.Add(count.Value);
        await repository.SaveChangesAsync(cancellationToken);
        return count.Value.Id;
    }
}

public sealed record GetCountQuery(Guid Id) : IQuery<CountDto>;

/// <summary>Contagem cega: quem só conta não vê o saldo esperado nem a diferença enquanto o inventário está aberto.</summary>
internal sealed class GetCountHandler(IInventoryRepository repository, ICatalogQueries catalog, ICurrentUser user) : IQueryHandler<GetCountQuery, CountDto>
{
    public async Task<Result<CountDto>> Handle(GetCountQuery r, CancellationToken cancellationToken)
    {
        var count = await repository.GetCountAsync(r.Id, cancellationToken);
        if (count is null)
        {
            return InventoryErrors.CountNotFound;
        }

        var hide = count.Blind && count.Status == CountStatus.Open && !user.HasPermission(InventoryPermissions.CountsApprove);
        var names = (await catalog.GetForSaleAsync(count.Lines.Select(l => (l.ItemId, l.VariantId)), cancellationToken)).ToDictionary(s => (s.ItemId, s.VariantId));
        var lines = count.Lines.Select(l =>
        {
            names.TryGetValue((l.ItemId, l.VariantId), out var s);
            return new CountLineDto(l.ItemId, l.VariantId, s?.Name ?? "(item removido)", s?.Sku, hide ? null : l.Expected, l.Counted, hide || l.Counted is null ? null : l.Difference);
        }).OrderBy(l => l.ItemName).ToList();
        return new CountDto(count.Id, count.Name, count.LocationId, count.Blind, count.Status.ToString(), count.Lines.Count, count.Lines.Count(l => l.Counted is not null), hide ? 0 : count.Divergences.Count, count.ApprovedAt, lines);
    }
}

public sealed record ListCountsQuery : IQuery<IReadOnlyList<CountListItemDto>>;

internal sealed class ListCountsHandler(IInventoryRepository repository) : IQueryHandler<ListCountsQuery, IReadOnlyList<CountListItemDto>>
{
    public async Task<Result<IReadOnlyList<CountListItemDto>>> Handle(ListCountsQuery r, CancellationToken cancellationToken)
    {
        IReadOnlyList<CountListItemDto> list = (await repository.ListCountsAsync(cancellationToken))
            .Select(c => new CountListItemDto(c.Id, c.Name, c.LocationId, c.Blind, c.Status.ToString(), c.Lines.Count, c.Lines.Count(l => l.Counted is not null))).ToList();
        return Result.Success(list);
    }
}

/// <summary>Registra a contagem de um item (substitui, ou soma com <c>Add</c> para bipagem com leitor).</summary>
public sealed record RecordCountCommand(Guid CountId, Guid ItemId, Guid? VariantId, decimal Quantity, bool Add = false) : ICommand;

internal sealed class RecordCountHandler(IInventoryRepository repository, StockPoster poster) : ICommandHandler<RecordCountCommand>
{
    public async Task<Result> Handle(RecordCountCommand r, CancellationToken cancellationToken)
    {
        var count = await repository.GetCountAsync(r.CountId, cancellationToken);
        if (count is null)
        {
            return InventoryErrors.CountNotFound;
        }

        var item = await poster.GetItemAsync(r.ItemId, r.VariantId, cancellationToken);
        if (item.IsFailure)
        {
            return item.Error;
        }

        var result = count.Record(r.ItemId, r.VariantId, r.Quantity, r.Add);
        if (result.IsSuccess)
        {
            await repository.SaveChangesAsync(cancellationToken);
        }

        return result;
    }
}

public sealed record ApproveCountCommand(Guid CountId) : ICommand;

/// <summary>CA-INV-03: só a aprovação gera os ajustes (diferença entre contado e a foto do saldo na abertura).</summary>
internal sealed class ApproveCountHandler(IInventoryRepository repository, StockPoster poster, ICurrentUser user, IClock clock) : ICommandHandler<ApproveCountCommand>
{
    public async Task<Result> Handle(ApproveCountCommand r, CancellationToken cancellationToken)
    {
        var count = await repository.GetCountAsync(r.CountId, cancellationToken);
        if (count is null)
        {
            return InventoryErrors.CountNotFound;
        }

        var approved = count.Approve(user.UserId, clock.UtcNow);
        if (approved.IsFailure)
        {
            return approved;
        }

        var source = new MovementSource(StockDocumentTypes.InventoryCount, count.Id, $"Inventário: {count.Name}");
        foreach (var line in count.Divergences)
        {
            var posted = await poster.PostAsync(new PostRequest(line.ItemId, line.VariantId, count.LocationId, MovementKind.Count, line.Difference, null, source), cancellationToken);
            if (posted.IsFailure)
            {
                return posted.Error;
            }
        }

        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed record CancelCountCommand(Guid CountId) : ICommand;

internal sealed class CancelCountHandler(IInventoryRepository repository) : ICommandHandler<CancelCountCommand>
{
    public async Task<Result> Handle(CancelCountCommand r, CancellationToken cancellationToken)
    {
        var count = await repository.GetCountAsync(r.CountId, cancellationToken);
        if (count is null)
        {
            return InventoryErrors.CountNotFound;
        }

        var result = count.Cancel();
        if (result.IsSuccess)
        {
            await repository.SaveChangesAsync(cancellationToken);
        }

        return result;
    }
}

/// <summary>Implementação do contrato usado por vendas, PDV, e-commerce e OS.</summary>
internal sealed class InventoryService(IInventoryRepository repository, StockPoster poster) : IInventoryService
{
    public async Task<IReadOnlyList<StockLevel>> GetLevelsAsync(IEnumerable<(Guid ItemId, Guid? VariantId)> items, Guid? locationId, CancellationToken cancellationToken)
    {
        var wanted = items.ToList();
        var stock = await repository.ListStockAsync(wanted.Select(w => w.ItemId).Distinct().ToList(), locationId, cancellationToken);
        return stock.Where(s => wanted.Contains((s.ItemId, s.VariantId)))
            .Select(s => new StockLevel(s.ItemId, s.VariantId, s.LocationId, s.OnHand, s.Reserved, s.Available)).ToList();
    }

    public Task<Result> IssueAsync(Guid? locationId, IReadOnlyList<StockRequestLine> lines, string documentType, Guid documentId, CancellationToken cancellationToken) =>
        PostAsync(locationId, lines, documentType, documentId, -1, cancellationToken);

    public Task<Result> ReturnAsync(Guid? locationId, IReadOnlyList<StockRequestLine> lines, string documentType, Guid documentId, CancellationToken cancellationToken) =>
        PostAsync(locationId, lines, documentType, documentId, 1, cancellationToken);

    public async Task<Result> ReserveAsync(Guid? locationId, IReadOnlyList<StockRequestLine> lines, CancellationToken cancellationToken)
    {
        var location = await poster.ResolveLocationAsync(locationId, cancellationToken);
        if (location.IsFailure)
        {
            return location.Error;
        }

        foreach (var line in lines)
        {
            var item = await poster.GetItemAsync(line.ItemId, line.VariantId, cancellationToken);
            if (item.IsFailure)
            {
                if (item.Error == InventoryErrors.ItemNotTracked)
                {
                    continue;
                }

                return item.Error;
            }

            var stock = await poster.GetOrCreateStockAsync(line.ItemId, line.VariantId, location.Value.Id, cancellationToken);
            var reserved = stock.Reserve(line.Quantity, location.Value.AllowNegative);
            if (reserved.IsFailure)
            {
                return reserved;
            }
        }

        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public Task<IReadOnlySet<(Guid ItemId, Guid? VariantId)>> WithMovementsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken) =>
        repository.WithMovementsAsync(itemIds, cancellationToken);

    public async Task<Result<decimal>> SetInitialBalancesAsync(IReadOnlyList<InitialBalanceLine> lines, CancellationToken cancellationToken)
    {
        var moved = await repository.WithMovementsAsync(lines.Select(l => l.ItemId).Distinct().ToList(), cancellationToken);
        var pending = lines.Where(l => l.Quantity > 0 && !moved.Contains((l.ItemId, l.VariantId))).ToList();
        if (pending.Count == 0)
        {
            return 0m;
        }

        var location = await poster.ResolveLocationAsync(null, cancellationToken);
        if (location.IsFailure)
        {
            return location.Error;
        }

        await poster.PreloadNewAsync(pending.Select(l => (l.ItemId, l.VariantId)).Distinct().ToList(), location.Value.Id, cancellationToken);
        foreach (var line in pending)
        {
            var posted = await poster.PostAsync(
                new PostRequest(line.ItemId, line.VariantId, location.Value.Id, MovementKind.InitialBalance, line.Quantity, line.UnitCost, new MovementSource(Reason: "Importação de planilha")),
                cancellationToken);
            if (posted.IsFailure)
            {
                return posted.Error;
            }
        }

        await repository.SaveChangesAsync(cancellationToken);
        return pending.Sum(l => l.Quantity);
    }

    public async Task ReleaseAsync(Guid? locationId, IReadOnlyList<StockRequestLine> lines, CancellationToken cancellationToken)
    {
        var location = await poster.ResolveLocationAsync(locationId, cancellationToken);
        if (location.IsFailure)
        {
            return;
        }

        foreach (var line in lines)
        {
            if (await repository.GetStockAsync(line.ItemId, line.VariantId, location.Value.Id, cancellationToken) is { } stock)
            {
                stock.Release(line.Quantity);
            }
        }

        await repository.SaveChangesAsync(cancellationToken);
    }

    private async Task<Result> PostAsync(Guid? locationId, IReadOnlyList<StockRequestLine> lines, string documentType, Guid documentId, int sign, CancellationToken cancellationToken)
    {
        var location = await poster.ResolveLocationAsync(locationId, cancellationToken);
        if (location.IsFailure)
        {
            return location.Error;
        }

        var kind = (documentType, sign) switch
        {
            (StockDocumentTypes.ServiceOrder, < 0) => MovementKind.ServiceOrderConsumption,
            (_, < 0) => MovementKind.Sale,
            _ => MovementKind.Return,
        };

        foreach (var line in lines)
        {
            var posted = await poster.PostAsync(
                new PostRequest(line.ItemId, line.VariantId, location.Value.Id, kind, sign * line.Quantity, null, new MovementSource(documentType, documentId), line.LotNumber, Serials: line.Serials),
                cancellationToken);
            if (posted.IsFailure)
            {
                // Serviço não controla estoque: segue sem erro.
                if (posted.Error == InventoryErrors.ItemNotTracked)
                {
                    continue;
                }

                return posted.Error;
            }
        }

        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
