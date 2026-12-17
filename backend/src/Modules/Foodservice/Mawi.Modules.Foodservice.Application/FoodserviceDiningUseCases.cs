using Mawi.Application.Abstractions;
using Mawi.Application.Messaging;
using Mawi.Modules.Catalog.Contracts;
using Mawi.Modules.Foodservice.Contracts;
using Mawi.Modules.Foodservice.Domain;
using Mawi.Modules.Pos.Contracts;
using Mawi.Modules.Sales.Contracts;
using Mawi.SharedKernel.Domain;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.Time;

namespace Mawi.Modules.Foodservice.Application;

// ============================================================
// Porta do salão
// ============================================================

public interface IDiningRepository
{
    Task<DiningSettings?> GetSettingsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<DiningArea>> ListAreasAsync(CancellationToken cancellationToken);

    Task<DiningArea?> GetAreaAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<DiningTable>> ListTablesAsync(CancellationToken cancellationToken);

    Task<DiningTable?> GetTableAsync(Guid id, CancellationToken cancellationToken);

    Task<DiningTable?> GetTableByTokenAsync(string token, CancellationToken cancellationToken);

    Task<IReadOnlyList<Tab>> ListOpenTabsAsync(CancellationToken cancellationToken);

    Task<Tab?> GetTabAsync(Guid id, CancellationToken cancellationToken);

    Task<Tab?> GetOpenTabForTableAsync(Guid tableId, CancellationToken cancellationToken);

    Task<IReadOnlyList<KitchenStation>> ListStationsAsync(CancellationToken cancellationToken);

    Task<KitchenStation?> GetStationAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<KitchenTicket>> ListTicketsAsync(Guid? stationId, bool includeDone, DateTimeOffset since, CancellationToken cancellationToken);

    Task<IReadOnlyList<KitchenTicket>> ListTicketsBySourceAsync(Guid sourceId, CancellationToken cancellationToken);

    Task<KitchenTicket?> GetTicketAsync(Guid id, CancellationToken cancellationToken);

    void Add<T>(T entity)
        where T : class;

    void Remove<T>(T entity)
        where T : class;

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

// ============================================================
// DTOs
// ============================================================

public sealed record DiningSettingsDto(decimal ServiceFeePercent, decimal CouvertPerPerson, bool ApproveQrOrders, int KdsWarnMinutes, int KdsLateMinutes);

public sealed record DiningAreaDto(Guid Id, string Name, int Order);

public sealed record DiningTableDto(
    Guid Id,
    Guid AreaId,
    string Number,
    int Seats,
    bool IsActive,
    string QrToken,
    string Status,
    Guid? TabId,
    int? People,
    DateTimeOffset? OpenedAt,
    decimal? Total,
    bool WaiterCalled,
    int AwaitingApproval);

public sealed record TabModifierRequest(Guid GroupId, Guid OptionId, int Quantity);

public sealed record TabItemRequest(Guid ClientId, Guid ItemId, Guid? VariantId, decimal Quantity, string? Notes, IReadOnlyList<TabModifierRequest>? Modifiers);

public sealed record TabItemDto(
    Guid Id,
    Guid ClientId,
    Guid ItemId,
    Guid? VariantId,
    string Name,
    decimal Quantity,
    decimal UnitPrice,
    decimal Total,
    string? Notes,
    IReadOnlyList<string> Modifiers,
    string Status,
    string Source,
    DateTimeOffset AddedAt,
    DateTimeOffset? SentAt,
    string? CancelReason);

public sealed record TabPaymentDto(Guid Id, string Method, decimal Amount, decimal? Received, string? Reference, DateTimeOffset At);

public sealed record TabBillDto(decimal Items, decimal ServiceFeePercent, decimal ServiceFee, decimal Couvert, decimal Total, decimal Paid, decimal Balance, IReadOnlyList<decimal> Parts);

public sealed record TabDto(
    Guid Id,
    Guid? TableId,
    string Label,
    int People,
    string? CustomerName,
    string Status,
    DateTimeOffset OpenedAt,
    DateTimeOffset? ClosedAt,
    bool ServiceFeeRemoved,
    IReadOnlyList<TabItemDto> Items,
    IReadOnlyList<TabPaymentDto> Payments,
    TabBillDto Bill,
    Guid? OrderId,
    long? OrderNumber);

public sealed record KitchenStationDto(Guid Id, string Name, bool IsDefault, Guid? PrintTerminalId, bool ShowOnKds, IReadOnlyList<Guid> CategoryIds, IReadOnlyList<Guid> ItemIds);

public sealed record KitchenTicketItemDto(Guid? SourceItemId, string Name, decimal Quantity, IReadOnlyList<string> Modifiers, string? Notes, bool Canceled);

public sealed record KitchenTicketDto(
    Guid Id,
    Guid StationId,
    string StationName,
    string Source,
    string Label,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? ReadyAt,
    IReadOnlyList<KitchenTicketItemDto> Items);

public sealed record PublicTableItemDto(string Name, decimal Quantity, IReadOnlyList<string> Modifiers, decimal Total, string Status);

public sealed record PublicTableDto(string Number, bool HasTab, IReadOnlyList<PublicTableItemDto> Items, decimal Total, bool BillRequested, bool WaiterCalled, bool ApprovalRequired);

internal static class DiningMapping
{
    public static DiningSettingsDto ToDto(DiningSettings s) => new(s.ServiceFeePercent, s.CouvertPerPerson, s.ApproveQrOrders, s.KdsWarnMinutes, s.KdsLateMinutes);

    public static DiningAreaDto ToDto(DiningArea a) => new(a.Id, a.Name, a.Order);

    public static TabItemDto ToDto(TabItem i) =>
        new(i.Id, i.ClientId, i.ItemId, i.VariantId, i.Name, i.Quantity, i.UnitPrice, i.Total, i.Notes, i.ModifierLabels, i.Status.ToString(), i.Source, i.AddedAt, i.SentAt, i.CancelReason);

    public static TabDto ToDto(Tab t, DiningSettings s, int parts = 1)
    {
        var bill = t.Bill(s.ServiceFeePercent, s.CouvertPerPerson, parts);
        return new TabDto(t.Id, t.TableId, t.Label, t.People, t.CustomerName, t.Status.ToString(), t.OpenedAt, t.ClosedAt, t.ServiceFeeRemoved,
            t.Items.Select(ToDto).ToList(),
            t.Payments.Select(p => new TabPaymentDto(p.Id, p.Method, p.Amount, p.Received, p.Reference, p.At)).ToList(),
            new TabBillDto(bill.Items, t.ServiceFeeRemoved ? 0 : s.ServiceFeePercent, bill.ServiceFee, bill.Couvert, bill.Total, bill.Paid, bill.Balance, bill.Parts),
            t.OrderId, t.OrderNumber);
    }

