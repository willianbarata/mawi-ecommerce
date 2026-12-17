using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Mawi.Application.Messaging;
using Mawi.Infrastructure.Persistence;
using Mawi.Modules.Foodservice.Application;
using Mawi.Modules.Foodservice.Contracts;
using Mawi.Modules.Foodservice.Domain;
using Mawi.Web.Http;
using Mawi.Web.Auth;

namespace Mawi.Modules.Foodservice.Infrastructure;

internal sealed class DiningSettingsConfiguration : IEntityTypeConfiguration<DiningSettings>
{
    public void Configure(EntityTypeBuilder<DiningSettings> b)
    {
        b.ToTable("dining_settings");
        b.HasKey(x => x.Id);
        b.Property(x => x.ServiceFeePercent).HasPrecision(5, 2);
        b.Property(x => x.CouvertPerPerson).HasPrecision(18, 2);
        b.HasIndex(x => x.TenantId).IsUnique();
    }
}

internal sealed class DiningAreaConfiguration : IEntityTypeConfiguration<DiningArea>
{
    public void Configure(EntityTypeBuilder<DiningArea> b)
    {
        b.ToTable("dining_areas");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(80);
    }
}

internal sealed class DiningTableConfiguration : IEntityTypeConfiguration<DiningTable>
{
    public void Configure(EntityTypeBuilder<DiningTable> b)
    {
        b.ToTable("dining_tables");
        b.HasKey(x => x.Id);
        b.Property(x => x.Number).HasMaxLength(20);
        b.Property(x => x.QrToken).HasMaxLength(32);
        b.HasIndex(x => new { x.TenantId, x.QrToken }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.Number }).IsUnique();
    }
}

internal sealed class TabConfiguration : IEntityTypeConfiguration<Tab>
{
    public void Configure(EntityTypeBuilder<Tab> b)
    {
        b.ToTable("tabs");
        b.HasKey(x => x.Id);
        b.Property(x => x.Label).HasMaxLength(60);
        b.Property(x => x.CustomerName).HasMaxLength(120);
        b.Property(x => x.WaiterName).HasMaxLength(80);
        b.Property(x => x.ServiceFeeRemovedBy).HasMaxLength(80);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Ignore(x => x.Items);
        b.Ignore(x => x.Payments);
        b.Ignore(x => x.BillableItems);
        b.Property<List<TabItem>>("_items").HasColumnName("items").HasJsonConversion();
        b.Property<List<TabPayment>>("_payments").HasColumnName("payments").HasJsonConversion();
        b.HasIndex(x => new { x.TenantId, x.Status });
        b.HasIndex(x => new { x.TenantId, x.TableId, x.Status });
    }
}

internal sealed class KitchenStationConfiguration : IEntityTypeConfiguration<KitchenStation>
{
    public void Configure(EntityTypeBuilder<KitchenStation> b)
    {
        b.ToTable("kitchen_stations");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(60);
        b.Ignore(x => x.CategoryIds);
        b.Ignore(x => x.ItemIds);
        b.Property<List<Guid>>("_categoryIds").HasColumnName("category_ids").HasJsonConversion();
        b.Property<List<Guid>>("_itemIds").HasColumnName("item_ids").HasJsonConversion();
    }
}

internal sealed class KitchenTicketConfiguration : IEntityTypeConfiguration<KitchenTicket>
{
    public void Configure(EntityTypeBuilder<KitchenTicket> b)
    {
        b.ToTable("kitchen_tickets");
        b.HasKey(x => x.Id);
        b.Property(x => x.StationName).HasMaxLength(60);
        b.Property(x => x.Source).HasMaxLength(20);
        b.Property(x => x.Label).HasMaxLength(60);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Ignore(x => x.Items);
        b.Property<List<KitchenTicketItem>>("_items").HasColumnName("items").HasJsonConversion();
        b.HasIndex(x => new { x.TenantId, x.StationId, x.Status, x.CreatedAt });
        b.HasIndex(x => new { x.TenantId, x.SourceId });
    }
}

internal sealed class DiningRepository(FoodserviceDbContext db) : IDiningRepository
{
    private static readonly TabStatus[] OpenStatuses = [TabStatus.Open, TabStatus.BillRequested];

