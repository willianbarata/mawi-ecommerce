using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Mawi.Application.Messaging;
using Mawi.Application.Pagination;
using Mawi.Modules.Inventory.Application;
using Mawi.Modules.Inventory.Contracts;
using Mawi.Web.Auth;
using Mawi.Web.Http;

namespace Mawi.Modules.Inventory.Infrastructure;

public sealed record StockSearchRequest(
    [property: FromQuery(Name = "itemId")] Guid? ItemId,
    [property: FromQuery(Name = "locationId")] Guid? LocationId,
    [property: FromQuery(Name = "belowMinimum")] bool? BelowMinimum,
    [property: FromQuery(Name = "page")] int? Page,
    [property: FromQuery(Name = "pageSize")] int? PageSize);

public sealed record ImportXmlRequest(string Xml, Guid? LocationId);

public sealed record LinkLineRequest(Guid ItemId, Guid? VariantId, decimal? Factor, bool? Remember);

public sealed record RecordCountRequest(Guid ItemId, Guid? VariantId, decimal Quantity, bool? Add);

public sealed partial class InventoryModule
{
    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        var g = api.MapGroup("/inventory").WithTags("Inventory");

        // Locais
        g.MapGet("/locations", async (bool? includeInactive, IDispatcher d, CancellationToken ct) => (await d.Send(new ListLocationsQuery(includeInactive ?? false), ct)).ToHttp())
            .RequirePermission(InventoryPermissions.StockRead)
            .Produces<IReadOnlyList<LocationDto>>()
            .WithName("ListStockLocations");

        g.MapPost("/locations", async (SaveLocationCommand body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(body with { Id = null }, ct)).ToCreated(id => $"/api/v1/inventory/locations/{id}"))
            .RequirePermission(InventoryPermissions.LocationsManage)
            .Produces<Guid>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .WithName("CreateStockLocation");