    public static KitchenStationDto ToDto(KitchenStation s) => new(s.Id, s.Name, s.IsDefault, s.PrintTerminalId, s.ShowOnKds, s.CategoryIds, s.ItemIds);

    public static KitchenTicketDto ToDto(KitchenTicket t) =>
        new(t.Id, t.StationId, t.StationName, t.Source, t.Label, t.Status.ToString(), t.CreatedAt, t.StartedAt, t.ReadyAt,
            t.Items.Select(i => new KitchenTicketItemDto(i.SourceItemId, i.Name, i.Quantity, i.Modifiers, i.Notes, i.Canceled)).ToList());
}

// ============================================================
// Serviços de apoio
// ============================================================

/// <summary>Configurações do salão da empresa (criadas com o padrão na primeira leitura).</summary>
internal sealed class DiningSettingsProvider(IDiningRepository repository, ITenantContext tenant)
{
    public async Task<DiningSettings> GetAsync(CancellationToken cancellationToken)
    {
        var settings = await repository.GetSettingsAsync(cancellationToken);
        if (settings is not null)
        {
            return settings;
        }

        // Padrão só em memória: gravar na leitura disputaria o índice único com requisições simultâneas.
        return DiningSettings.Default(tenant.RequireTenantId());
    }
}

/// <summary>Preço da comanda vem de Vendas (canal do cardápio, promoções, complementos) — nunca do aparelho.</summary>
internal sealed class TabPricer(ISalesTableService sales, IClock clock)
{
    public async Task<Result<IReadOnlyList<TabItem>>> PriceAsync(IReadOnlyList<TabItemRequest> requests, TabItemStatus status, string source, string? by, CancellationToken cancellationToken)
    {
        if (requests.Count == 0 || requests.Any(r => r.Quantity <= 0 || r.Quantity > 999 || r.ClientId == Guid.Empty))
        {
            return FoodserviceErrors.Empty;
        }

        var priced = await sales.PriceAsync(requests.Select(r => new StorefrontOrderLineDraft(r.ItemId, r.VariantId, r.Quantity, r.Notes,
            (r.Modifiers ?? []).Select(m => new StorefrontModifierChoice(m.GroupId, m.OptionId, m.Quantity)).ToList())).ToList(), cancellationToken);
        if (priced.IsFailure)
        {
            return priced.Error;
        }

        var now = clock.UtcNow;
        IReadOnlyList<TabItem> items = requests.Select((r, i) =>
        {
            var p = priced.Value[i];
            return new TabItem(Ids.New(), r.ClientId, r.ItemId, r.VariantId, p.Name, r.Quantity, p.UnitPrice, p.Total, string.IsNullOrWhiteSpace(r.Notes) ? null : r.Notes.Trim()[..Math.Min(r.Notes.Trim().Length, 200)],
                (r.Modifiers ?? []).Select(m => new TabModifier(m.GroupId, m.OptionId, m.Quantity)).ToList(), p.Modifiers, status, source, now, by, null, null);
        }).ToList();
        return Result.Success(items);
    }
}

/// <summary>
/// F8-BE-05/06: separa os itens por praça (item ou categoria → praça; senão a padrão), cria os tickets do KDS e manda a
/// comanda (sem preços, fonte grande) para a fila de impressão do caixa da praça.
/// </summary>
internal sealed class KitchenDispatcher(IDiningRepository repository, ICatalogMenu menu, IPosPrintQueue print, ITenantContext tenant, IClock clock)
{
    public sealed record Line(Guid? SourceItemId, Guid ItemId, string Name, decimal Quantity, IReadOnlyList<string> Modifiers, string? Notes);

    public async Task<IReadOnlyList<KitchenTicket>> DispatchAsync(string source, Guid sourceId, string label, IReadOnlyList<Line> lines, CancellationToken cancellationToken)
    {
        if (lines.Count == 0)
        {
            return [];
        }

        var stations = await repository.ListStationsAsync(cancellationToken);
        if (stations.Count == 0)
        {
            return [];
        }

        var categories = (await menu.GetMenuAsync(SalesChannels.Menu, cancellationToken)).Items.ToDictionary(i => i.Id, i => i.CategoryId);
        var now = clock.UtcNow;
        var tickets = new List<KitchenTicket>();
        foreach (var group in lines
                     .SelectMany(l => KitchenRouting.Route(stations, l.ItemId, categories.GetValueOrDefault(l.ItemId)).Select(s => (Station: s, Line: l)))
                     .GroupBy(x => x.Station))
        {
            var ticket = KitchenTicket.Create(tenant.RequireTenantId(), group.Key, source, sourceId, label,
                group.Select(x => new KitchenTicketItem(x.Line.SourceItemId, x.Line.Name, x.Line.Quantity, x.Line.Modifiers, x.Line.Notes, false)), now);
            repository.Add(ticket);
            tickets.Add(ticket);
        }

        await repository.SaveChangesAsync(cancellationToken);
        foreach (var ticket in tickets)
        {
            var station = stations.First(s => s.Id == ticket.StationId);
            if (station.PrintTerminalId is { } terminal)
            {
                await print.EnqueueAsync(terminal, $"{ticket.Label} · {ticket.StationName}", KitchenSlip(ticket, now), cancellationToken);
            }
        }

        return tickets;
    }

    /// <summary>RN-FOOD-05: item cancelado depois de enviado aparece riscado e a praça recebe o aviso.</summary>
    public async Task CancelAsync(Guid sourceId, Guid sourceItemId, string itemName, string reason, CancellationToken cancellationToken)
    {
        var stations = await repository.ListStationsAsync(cancellationToken);
        foreach (var ticket in await repository.ListTicketsBySourceAsync(sourceId, cancellationToken))
        {
            if (!ticket.CancelItem(sourceItemId))
            {
                continue;
            }

            if (stations.FirstOrDefault(s => s.Id == ticket.StationId)?.PrintTerminalId is { } terminal)
            {
                await print.EnqueueAsync(terminal, $"CANCELADO · {ticket.Label}",
                [
                    new PosPrintLine("text", "*** CANCELADO ***", "center", true, 2),
                    new PosPrintLine("text", ticket.Label, "center", true, 2),
                    new PosPrintLine("text", itemName, "left", true, 2),
                    new PosPrintLine("text", $"Motivo: {reason}"),
                    new PosPrintLine("feed"),
                    new PosPrintLine("cut"),
                ], cancellationToken);
            }
        }

        await repository.SaveChangesAsync(cancellationToken);
    }