    public Task<DiningSettings?> GetSettingsAsync(CancellationToken cancellationToken) => db.DiningSettings.FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<DiningArea>> ListAreasAsync(CancellationToken cancellationToken) => await db.DiningAreas.ToListAsync(cancellationToken);

    public Task<DiningArea?> GetAreaAsync(Guid id, CancellationToken cancellationToken) => db.DiningAreas.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<IReadOnlyList<DiningTable>> ListTablesAsync(CancellationToken cancellationToken) => await db.DiningTables.ToListAsync(cancellationToken);

    public Task<DiningTable?> GetTableAsync(Guid id, CancellationToken cancellationToken) => db.DiningTables.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

    public Task<DiningTable?> GetTableByTokenAsync(string token, CancellationToken cancellationToken) => db.DiningTables.SingleOrDefaultAsync(x => x.QrToken == token, cancellationToken);

    public async Task<IReadOnlyList<Tab>> ListOpenTabsAsync(CancellationToken cancellationToken) =>
        await db.Tabs.Where(x => OpenStatuses.Contains(x.Status)).Take(500).ToListAsync(cancellationToken);

    public Task<Tab?> GetTabAsync(Guid id, CancellationToken cancellationToken) => db.Tabs.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

    public Task<Tab?> GetOpenTabForTableAsync(Guid tableId, CancellationToken cancellationToken) =>
        db.Tabs.Where(x => x.TableId == tableId && OpenStatuses.Contains(x.Status)).OrderBy(x => x.OpenedAt).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<KitchenStation>> ListStationsAsync(CancellationToken cancellationToken) => await db.KitchenStations.ToListAsync(cancellationToken);

    public Task<KitchenStation?> GetStationAsync(Guid id, CancellationToken cancellationToken) => db.KitchenStations.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<IReadOnlyList<KitchenTicket>> ListTicketsAsync(Guid? stationId, bool includeDone, DateTimeOffset since, CancellationToken cancellationToken) =>
        await db.KitchenTickets
            .Where(x => (stationId == null || x.StationId == stationId) && x.CreatedAt >= since)
            .Where(x => includeDone || (x.Status != KitchenTicketStatus.Done && x.Status != KitchenTicketStatus.Canceled))
            .OrderBy(x => x.CreatedAt).Take(300).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<KitchenTicket>> ListTicketsBySourceAsync(Guid sourceId, CancellationToken cancellationToken) =>
        await db.KitchenTickets.Where(x => x.SourceId == sourceId).ToListAsync(cancellationToken);

    public Task<KitchenTicket?> GetTicketAsync(Guid id, CancellationToken cancellationToken) => db.KitchenTickets.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

    public void Add<T>(T entity)
        where T : class => db.Add(entity);