        g.MapPut("/locations/{id:guid}", async (Guid id, SaveLocationCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = id }, ct)).ToHttp())
            .RequirePermission(InventoryPermissions.LocationsManage)
            .Produces<Guid>()
            .ProducesValidationProblem()
            .WithName("UpdateStockLocation");

        // Saldos, movimentos e consultas
        g.MapGet("/stock", async ([AsParameters] StockSearchRequest q, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new SearchStockQuery(q.ItemId, q.LocationId, q.BelowMinimum ?? false, q.Page ?? 1, q.PageSize ?? 50), ct)).ToHttp())
            .RequirePermission(InventoryPermissions.StockRead)
            .Produces<PagedResult<StockItemDto>>()
            .WithName("SearchStock");

        g.MapPut("/stock/limits", async (SetStockLimitsCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(InventoryPermissions.StockWrite)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .WithName("SetStockLimits");

        g.MapPost("/movements", async (PostMovementCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(InventoryPermissions.StockWrite)
            .Produces<IReadOnlyList<Guid>>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("PostStockMovement");

        g.MapPost("/transfers", async (TransferStockCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(InventoryPermissions.StockWrite)
            .Produces<Guid>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("TransferStock");

        g.MapGet("/kardex/{itemId:guid}", async (Guid itemId, Guid? variantId, Guid? locationId, int? page, int? pageSize, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new KardexQuery(itemId, variantId, locationId, page ?? 1, pageSize ?? 50), ct)).ToHttp())
            .RequirePermission(InventoryPermissions.StockRead)
            .Produces<PagedResult<MovementDto>>()
            .WithName("GetKardex");

        g.MapGet("/lots", async (Guid itemId, Guid? variantId, Guid? locationId, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new ListLotsQuery(itemId, variantId, locationId), ct)).ToHttp())
            .RequirePermission(InventoryPermissions.StockRead)
            .Produces<IReadOnlyList<LotDto>>()
            .WithName("ListLots");

        g.MapGet("/serials", async (string? q, Guid? itemId, IDispatcher d, CancellationToken ct) => (await d.Send(new SearchSerialsQuery(q, itemId), ct)).ToHttp())
            .RequirePermission(InventoryPermissions.StockRead)
            .Produces<IReadOnlyList<SerialDto>>()
            .WithName("SearchSerials");

        g.MapGet("/alerts", async (int? expiringInDays, IDispatcher d, CancellationToken ct) => (await d.Send(new StockAlertsQuery(expiringInDays ?? 30), ct)).ToHttp())
            .RequirePermission(InventoryPermissions.StockRead)
            .Produces<IReadOnlyList<AlertDto>>()
            .WithName("GetStockAlerts");

        // Fornecedores
        g.MapGet("/suppliers", async (string? q, int? page, int? pageSize, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new SearchSuppliersQuery(q, page ?? 1, pageSize ?? 25), ct)).ToHttp())
            .RequirePermission(InventoryPermissions.StockRead)
            .Produces<PagedResult<SupplierDto>>()
            .WithName("SearchSuppliers");

        g.MapGet("/suppliers/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new GetSupplierQuery(id), ct)).ToHttp())
            .RequirePermission(InventoryPermissions.StockRead)
            .Produces<SupplierDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("GetSupplier");

        g.MapPost("/suppliers", async (SaveSupplierCommand body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(body with { Id = null }, ct)).ToCreated(id => $"/api/v1/inventory/suppliers/{id}"))
            .RequirePermission(InventoryPermissions.SuppliersWrite)
            .Produces<Guid>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("CreateSupplier");

        g.MapPut("/suppliers/{id:guid}", async (Guid id, SaveSupplierCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = id }, ct)).ToHttp())
            .RequirePermission(InventoryPermissions.SuppliersWrite)
            .Produces<Guid>()
            .ProducesValidationProblem()
            .WithName("UpdateSupplier");

        // Entradas de mercadoria
        g.MapGet("/purchase-entries", async (string? status, int? page, int? pageSize, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new ListEntriesQuery(status, page ?? 1, pageSize ?? 25), ct)).ToHttp())
            .RequirePermission(InventoryPermissions.StockRead)
            .Produces<PagedResult<EntryListItemDto>>()
            .WithName("ListPurchaseEntries");

        g.MapGet("/purchase-entries/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new GetEntryQuery(id), ct)).ToHttp())
            .RequirePermission(InventoryPermissions.StockRead)
            .Produces<EntryDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("GetPurchaseEntry");

        g.MapPost("/purchase-entries", async (CreateEntryCommand body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(body, ct)).ToCreated(id => $"/api/v1/inventory/purchase-entries/{id}"))
            .RequirePermission(InventoryPermissions.PurchasesWrite)
            .Produces<Guid>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .WithName("CreatePurchaseEntry");

        g.MapPost("/purchase-entries/import-xml", async (ImportXmlRequest body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new ImportNfeXmlCommand(body.Xml, body.LocationId), ct)).ToCreated(id => $"/api/v1/inventory/purchase-entries/{id}"))
            .RequirePermission(InventoryPermissions.PurchasesWrite)
            .Produces<Guid>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("ImportPurchaseEntryXml");

        g.MapPut("/purchase-entries/{id:guid}/lines/{lineId:guid}/link", async (Guid id, Guid lineId, LinkLineRequest body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new LinkEntryLineCommand(id, lineId, body.ItemId, body.VariantId, body.Factor ?? 1, body.Remember ?? true), ct)).ToHttp())
            .RequirePermission(InventoryPermissions.PurchasesWrite)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .WithName("LinkPurchaseEntryLine");

        g.MapPost("/purchase-entries/{id:guid}/{action:regex(^(post|cancel)$)}", async (Guid id, string action, IDispatcher d, CancellationToken ct) =>
                action == "post" ? (await d.Send(new PostEntryCommand(id), ct)).ToHttp() : (await d.Send(new CancelEntryCommand(id), ct)).ToHttp())
            .RequirePermission(InventoryPermissions.PurchasesWrite)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("ChangePurchaseEntryStatus");

        // Inventários (contagem)
        g.MapGet("/counts", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ListCountsQuery(), ct)).ToHttp())
            .RequirePermission(InventoryPermissions.CountsWrite)
            .Produces<IReadOnlyList<CountListItemDto>>()
            .WithName("ListInventoryCounts");

        g.MapGet("/counts/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new GetCountQuery(id), ct)).ToHttp())
            .RequirePermission(InventoryPermissions.CountsWrite)
            .Produces<CountDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("GetInventoryCount");

        g.MapPost("/counts", async (OpenCountCommand body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(body, ct)).ToCreated(id => $"/api/v1/inventory/counts/{id}"))
            .RequirePermission(InventoryPermissions.CountsWrite)
            .Produces<Guid>(StatusCodes.Status201Created)
            .WithName("OpenInventoryCount");

        g.MapPut("/counts/{id:guid}/items", async (Guid id, RecordCountRequest body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new RecordCountCommand(id, body.ItemId, body.VariantId, body.Quantity, body.Add ?? false), ct)).ToHttp())
            .RequirePermission(InventoryPermissions.CountsWrite)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .WithName("RecordInventoryCount");

        g.MapPost("/counts/{id:guid}/approve", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new ApproveCountCommand(id), ct)).ToHttp())
            .RequirePermission(InventoryPermissions.CountsApprove)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("ApproveInventoryCount");

        g.MapPost("/counts/{id:guid}/cancel", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new CancelCountCommand(id), ct)).ToHttp())
            .RequirePermission(InventoryPermissions.CountsWrite)
            .Produces(StatusCodes.Status204NoContent)
            .WithName("CancelInventoryCount");
    }
}