    private static List<PosPrintLine> KitchenSlip(KitchenTicket ticket, DateTimeOffset now)
    {
        var local = TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(FoodserviceSettings.TimeZoneId));
        var lines = new List<PosPrintLine>
        {
            new("text", ticket.StationName.ToUpperInvariant(), "center", true),
            new("text", ticket.Label, "center", true, 2),
            new("text", local.ToString("dd/MM HH:mm"), "center"),
            new("line"),
        };
        foreach (var item in ticket.Items)
        {
            lines.Add(new PosPrintLine("text", $"{item.Quantity:0.###} x {item.Name}", "left", true, 2));
            lines.AddRange(item.Modifiers.Select(m => new PosPrintLine("text", $"  + {m}")));
            if (!string.IsNullOrWhiteSpace(item.Notes))
            {
                lines.Add(new PosPrintLine("text", $"  OBS: {item.Notes}", "left", true));
            }
        }

        lines.Add(new PosPrintLine("feed"));
        lines.Add(new PosPrintLine("cut"));
        return lines;
    }
}

// ============================================================
// Configurações, áreas e mesas (F8-BE-01)
// ============================================================

public sealed record GetDiningSettingsQuery : IQuery<DiningSettingsDto>;

internal sealed class GetDiningSettingsHandler(DiningSettingsProvider settings) : IQueryHandler<GetDiningSettingsQuery, DiningSettingsDto>
{
    public async Task<Result<DiningSettingsDto>> Handle(GetDiningSettingsQuery r, CancellationToken cancellationToken) => DiningMapping.ToDto(await settings.GetAsync(cancellationToken));
}

public sealed record UpdateDiningSettingsCommand(decimal ServiceFeePercent, decimal CouvertPerPerson, bool ApproveQrOrders, int KdsWarnMinutes, int KdsLateMinutes) : ICommand<DiningSettingsDto>;

internal sealed class UpdateDiningSettingsHandler(DiningSettingsProvider provider, IDiningRepository repository) : ICommandHandler<UpdateDiningSettingsCommand, DiningSettingsDto>
{
    public async Task<Result<DiningSettingsDto>> Handle(UpdateDiningSettingsCommand r, CancellationToken cancellationToken)
    {
        var settings = await repository.GetSettingsAsync(cancellationToken);
        if (settings is null)
        {
            settings = await provider.GetAsync(cancellationToken);
            repository.Add(settings);
        }

        var updated = settings.Update(r.ServiceFeePercent, r.CouvertPerPerson, r.ApproveQrOrders, r.KdsWarnMinutes, r.KdsLateMinutes);
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return DiningMapping.ToDto(settings);
    }
}

public sealed record ListAreasQuery : IQuery<IReadOnlyList<DiningAreaDto>>;

internal sealed class ListAreasHandler(IDiningRepository repository) : IQueryHandler<ListAreasQuery, IReadOnlyList<DiningAreaDto>>
{
    public async Task<Result<IReadOnlyList<DiningAreaDto>>> Handle(ListAreasQuery r, CancellationToken cancellationToken) =>
        Result.Success<IReadOnlyList<DiningAreaDto>>((await repository.ListAreasAsync(cancellationToken)).OrderBy(a => a.Order).ThenBy(a => a.Name).Select(DiningMapping.ToDto).ToList());
}

public sealed record SaveAreaCommand(Guid? Id, string Name, int Order) : ICommand<DiningAreaDto>;

internal sealed class SaveAreaHandler(IDiningRepository repository, ITenantContext tenant) : ICommandHandler<SaveAreaCommand, DiningAreaDto>
{
    public async Task<Result<DiningAreaDto>> Handle(SaveAreaCommand r, CancellationToken cancellationToken)
    {
        DiningArea area;
        if (r.Id is { } id)
        {
            area = await repository.GetAreaAsync(id, cancellationToken) ?? null!;
            if (area is null)
            {
                return FoodserviceErrors.NotFound;
            }

            var updated = area.Update(r.Name, r.Order);
            if (updated.IsFailure)
            {
                return updated.Error;
            }
        }
        else
        {
            var created = DiningArea.Create(tenant.RequireTenantId(), r.Name, r.Order);
            if (created.IsFailure)
            {
                return created.Error;
            }

            area = created.Value;
            repository.Add(area);
        }

        await repository.SaveChangesAsync(cancellationToken);
        return DiningMapping.ToDto(area);
    }
}

public sealed record DeleteAreaCommand(Guid Id) : ICommand;