    public void Remove<T>(T entity)
        where T : class => db.Remove(entity);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

public sealed record TabItemsRequest(IReadOnlyList<TabItemRequest> Items, bool Send);

public sealed record TabTransferRequest(Guid TableId, IReadOnlyList<Guid>? ItemIds);

public sealed record TabMergeRequest(Guid OtherTabId);

public sealed record TabUpdateRequest(int People, bool ServiceFeeRemoved);

public sealed record TabPaymentRequest(string Method, decimal Amount, decimal? Received, string? Reference);

public sealed record TabItemCancelRequest(string? Reason);

public sealed record KitchenTicketStatusRequest(string Status);

public sealed record PublicTableOrderRequest(IReadOnlyList<TabItemRequest> Items);

/// <summary>Rotas do salão, cozinha e QR da mesa (F8-BE-01..05).</summary>
internal static class DiningEndpoints
{
    public static void Map(IEndpointRouteBuilder api)
    {
        var fs = api.MapGroup("/foodservice").WithTags("Foodservice - Dining");

        fs.MapGet("/dining/settings", async (IDispatcher d, CancellationToken ct) => (await d.Send(new GetDiningSettingsQuery(), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.TablesRead).Produces<DiningSettingsDto>().WithName("GetDiningSettings");
        fs.MapPut("/dining/settings", async (UpdateDiningSettingsCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.SettingsManage).Produces<DiningSettingsDto>().ProducesValidationProblem().WithName("UpdateDiningSettings");

        fs.MapGet("/areas", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ListAreasQuery(), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.TablesRead).Produces<IReadOnlyList<DiningAreaDto>>().WithName("ListDiningAreas");
        fs.MapPost("/areas", async (SaveAreaCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = null }, ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.TablesManage).Produces<DiningAreaDto>().ProducesValidationProblem().WithName("CreateDiningArea");
        fs.MapPut("/areas/{id:guid}", async (Guid id, SaveAreaCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = id }, ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.TablesManage).Produces<DiningAreaDto>().ProducesValidationProblem().WithName("UpdateDiningArea");
        fs.MapDelete("/areas/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new DeleteAreaCommand(id), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.TablesManage).Produces(StatusCodes.Status204NoContent).WithName("DeleteDiningArea");

        fs.MapGet("/tables", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ListTablesQuery(), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.TablesRead).Produces<IReadOnlyList<DiningTableDto>>().WithName("ListDiningTables");
        fs.MapPost("/tables", async (SaveTableCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = null }, ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.TablesManage).Produces<DiningTableDto>().ProducesValidationProblem().WithName("CreateDiningTable");
        fs.MapPut("/tables/{id:guid}", async (Guid id, SaveTableCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = id }, ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.TablesManage).Produces<DiningTableDto>().ProducesValidationProblem().WithName("UpdateDiningTable");
        fs.MapDelete("/tables/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new DeleteTableCommand(id), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.TablesManage).Produces(StatusCodes.Status204NoContent).WithName("DeleteDiningTable");
        fs.MapPost("/tables/{id:guid}/qr", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new RegenerateTableQrCommand(id), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.TablesManage).Produces<string>().WithName("RegenerateDiningTableQr");
        fs.MapPost("/tables/{id:guid}/attend", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new AttendTableCommand(id), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.TabsWrite).Produces(StatusCodes.Status204NoContent).WithName("AttendDiningTable");

        // Cardápio para o garçom lançar (mesmos itens, tamanhos e complementos do cardápio digital, empresa do login).
        fs.MapGet("/waiter/menu", async (IDispatcher d, CancellationToken ct) => (await d.Send(new GetPublicMenuQuery(), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.TabsWrite).Produces<PublicMenuDto>().WithName("GetWaiterMenu");

        fs.MapGet("/tabs", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ListOpenTabsQuery(), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.TabsRead).Produces<IReadOnlyList<TabDto>>().WithName("ListOpenTabs");
        fs.MapPost("/tabs", async (OpenTabCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.TabsWrite).Produces<TabDto>().ProducesValidationProblem().WithName("OpenTab");
        fs.MapGet("/tabs/{id:guid}", async (Guid id, int? parts, IDispatcher d, CancellationToken ct) => (await d.Send(new GetTabQuery(id, parts ?? 1), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.TabsRead).Produces<TabDto>().WithName("GetTab");
        fs.MapPost("/tabs/{id:guid}/items", async (Guid id, TabItemsRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new AddTabItemsCommand(id, body.Items, body.Send), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.TabsWrite).Produces<TabDto>().ProducesValidationProblem().WithName("AddTabItems");
        fs.MapPost("/tabs/{id:guid}/send", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new SendTabCommand(id), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.TabsWrite).Produces<TabDto>().WithName("SendTabToKitchen");
        fs.MapPost("/tabs/{id:guid}/approve", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new ApproveTabItemsCommand(id), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.TabsWrite).Produces<TabDto>().WithName("ApproveTabItems");
        fs.MapPost("/tabs/{id:guid}/items/{itemId:guid}/cancel", async (Guid id, Guid itemId, TabItemCancelRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new CancelTabItemCommand(id, itemId, body.Reason), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.TabsWrite).Produces<TabDto>().ProducesValidationProblem().WithName("CancelTabItem");
        fs.MapPost("/tabs/{id:guid}/transfer", async (Guid id, TabTransferRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new TransferTabCommand(id, body.TableId, body.ItemIds), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.TabsWrite).Produces<TabDto>().WithName("TransferTab");
        fs.MapPost("/tabs/{id:guid}/merge", async (Guid id, TabMergeRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new MergeTabsCommand(id, body.OtherTabId), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.TabsWrite).Produces<TabDto>().WithName("MergeTabs");
        fs.MapPost("/tabs/{id:guid}/request-bill", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new RequestBillCommand(id), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.TabsWrite).Produces<TabDto>().WithName("RequestTabBill");
        fs.MapPut("/tabs/{id:guid}", async (Guid id, TabUpdateRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new UpdateTabCommand(id, body.People, body.ServiceFeeRemoved), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.TabsWrite).Produces<TabDto>().WithName("UpdateTab");
        fs.MapPost("/tabs/{id:guid}/payments", async (Guid id, TabPaymentRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new AddTabPaymentCommand(id, body.Method, body.Amount, body.Received, body.Reference), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.TabsWrite).Produces<TabDto>().ProducesValidationProblem().WithName("AddTabPayment");
        fs.MapDelete("/tabs/{id:guid}/payments/{paymentId:guid}", async (Guid id, Guid paymentId, IDispatcher d, CancellationToken ct) => (await d.Send(new RemoveTabPaymentCommand(id, paymentId), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.TabsWrite).Produces<TabDto>().WithName("RemoveTabPayment");
        fs.MapPost("/tabs/{id:guid}/close", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new CloseTabCommand(id), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.TabsWrite).Produces<TabDto>().ProducesValidationProblem().WithName("CloseTab");
        fs.MapPost("/tabs/{id:guid}/cancel", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new CancelTabCommand(id), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.TabsWrite).Produces(StatusCodes.Status204NoContent).WithName("CancelTab");

        fs.MapGet("/stations", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ListStationsQuery(), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.KdsRead).Produces<IReadOnlyList<KitchenStationDto>>().WithName("ListKitchenStations");
        fs.MapPost("/stations", async (SaveStationCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = null }, ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.StationsManage).Produces<KitchenStationDto>().ProducesValidationProblem().WithName("CreateKitchenStation");
        fs.MapPut("/stations/{id:guid}", async (Guid id, SaveStationCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = id }, ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.StationsManage).Produces<KitchenStationDto>().ProducesValidationProblem().WithName("UpdateKitchenStation");
        fs.MapDelete("/stations/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new DeleteStationCommand(id), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.StationsManage).Produces(StatusCodes.Status204NoContent).WithName("DeleteKitchenStation");

        fs.MapGet("/kds/tickets", async (Guid? stationId, bool? includeDone, IDispatcher d, CancellationToken ct) => (await d.Send(new ListKitchenTicketsQuery(stationId, includeDone ?? false), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.KdsRead).Produces<IReadOnlyList<KitchenTicketDto>>().WithName("ListKitchenTickets");
        fs.MapPost("/kds/tickets/{id:guid}/status", async (Guid id, KitchenTicketStatusRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new AdvanceKitchenTicketCommand(id, body.Status), ct)).ToHttp())
            .RequirePermission(FoodservicePermissions.KdsWrite).Produces<KitchenTicketDto>().WithName("AdvanceKitchenTicket");

        // Público: mesa pelo QR. Empresa pelo domínio (TenantResolutionMiddleware); a mesa pelo código do QR dessa empresa.
        var pub = api.MapGroup("/public/tables").WithTags("Foodservice - Public").AllowAnonymous();
        pub.MapGet("/{token}", async (string token, IDispatcher d, CancellationToken ct) => (await d.Send(new GetPublicTableQuery(token), ct)).ToHttp())
            .Produces<PublicTableDto>().ProducesProblem(StatusCodes.Status404NotFound).WithName("GetPublicTable");
        pub.MapPost("/{token}/orders", async (string token, PublicTableOrderRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new PlacePublicTableOrderCommand(token, body.Items), ct)).ToHttp())
            .Produces<PublicTableDto>().ProducesValidationProblem().WithName("PlacePublicTableOrder");
        pub.MapPost("/{token}/call-waiter", async (string token, IDispatcher d, CancellationToken ct) => (await d.Send(new PublicTableActionCommand(token, "call-waiter"), ct)).ToHttp())
            .Produces<PublicTableDto>().WithName("CallWaiterFromTable");
        pub.MapPost("/{token}/request-bill", async (string token, IDispatcher d, CancellationToken ct) => (await d.Send(new PublicTableActionCommand(token, "request-bill"), ct)).ToHttp())
            .Produces<PublicTableDto>().WithName("RequestBillFromTable");
    }
}