internal sealed class DeleteAreaHandler(IDiningRepository repository) : ICommandHandler<DeleteAreaCommand>
{
    public async Task<Result> Handle(DeleteAreaCommand r, CancellationToken cancellationToken)
    {
        var area = await repository.GetAreaAsync(r.Id, cancellationToken);
        if (area is null)
        {
            return FoodserviceErrors.NotFound;
        }

        if ((await repository.ListTablesAsync(cancellationToken)).Any(t => t.AreaId == r.Id))
        {
            return Error.Conflict("foodservice.area_in_use", "Mova ou exclua as mesas desta área antes.");
        }

        repository.Remove(area);
        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed record ListTablesQuery : IQuery<IReadOnlyList<DiningTableDto>>;

/// <summary>Mapa de mesas: status vem da conta aberta (livre / ocupada / conta pedida), com tempo, total e chamados.</summary>
internal sealed class ListTablesHandler(IDiningRepository repository, DiningSettingsProvider settingsProvider) : IQueryHandler<ListTablesQuery, IReadOnlyList<DiningTableDto>>
{
    public async Task<Result<IReadOnlyList<DiningTableDto>>> Handle(ListTablesQuery r, CancellationToken cancellationToken)
    {
        var settings = await settingsProvider.GetAsync(cancellationToken);
        var tabs = (await repository.ListOpenTabsAsync(cancellationToken)).Where(t => t.TableId is not null).ToDictionary(t => t.TableId!.Value);
        IReadOnlyList<DiningTableDto> list = (await repository.ListTablesAsync(cancellationToken))
            .OrderBy(t => t.Number.Length).ThenBy(t => t.Number, StringComparer.OrdinalIgnoreCase)
            .Select(t =>
            {
                var tab = tabs.GetValueOrDefault(t.Id);
                var status = tab is null ? "Free" : tab.Status == TabStatus.BillRequested ? "BillRequested" : "Occupied";
                return new DiningTableDto(t.Id, t.AreaId, t.Number, t.Seats, t.IsActive, t.QrToken, status, tab?.Id, tab?.People, tab?.OpenedAt,
                    tab?.Bill(settings.ServiceFeePercent, settings.CouvertPerPerson, 1).Total, t.WaiterCalledAt is not null,
                    tab?.Items.Count(i => i.Status == TabItemStatus.AwaitingApproval) ?? 0);
            }).ToList();
        return Result.Success(list);
    }
}

public sealed record SaveTableCommand(Guid? Id, Guid AreaId, string Number, int Seats, bool IsActive = true) : ICommand<DiningTableDto>;

internal sealed class SaveTableHandler(IDiningRepository repository, ITenantContext tenant) : ICommandHandler<SaveTableCommand, DiningTableDto>
{
    public async Task<Result<DiningTableDto>> Handle(SaveTableCommand r, CancellationToken cancellationToken)
    {
        if (await repository.GetAreaAsync(r.AreaId, cancellationToken) is null)
        {
            return FoodserviceErrors.NotFound;
        }

        var all = await repository.ListTablesAsync(cancellationToken);
        if (all.Any(t => t.Id != r.Id && string.Equals(t.Number, r.Number?.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            return Error.Conflict("foodservice.table_number_taken", "Já existe uma mesa com este número.");
        }

        DiningTable table;
        if (r.Id is { } id)
        {
            table = all.FirstOrDefault(t => t.Id == id)!;
            if (table is null)
            {
                return FoodserviceErrors.NotFound;
            }

            var updated = table.Update(r.AreaId, r.Number ?? string.Empty, r.Seats, r.IsActive);
            if (updated.IsFailure)
            {
                return updated.Error;
            }
        }
        else
        {
            var created = DiningTable.Create(tenant.RequireTenantId(), r.AreaId, r.Number ?? string.Empty, r.Seats, r.IsActive);
            if (created.IsFailure)
            {
                return created.Error;
            }

            table = created.Value;
            repository.Add(table);
        }

        await repository.SaveChangesAsync(cancellationToken);
        return new DiningTableDto(table.Id, table.AreaId, table.Number, table.Seats, table.IsActive, table.QrToken, "Free", null, null, null, null, false, 0);
    }
}

public sealed record DeleteTableCommand(Guid Id) : ICommand;

internal sealed class DeleteTableHandler(IDiningRepository repository) : ICommandHandler<DeleteTableCommand>
{
    public async Task<Result> Handle(DeleteTableCommand r, CancellationToken cancellationToken)
    {
        var table = await repository.GetTableAsync(r.Id, cancellationToken);
        if (table is null)
        {
            return FoodserviceErrors.NotFound;
        }

        if (await repository.GetOpenTabForTableAsync(r.Id, cancellationToken) is not null)
        {
            return FoodserviceErrors.TableBusy;
        }

        repository.Remove(table);
        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed record RegenerateTableQrCommand(Guid Id) : ICommand<string>;

internal sealed class RegenerateTableQrHandler(IDiningRepository repository) : ICommandHandler<RegenerateTableQrCommand, string>
{
    public async Task<Result<string>> Handle(RegenerateTableQrCommand r, CancellationToken cancellationToken)
    {
        var table = await repository.GetTableAsync(r.Id, cancellationToken);
        if (table is null)
        {
            return FoodserviceErrors.NotFound;
        }

        table.RegenerateQr();
        await repository.SaveChangesAsync(cancellationToken);
        return table.QrToken;
    }
}

public sealed record AttendTableCommand(Guid Id) : ICommand;

internal sealed class AttendTableHandler(IDiningRepository repository) : ICommandHandler<AttendTableCommand>
{
    public async Task<Result> Handle(AttendTableCommand r, CancellationToken cancellationToken)
    {
        var table = await repository.GetTableAsync(r.Id, cancellationToken);
        if (table is null)
        {
            return FoodserviceErrors.NotFound;
        }

        table.WaiterAttended();
        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

// ============================================================
// Comandas (F8-BE-01/02/03)
// ============================================================

public sealed record ListOpenTabsQuery : IQuery<IReadOnlyList<TabDto>>;

internal sealed class ListOpenTabsHandler(IDiningRepository repository, DiningSettingsProvider settings) : IQueryHandler<ListOpenTabsQuery, IReadOnlyList<TabDto>>
{
    public async Task<Result<IReadOnlyList<TabDto>>> Handle(ListOpenTabsQuery r, CancellationToken cancellationToken)
    {
        var s = await settings.GetAsync(cancellationToken);
        return Result.Success<IReadOnlyList<TabDto>>((await repository.ListOpenTabsAsync(cancellationToken)).OrderBy(t => t.OpenedAt).Select(t => DiningMapping.ToDto(t, s)).ToList());
    }
}

public sealed record GetTabQuery(Guid Id, int Parts = 1) : IQuery<TabDto>;

internal sealed class GetTabHandler(IDiningRepository repository, DiningSettingsProvider settings) : IQueryHandler<GetTabQuery, TabDto>
{
    public async Task<Result<TabDto>> Handle(GetTabQuery r, CancellationToken cancellationToken)
    {
        var tab = await repository.GetTabAsync(r.Id, cancellationToken);
        return tab is null ? FoodserviceErrors.NotFound : DiningMapping.ToDto(tab, await settings.GetAsync(cancellationToken), r.Parts);
    }
}

/// <summary>Abre a conta da mesa (ou comanda individual sem mesa). Mesa com conta aberta devolve a existente.</summary>
public sealed record OpenTabCommand(Guid? TableId, string? Label, int People, string? CustomerName) : ICommand<TabDto>;

internal sealed class OpenTabHandler(IDiningRepository repository, DiningSettingsProvider settings, ITenantContext tenant, ICurrentUser user, IClock clock) : ICommandHandler<OpenTabCommand, TabDto>
{
    public async Task<Result<TabDto>> Handle(OpenTabCommand r, CancellationToken cancellationToken)
    {
        string label;
        if (r.TableId is { } tableId)
        {
            var table = await repository.GetTableAsync(tableId, cancellationToken);
            if (table is null || !table.IsActive)
            {
                return FoodserviceErrors.NotFound;
            }

            if (await repository.GetOpenTabForTableAsync(tableId, cancellationToken) is { } existing)
            {
                return DiningMapping.ToDto(existing, await settings.GetAsync(cancellationToken));
            }

            label = $"Mesa {table.Number}";
        }
        else
        {
            label = string.IsNullOrWhiteSpace(r.Label) ? string.Empty : $"Comanda {r.Label.Trim()}";
        }

        var tab = Tab.Open(tenant.RequireTenantId(), r.TableId, label, r.People, r.CustomerName, user.UserId, null, clock.UtcNow);
        if (tab.IsFailure)
        {
            return tab.Error;
        }

        repository.Add(tab.Value);
        await repository.SaveChangesAsync(cancellationToken);
        return DiningMapping.ToDto(tab.Value, await settings.GetAsync(cancellationToken));
    }
}

/// <summary>Lança itens (preço do servidor) e, se pedido, já envia o que estiver pendente para a cozinha.</summary>
public sealed record AddTabItemsCommand(Guid TabId, IReadOnlyList<TabItemRequest> Items, bool Send) : ICommand<TabDto>;

internal sealed class AddTabItemsHandler(IDiningRepository repository, TabPricer pricer, KitchenDispatcher kitchen, DiningSettingsProvider settings, ICurrentUser user, IClock clock) : ICommandHandler<AddTabItemsCommand, TabDto>
{
    public async Task<Result<TabDto>> Handle(AddTabItemsCommand r, CancellationToken cancellationToken)
    {
        var tab = await repository.GetTabAsync(r.TabId, cancellationToken);
        if (tab is null)
        {
            return FoodserviceErrors.NotFound;
        }

        // CA-FOOD-05: o aparelho reenvia o que lançou sem internet; o que já existe (mesmo ClientId) é ignorado.
        var fresh = (r.Items ?? []).Where(i => tab.Items.All(x => x.ClientId != i.ClientId)).ToList();
        if (fresh.Count > 0)
        {
            var priced = await pricer.PriceAsync(fresh, TabItemStatus.Pending, "waiter", user.UserId?.ToString(), cancellationToken);
            if (priced.IsFailure)
            {
                return priced.Error;
            }

            var added = tab.AddItems(priced.Value);
            if (added.IsFailure)
            {
                return added.Error;
            }
        }

        if (r.Send)
        {
            await TabKitchen.SendAsync(tab, kitchen, clock, cancellationToken);
        }

        await repository.SaveChangesAsync(cancellationToken);
        return DiningMapping.ToDto(tab, await settings.GetAsync(cancellationToken));
    }
}

internal static class TabKitchen
{
    public static async Task SendAsync(Tab tab, KitchenDispatcher kitchen, IClock clock, CancellationToken cancellationToken)
    {
        var sent = tab.SendPending(clock.UtcNow);
        await kitchen.DispatchAsync("table", tab.Id, tab.Label,
            sent.Select(i => new KitchenDispatcher.Line(i.Id, i.ItemId, i.Name, i.Quantity, i.ModifierLabels, i.Notes)).ToList(), cancellationToken);
    }
}

public sealed record SendTabCommand(Guid TabId) : ICommand<TabDto>;

internal sealed class SendTabHandler(IDiningRepository repository, KitchenDispatcher kitchen, DiningSettingsProvider settings, IClock clock) : ICommandHandler<SendTabCommand, TabDto>
{
    public async Task<Result<TabDto>> Handle(SendTabCommand r, CancellationToken cancellationToken)
    {
        var tab = await repository.GetTabAsync(r.TabId, cancellationToken);
        if (tab is null)
        {
            return FoodserviceErrors.NotFound;
        }

        if (!tab.IsOpen)
        {
            return FoodserviceErrors.TabClosed;
        }

        await TabKitchen.SendAsync(tab, kitchen, clock, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        return DiningMapping.ToDto(tab, await settings.GetAsync(cancellationToken));
    }
}

/// <summary>Garçom aprova os itens pedidos pelo QR da mesa e eles seguem para a cozinha.</summary>
public sealed record ApproveTabItemsCommand(Guid TabId) : ICommand<TabDto>;

internal sealed class ApproveTabItemsHandler(IDiningRepository repository, KitchenDispatcher kitchen, DiningSettingsProvider settings, IClock clock) : ICommandHandler<ApproveTabItemsCommand, TabDto>
{
    public async Task<Result<TabDto>> Handle(ApproveTabItemsCommand r, CancellationToken cancellationToken)
    {
        var tab = await repository.GetTabAsync(r.TabId, cancellationToken);
        if (tab is null)
        {
            return FoodserviceErrors.NotFound;
        }

        var approved = tab.ApproveCustomerItems();
        if (approved.IsFailure)
        {
            return approved.Error;
        }

        await TabKitchen.SendAsync(tab, kitchen, clock, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        return DiningMapping.ToDto(tab, await settings.GetAsync(cancellationToken));
    }
}

public sealed record CancelTabItemCommand(Guid TabId, Guid ItemId, string? Reason) : ICommand<TabDto>;

internal sealed class CancelTabItemHandler(IDiningRepository repository, KitchenDispatcher kitchen, DiningSettingsProvider settings, ICurrentUser user) : ICommandHandler<CancelTabItemCommand, TabDto>
{
    public async Task<Result<TabDto>> Handle(CancelTabItemCommand r, CancellationToken cancellationToken)
    {
        var tab = await repository.GetTabAsync(r.TabId, cancellationToken);
        if (tab is null)
        {
            return FoodserviceErrors.NotFound;
        }

        var canceled = tab.CancelItem(r.ItemId, r.Reason, user.HasPermission(FoodservicePermissions.TabsCancelSent));
        if (canceled.IsFailure)
        {
            return canceled.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        if (canceled.Value.SentAt is not null)
        {
            await kitchen.CancelAsync(tab.Id, canceled.Value.Id, $"{canceled.Value.Quantity:0.###} x {canceled.Value.Name}", canceled.Value.CancelReason ?? string.Empty, cancellationToken);
        }

        return DiningMapping.ToDto(tab, await settings.GetAsync(cancellationToken));
    }
}

/// <summary>Transfere itens (ou a conta inteira) para outra mesa; a mesa de destino ganha conta se não tiver.</summary>
public sealed record TransferTabCommand(Guid TabId, Guid TargetTableId, IReadOnlyList<Guid>? ItemIds) : ICommand<TabDto>;

internal sealed class TransferTabHandler(IDiningRepository repository, DiningSettingsProvider settings, ITenantContext tenant, ICurrentUser user, IClock clock) : ICommandHandler<TransferTabCommand, TabDto>
{
    public async Task<Result<TabDto>> Handle(TransferTabCommand r, CancellationToken cancellationToken)
    {
        var tab = await repository.GetTabAsync(r.TabId, cancellationToken);
        var target = await repository.GetTableAsync(r.TargetTableId, cancellationToken);
        if (tab is null || target is null || !target.IsActive)
        {
            return FoodserviceErrors.NotFound;
        }

        if (!tab.IsOpen)
        {
            return FoodserviceErrors.TabClosed;
        }

        var destination = await repository.GetOpenTabForTableAsync(target.Id, cancellationToken);
        var whole = r.ItemIds is null || r.ItemIds.Count == 0;
        if (destination is null && whole)
        {
            // Troca de mesa: a conta inteira muda de lugar.
            tab.MoveToTable(target.Id, $"Mesa {target.Number}");
            await repository.SaveChangesAsync(cancellationToken);
            return DiningMapping.ToDto(tab, await settings.GetAsync(cancellationToken));
        }

        if (destination is null)
        {
            var opened = Tab.Open(tenant.RequireTenantId(), target.Id, $"Mesa {target.Number}", 1, null, user.UserId, null, clock.UtcNow);
            if (opened.IsFailure)
            {
                return opened.Error;
            }

            destination = opened.Value;
            repository.Add(destination);
        }

        if (destination.Id == tab.Id)
        {
            return DiningMapping.ToDto(tab, await settings.GetAsync(cancellationToken));
        }

        if (whole)
        {
            var merged = tab.MergeOut(clock.UtcNow);
            if (merged.IsFailure)
            {
                return merged.Error;
            }

            destination.Receive(merged.Value.Items, merged.Value.Payments);
        }
        else
        {
            var moving = tab.TakeItems(r.ItemIds);
            if (moving.IsFailure)
            {
                return moving.Error;
            }

            destination.Receive(moving.Value);
        }

        await repository.SaveChangesAsync(cancellationToken);
        return DiningMapping.ToDto(destination, await settings.GetAsync(cancellationToken));
    }
}

/// <summary>Junta mesas: a outra conta (itens e pagamentos) entra nesta, que vira a principal.</summary>
public sealed record MergeTabsCommand(Guid TabId, Guid OtherTabId) : ICommand<TabDto>;

internal sealed class MergeTabsHandler(IDiningRepository repository, DiningSettingsProvider settings, IClock clock) : ICommandHandler<MergeTabsCommand, TabDto>
{
    public async Task<Result<TabDto>> Handle(MergeTabsCommand r, CancellationToken cancellationToken)
    {
        var tab = await repository.GetTabAsync(r.TabId, cancellationToken);
        var other = await repository.GetTabAsync(r.OtherTabId, cancellationToken);
        if (tab is null || other is null || tab.Id == other.Id)
        {
            return FoodserviceErrors.NotFound;
        }

        if (!tab.IsOpen)
        {
            return FoodserviceErrors.TabClosed;
        }

        var merged = other.MergeOut(clock.UtcNow);
        if (merged.IsFailure)
        {
            return merged.Error;
        }

        tab.Receive(merged.Value.Items, merged.Value.Payments);
        tab.SetPeople(tab.People + other.People);
        await repository.SaveChangesAsync(cancellationToken);
        return DiningMapping.ToDto(tab, await settings.GetAsync(cancellationToken));
    }
}

public sealed record RequestBillCommand(Guid TabId) : ICommand<TabDto>;

internal sealed class RequestBillHandler(IDiningRepository repository, DiningSettingsProvider settings) : ICommandHandler<RequestBillCommand, TabDto>
{
    public async Task<Result<TabDto>> Handle(RequestBillCommand r, CancellationToken cancellationToken)
    {
        var tab = await repository.GetTabAsync(r.TabId, cancellationToken);
        if (tab is null)
        {
            return FoodserviceErrors.NotFound;
        }

        var requested = tab.RequestBill();
        if (requested.IsFailure)
        {
            return requested.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return DiningMapping.ToDto(tab, await settings.GetAsync(cancellationToken));
    }
}

/// <summary>Pessoas na mesa (couvert e divisão) e taxa de serviço recusada pelo cliente (RN-FOOD-07).</summary>
public sealed record UpdateTabCommand(Guid TabId, int People, bool ServiceFeeRemoved) : ICommand<TabDto>;

internal sealed class UpdateTabHandler(IDiningRepository repository, DiningSettingsProvider settings, ICurrentUser user) : ICommandHandler<UpdateTabCommand, TabDto>
{
    public async Task<Result<TabDto>> Handle(UpdateTabCommand r, CancellationToken cancellationToken)
    {
        var tab = await repository.GetTabAsync(r.TabId, cancellationToken);
        if (tab is null)
        {
            return FoodserviceErrors.NotFound;
        }

        if (!tab.IsOpen)
        {
            return FoodserviceErrors.TabClosed;
        }

        tab.SetPeople(r.People);
        tab.SetServiceFee(r.ServiceFeeRemoved, user.UserId?.ToString());
        await repository.SaveChangesAsync(cancellationToken);
        return DiningMapping.ToDto(tab, await settings.GetAsync(cancellationToken));
    }
}

/// <summary>Pagamento parcial da conta (uma das partes da divisão, ou um valor livre).</summary>
public sealed record AddTabPaymentCommand(Guid TabId, string Method, decimal Amount, decimal? Received, string? Reference) : ICommand<TabDto>;

internal sealed class AddTabPaymentHandler(IDiningRepository repository, DiningSettingsProvider settings, ICurrentUser user, IClock clock) : ICommandHandler<AddTabPaymentCommand, TabDto>
{
    private static readonly string[] Methods = ["Cash", "Pix", "CreditCard", "DebitCard", "Voucher"];

    public async Task<Result<TabDto>> Handle(AddTabPaymentCommand r, CancellationToken cancellationToken)
    {
        var tab = await repository.GetTabAsync(r.TabId, cancellationToken);
        if (tab is null)
        {
            return FoodserviceErrors.NotFound;
        }

        var method = Methods.FirstOrDefault(m => string.Equals(m, r.Method, StringComparison.OrdinalIgnoreCase));
        if (method is null)
        {
            return FoodserviceErrors.PaymentUnavailable;
        }

        var s = await settings.GetAsync(cancellationToken);
        var balance = tab.Bill(s.ServiceFeePercent, s.CouvertPerPerson, 1).Balance;
        var added = tab.AddPayment(method, r.Amount, r.Received, r.Reference, balance, clock.UtcNow, user.UserId?.ToString());
        if (added.IsFailure)
        {
            return added.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return DiningMapping.ToDto(tab, s);
    }
}

public sealed record RemoveTabPaymentCommand(Guid TabId, Guid PaymentId) : ICommand<TabDto>;

internal sealed class RemoveTabPaymentHandler(IDiningRepository repository, DiningSettingsProvider settings) : ICommandHandler<RemoveTabPaymentCommand, TabDto>
{
    public async Task<Result<TabDto>> Handle(RemoveTabPaymentCommand r, CancellationToken cancellationToken)
    {
        var tab = await repository.GetTabAsync(r.TabId, cancellationToken);
        if (tab is null)
        {
            return FoodserviceErrors.NotFound;
        }

        var removed = tab.RemovePayment(r.PaymentId);
        if (removed.IsFailure)
        {
            return removed.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return DiningMapping.ToDto(tab, await settings.GetAsync(cancellationToken));
    }
}

/// <summary>
/// Fecha a conta (RN-FOOD-06/08): sem saldo e sem itens fora da cozinha; gera o pedido no canal Mesa com taxa,
/// couvert e os pagamentos — financeiro e NFC-e seguem como qualquer venda.
/// </summary>
public sealed record CloseTabCommand(Guid TabId) : ICommand<TabDto>;

internal sealed class CloseTabHandler(IDiningRepository repository, DiningSettingsProvider settings, ISalesTableService sales, IClock clock) : ICommandHandler<CloseTabCommand, TabDto>
{
    public async Task<Result<TabDto>> Handle(CloseTabCommand r, CancellationToken cancellationToken)
    {
        var tab = await repository.GetTabAsync(r.TabId, cancellationToken);
        if (tab is null)
        {
            return FoodserviceErrors.NotFound;
        }

        if (!tab.IsOpen)
        {
            return FoodserviceErrors.TabClosed;
        }

        if (tab.Items.Any(i => i.Status is TabItemStatus.Pending or TabItemStatus.AwaitingApproval))
        {
            return FoodserviceErrors.PendingItems;
        }

        var s = await settings.GetAsync(cancellationToken);
        var bill = tab.Bill(s.ServiceFeePercent, s.CouvertPerPerson, 1);
        if (bill.Balance > 0 || tab.BillableItems.Count() == 0)
        {
            return tab.BillableItems.Any() ? FoodserviceErrors.BalanceOpen : FoodserviceErrors.Empty;
        }

        var closed = await sales.CloseAsync(new TableCloseRequest(
            tab.Label,
            null,
            tab.CustomerName,
            tab.BillableItems.Select(i => new StorefrontOrderLineDraft(i.ItemId, i.VariantId, i.Quantity, i.Notes, i.Modifiers.Select(m => new StorefrontModifierChoice(m.GroupId, m.OptionId, m.Quantity)).ToList())).ToList(),
            bill.ServiceFee,
            bill.Couvert,
            tab.Payments.Select(p => new PosPaymentRequest(p.Method, p.Amount, p.Received, p.Reference)).ToList(),
            null), cancellationToken);
        if (closed.IsFailure)
        {
            return closed.Error;
        }

        tab.Close(closed.Value.OrderId, closed.Value.Number, clock.UtcNow);
        await DiningTables.ClearWaiterCallAsync(repository, tab.TableId, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        return DiningMapping.ToDto(tab, s);
    }
}

public sealed record CancelTabCommand(Guid TabId) : ICommand;

internal sealed class CancelTabHandler(IDiningRepository repository, IClock clock) : ICommandHandler<CancelTabCommand>
{
    public async Task<Result> Handle(CancelTabCommand r, CancellationToken cancellationToken)
    {
        var tab = await repository.GetTabAsync(r.TabId, cancellationToken);
        if (tab is null)
        {
            return FoodserviceErrors.NotFound;
        }

        var canceled = tab.Cancel(clock.UtcNow);
        if (canceled.IsFailure)
        {
            return canceled.Error;
        }

        await DiningTables.ClearWaiterCallAsync(repository, tab.TableId, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

// ============================================================
// Praças e KDS (F8-BE-05)
// ============================================================

public sealed record ListStationsQuery : IQuery<IReadOnlyList<KitchenStationDto>>;

internal sealed class ListStationsHandler(IDiningRepository repository) : IQueryHandler<ListStationsQuery, IReadOnlyList<KitchenStationDto>>
{
    public async Task<Result<IReadOnlyList<KitchenStationDto>>> Handle(ListStationsQuery r, CancellationToken cancellationToken) =>
        Result.Success<IReadOnlyList<KitchenStationDto>>((await repository.ListStationsAsync(cancellationToken)).OrderBy(s => s.Name).Select(DiningMapping.ToDto).ToList());
}

public sealed record SaveStationCommand(Guid? Id, string Name, bool IsDefault, Guid? PrintTerminalId, bool ShowOnKds, IReadOnlyList<Guid>? CategoryIds, IReadOnlyList<Guid>? ItemIds) : ICommand<KitchenStationDto>;

internal sealed class SaveStationHandler(IDiningRepository repository, ITenantContext tenant) : ICommandHandler<SaveStationCommand, KitchenStationDto>
{
    public async Task<Result<KitchenStationDto>> Handle(SaveStationCommand r, CancellationToken cancellationToken)
    {
        var all = await repository.ListStationsAsync(cancellationToken);
        KitchenStation station;
        if (r.Id is { } id)
        {
            station = all.FirstOrDefault(s => s.Id == id)!;
            if (station is null)
            {
                return FoodserviceErrors.NotFound;
            }

            var updated = station.Update(r.Name, r.IsDefault, r.PrintTerminalId, r.ShowOnKds, r.CategoryIds, r.ItemIds);
            if (updated.IsFailure)
            {
                return updated.Error;
            }
        }
        else
        {
            var created = KitchenStation.Create(tenant.RequireTenantId(), r.Name, r.IsDefault || all.Count == 0, r.PrintTerminalId, r.ShowOnKds, r.CategoryIds, r.ItemIds);
            if (created.IsFailure)
            {
                return created.Error;
            }

            station = created.Value;
            repository.Add(station);
        }

        // Uma única praça padrão.
        if (station.IsDefault)
        {
            foreach (var other in all.Where(s => s.Id != station.Id && s.IsDefault))
            {
                other.ClearDefault();
            }
        }

        await repository.SaveChangesAsync(cancellationToken);
        return DiningMapping.ToDto(station);
    }
}

public sealed record DeleteStationCommand(Guid Id) : ICommand;

internal sealed class DeleteStationHandler(IDiningRepository repository) : ICommandHandler<DeleteStationCommand>
{
    public async Task<Result> Handle(DeleteStationCommand r, CancellationToken cancellationToken)
    {
        var station = await repository.GetStationAsync(r.Id, cancellationToken);
        if (station is null)
        {
            return FoodserviceErrors.NotFound;
        }

        repository.Remove(station);
        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

/// <summary>KDS: tickets abertos da praça (ou todas = expedição); os concluídos das últimas 2 h com <c>includeDone</c>.</summary>
public sealed record ListKitchenTicketsQuery(Guid? StationId, bool IncludeDone) : IQuery<IReadOnlyList<KitchenTicketDto>>;

internal sealed class ListKitchenTicketsHandler(IDiningRepository repository, IClock clock) : IQueryHandler<ListKitchenTicketsQuery, IReadOnlyList<KitchenTicketDto>>
{
    public async Task<Result<IReadOnlyList<KitchenTicketDto>>> Handle(ListKitchenTicketsQuery r, CancellationToken cancellationToken) =>
        Result.Success<IReadOnlyList<KitchenTicketDto>>((await repository.ListTicketsAsync(r.StationId, r.IncludeDone, clock.UtcNow.AddHours(-12), cancellationToken))
            .OrderBy(t => t.CreatedAt).Select(DiningMapping.ToDto).ToList());
}

public sealed record AdvanceKitchenTicketCommand(Guid Id, string Status) : ICommand<KitchenTicketDto>;

internal sealed class AdvanceKitchenTicketHandler(IDiningRepository repository, IClock clock) : ICommandHandler<AdvanceKitchenTicketCommand, KitchenTicketDto>
{
    public async Task<Result<KitchenTicketDto>> Handle(AdvanceKitchenTicketCommand r, CancellationToken cancellationToken)
    {
        var ticket = await repository.GetTicketAsync(r.Id, cancellationToken);
        if (ticket is null)
        {
            return FoodserviceErrors.NotFound;
        }

        if (!Enum.TryParse<KitchenTicketStatus>(r.Status, true, out var target))
        {
            return FoodserviceErrors.InvalidTransition;
        }

        var advanced = ticket.Advance(target, clock.UtcNow);
        if (advanced.IsFailure)
        {
            return advanced.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return DiningMapping.ToDto(ticket);
    }
}

// ============================================================
// Mesa pelo QR (F8-BE-04) — público: empresa pelo domínio, mesa pelo código do QR.
// ============================================================

public sealed record GetPublicTableQuery(string Token) : IQuery<PublicTableDto>;

internal sealed class GetPublicTableHandler(IDiningRepository repository, DiningSettingsProvider settings) : IQueryHandler<GetPublicTableQuery, PublicTableDto>
{
    public async Task<Result<PublicTableDto>> Handle(GetPublicTableQuery r, CancellationToken cancellationToken)
    {
        var table = await PublicTables.FindAsync(repository, r.Token, cancellationToken);
        if (table is null)
        {
            return FoodserviceErrors.NotFound;
        }

        var s = await settings.GetAsync(cancellationToken);
        var tab = await repository.GetOpenTabForTableAsync(table.Id, cancellationToken);
        var items = tab?.Items.Where(i => i.Status != TabItemStatus.Canceled).Select(i => new PublicTableItemDto(i.Name, i.Quantity, i.ModifierLabels, i.Total, i.Status.ToString())).ToList() ?? [];
        return new PublicTableDto(table.Number, tab is not null, items, tab?.Bill(s.ServiceFeePercent, s.CouvertPerPerson, 1).Total ?? 0, tab?.Status == TabStatus.BillRequested, table.WaiterCalledAt is not null, s.ApproveQrOrders);
    }
}

internal static class PublicTables
{
    public static async Task<DiningTable?> FindAsync(IDiningRepository repository, string token, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length != 32 || !token.All(Uri.IsHexDigit))
        {
            return null;
        }

        var table = await repository.GetTableByTokenAsync(token.ToLowerInvariant(), cancellationToken);
        return table is { IsActive: true } ? table : null;
    }
}

/// <summary>Cliente pede pela mesa: itens entram na conta (aguardando o garçom, se configurado) e vão para a cozinha.</summary>
public sealed record PlacePublicTableOrderCommand(string Token, IReadOnlyList<TabItemRequest> Items) : ICommand<PublicTableDto>;

internal sealed class PlacePublicTableOrderHandler(
    IDiningRepository repository,
    DiningSettingsProvider settings,
    TabPricer pricer,
    KitchenDispatcher kitchen,
    ITenantContext tenant,
    IClock clock,
    IDispatcher dispatcher) : ICommandHandler<PlacePublicTableOrderCommand, PublicTableDto>
{
    public async Task<Result<PublicTableDto>> Handle(PlacePublicTableOrderCommand r, CancellationToken cancellationToken)
    {
        var table = await PublicTables.FindAsync(repository, r.Token, cancellationToken);
        if (table is null)
        {
            return FoodserviceErrors.NotFound;
        }

        if ((r.Items ?? []).Count is 0 or > 30)
        {
            return FoodserviceErrors.Empty;
        }

        var s = await settings.GetAsync(cancellationToken);
        var tab = await repository.GetOpenTabForTableAsync(table.Id, cancellationToken);
        if (tab is null)
        {
            var opened = Tab.Open(tenant.RequireTenantId(), table.Id, $"Mesa {table.Number}", 1, null, null, null, clock.UtcNow);
            if (opened.IsFailure)
            {
                return opened.Error;
            }

            tab = opened.Value;
            repository.Add(tab);
        }

        var fresh = r.Items!.Where(i => tab.Items.All(x => x.ClientId != i.ClientId)).ToList();
        if (fresh.Count > 0)
        {
            var priced = await pricer.PriceAsync(fresh, s.ApproveQrOrders ? TabItemStatus.AwaitingApproval : TabItemStatus.Pending, "qr", null, cancellationToken);
            if (priced.IsFailure)
            {
                return priced.Error;
            }

            var added = tab.AddItems(priced.Value);
            if (added.IsFailure)
            {
                return added.Error;
            }

            if (!s.ApproveQrOrders)
            {
                await TabKitchen.SendAsync(tab, kitchen, clock, cancellationToken);
            }
        }

        await repository.SaveChangesAsync(cancellationToken);
        return await dispatcher.Send(new GetPublicTableQuery(r.Token), cancellationToken);
    }
}

internal static class DiningTables
{
    /// <summary>Conta fechada ou cancelada: o chamado de garçom (ou pedido de conta) da mesa deixa de valer.</summary>
    public static async Task ClearWaiterCallAsync(IDiningRepository repository, Guid? tableId, CancellationToken cancellationToken)
    {
        if (tableId is { } id && await repository.GetTableAsync(id, cancellationToken) is { } table)
        {
            table.WaiterAttended();
        }
    }
}

public sealed record PublicTableActionCommand(string Token, string Action) : ICommand<PublicTableDto>;

/// <summary>"Chamar garçom" e "pedir a conta" pelo QR.</summary>
internal sealed class PublicTableActionHandler(IDiningRepository repository, IClock clock, IDispatcher dispatcher) : ICommandHandler<PublicTableActionCommand, PublicTableDto>
{
    public async Task<Result<PublicTableDto>> Handle(PublicTableActionCommand r, CancellationToken cancellationToken)
    {
        var table = await PublicTables.FindAsync(repository, r.Token, cancellationToken);
        if (table is null)
        {
            return FoodserviceErrors.NotFound;
        }

        if (r.Action == "call-waiter")
        {
            table.CallWaiter(clock.UtcNow);
        }
        else if (await repository.GetOpenTabForTableAsync(table.Id, cancellationToken) is { } tab)
        {
            tab.RequestBill();
            table.CallWaiter(clock.UtcNow);
        }

        await repository.SaveChangesAsync(cancellationToken);
        return await dispatcher.Send(new GetPublicTableQuery(r.Token), cancellationToken);
    }
}
