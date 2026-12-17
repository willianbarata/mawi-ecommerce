using Mawi.Application.Abstractions;
using Mawi.Application.Events;
using Mawi.Application.Messaging;
using Mawi.Application.Pagination;
using Mawi.Modules.Finance.Contracts;
using Mawi.Modules.Inventory.Contracts;
using Mawi.Modules.Inventory.Domain;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.Time;

namespace Mawi.Modules.Inventory.Application;

// ---------- Fornecedores ----------

public sealed record SupplierDto(Guid Id, string Name, string? TradeName, string? Document, string? Phone, string? Email, string? ContactName, int? PaymentTermDays, string? Notes, bool IsActive);

public sealed record SearchSuppliersQuery(string? Q, int Page = 1, int PageSize = 25) : IQuery<PagedResult<SupplierDto>>;

internal sealed class SearchSuppliersHandler(IInventoryRepository repository) : IQueryHandler<SearchSuppliersQuery, PagedResult<SupplierDto>>
{
    public async Task<Result<PagedResult<SupplierDto>>> Handle(SearchSuppliersQuery r, CancellationToken cancellationToken)
    {
        var page = await repository.SearchSuppliersAsync(r.Q, new PageRequest(r.Page, r.PageSize), cancellationToken);
        return new PagedResult<SupplierDto>(page.Items.Select(PurchaseMapping.ToDto).ToList(), page.Page, page.PageSize, page.TotalCount);
    }
}

public sealed record GetSupplierQuery(Guid Id) : IQuery<SupplierDto>;

internal sealed class GetSupplierHandler(IInventoryRepository repository) : IQueryHandler<GetSupplierQuery, SupplierDto>
{
    public async Task<Result<SupplierDto>> Handle(GetSupplierQuery r, CancellationToken cancellationToken) =>
        await repository.GetSupplierAsync(r.Id, cancellationToken) is { } s ? PurchaseMapping.ToDto(s) : InventoryErrors.SupplierNotFound;
}

public sealed record SaveSupplierCommand(Guid? Id, string Name, string? TradeName = null, string? Document = null, string? Phone = null, string? Email = null, string? ContactName = null, int? PaymentTermDays = null, string? Notes = null, bool IsActive = true) : ICommand<Guid>;

internal sealed class SaveSupplierHandler(ITenantContext tenant, IInventoryRepository repository) : ICommandHandler<SaveSupplierCommand, Guid>
{
    public async Task<Result<Guid>> Handle(SaveSupplierCommand r, CancellationToken cancellationToken)
    {
        Supplier supplier;
        if (r.Id is { } id)
        {
            var found = await repository.GetSupplierAsync(id, cancellationToken);
            if (found is null)
            {
                return InventoryErrors.SupplierNotFound;
            }

            supplier = found;
        }
        else
        {
            var created = Supplier.Create(tenant.RequireTenantId(), r.Name);
            if (created.IsFailure)
            {
                return created.Error;
            }

            supplier = created.Value;
        }

        var updated = supplier.Update(r.Name, r.TradeName, r.Document, r.Phone, r.Email, r.ContactName, r.PaymentTermDays, r.Notes, r.IsActive);
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        if (supplier.Document is not null && await repository.FindSupplierByDocumentAsync(supplier.Document, cancellationToken) is { } other && other.Id != supplier.Id)
        {
            return InventoryErrors.SupplierDuplicated;
        }

        if (r.Id is null)
        {
            repository.Add(supplier);
        }

        await repository.SaveChangesAsync(cancellationToken);
        return supplier.Id;
    }
}

// ---------- Entradas de mercadoria ----------

public sealed record EntryLineDto(Guid Id, string? SupplierCode, string Description, string? Barcode, string? Ncm, string? Unit, decimal Quantity, decimal UnitCost, decimal Total, Guid? ItemId, Guid? VariantId, decimal Factor, bool AutoLinked, string? LotNumber, DateOnly? LotExpiresOn, decimal LandedUnitCost);

public sealed record EntryDto(Guid Id, string Status, Guid LocationId, Guid? SupplierId, string? SupplierName, string? InvoiceNumber, string? InvoiceSeries, string? AccessKey, DateTimeOffset? IssuedAt, decimal Freight, decimal OtherCosts, decimal ProductsTotal, decimal Total, int UnlinkedLines, DateTimeOffset? PostedAt, IReadOnlyList<EntryLineDto> Lines);

public sealed record EntryListItemDto(Guid Id, string Status, string? SupplierName, string? InvoiceNumber, DateTimeOffset? IssuedAt, decimal Total, int Lines, int UnlinkedLines);

internal static class PurchaseMapping
{
    public static SupplierDto ToDto(Supplier s) => new(s.Id, s.Name, s.TradeName, s.Document, s.Phone, s.Email, s.ContactName, s.PaymentTermDays, s.Notes, s.IsActive);

    public static EntryDto ToDto(PurchaseEntry e, string? supplierName) => new(
        e.Id, e.Status.ToString(), e.LocationId, e.SupplierId, supplierName, e.InvoiceNumber, e.InvoiceSeries, e.AccessKey, e.IssuedAt, e.Freight, e.OtherCosts, e.ProductsTotal, e.Total,
        e.Lines.Count(l => l.ItemId is null), e.PostedAt,
        e.Lines.Select(l => new EntryLineDto(l.Id, l.SupplierCode, l.Description, l.Barcode, l.Ncm, l.Unit, l.Quantity, l.UnitCost, l.Total, l.ItemId, l.VariantId, l.Factor, l.AutoLinked, l.LotNumber, l.LotExpiresOn, e.LandedUnitCost(l))).ToList());
}

public sealed record EntryLineInput(Guid? ItemId, Guid? VariantId, string? SupplierCode, string? Description, decimal Quantity, decimal UnitCost, decimal? Factor = null, string? LotNumber = null, DateOnly? LotExpiresOn = null);

/// <summary>Entrada manual (sem XML): itens já escolhidos do catálogo.</summary>
public sealed record CreateEntryCommand(Guid? LocationId, Guid? SupplierId, string? InvoiceNumber, string? InvoiceSeries, DateTimeOffset? IssuedAt, decimal Freight, decimal OtherCosts, string? Notes, IReadOnlyList<EntryLineInput> Lines) : ICommand<Guid>;

internal sealed class CreateEntryHandler(ITenantContext tenant, IInventoryRepository repository, StockPoster poster) : ICommandHandler<CreateEntryCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreateEntryCommand r, CancellationToken cancellationToken)
    {
        var location = await poster.ResolveLocationAsync(r.LocationId, cancellationToken);
        if (location.IsFailure)
        {
            return location.Error;
        }

        if (r.SupplierId is { } sid && await repository.GetSupplierAsync(sid, cancellationToken) is null)
        {
            return InventoryErrors.SupplierNotFound;
        }

        var entry = PurchaseEntry.Create(tenant.RequireTenantId(), location.Value.Id, r.SupplierId);
        var invoice = entry.SetInvoice(r.InvoiceNumber, r.InvoiceSeries, null, r.IssuedAt, r.Freight, r.OtherCosts, r.Notes);
        if (invoice.IsFailure)
        {
            return invoice.Error;
        }

        foreach (var input in r.Lines ?? [])
        {
            var description = input.Description;
            if (input.ItemId is { } itemId)
            {
                var item = await poster.GetItemAsync(itemId, input.VariantId, cancellationToken);
                if (item.IsFailure)
                {
                    return item.Error;
                }

                description ??= item.Value.Name;
            }

            var line = entry.AddLine(input.SupplierCode, description ?? string.Empty, null, null, null, input.Quantity, input.UnitCost, input.LotNumber, input.LotExpiresOn);
            if (line.IsFailure)
            {
                return line.Error;
            }

            if (input.ItemId is { } linked)
            {
                entry.Link(line.Value.Id, linked, input.VariantId, input.Factor ?? 1);
            }
        }

        repository.Add(entry);
        await repository.SaveChangesAsync(cancellationToken);
        return entry.Id;
    }
}

public sealed record ImportNfeXmlCommand(string Xml, Guid? LocationId) : ICommand<Guid>;

/// <summary>
/// CA-INV-01: importa o XML, cria o fornecedor pelo CNPJ se não existir e vincula automaticamente
/// os itens que já foram vinculados antes (memória por fornecedor + código do produto dele).
/// </summary>
internal sealed class ImportNfeXmlHandler(ITenantContext tenant, IInventoryRepository repository, StockPoster poster) : ICommandHandler<ImportNfeXmlCommand, Guid>
{
    public async Task<Result<Guid>> Handle(ImportNfeXmlCommand r, CancellationToken cancellationToken)
    {
        var parsed = NfeXmlParser.Parse(r.Xml);
        if (parsed.IsFailure)
        {
            return parsed.Error;
        }

        var nfe = parsed.Value;
        if (nfe.AccessKey is { } key && await repository.AccessKeyExistsAsync(key, cancellationToken))
        {
            return InventoryErrors.InvoiceAlreadyImported;
        }

        var location = await poster.ResolveLocationAsync(r.LocationId, cancellationToken);
        if (location.IsFailure)
        {
            return location.Error;
        }

        Supplier? supplier = nfe.SupplierDocument is null ? null : await repository.FindSupplierByDocumentAsync(nfe.SupplierDocument, cancellationToken);
        if (supplier is null)
        {
            var created = Supplier.Create(tenant.RequireTenantId(), nfe.SupplierName);
            if (created.IsFailure)
            {
                return created.Error;
            }

            supplier = created.Value;
            var updated = supplier.Update(nfe.SupplierName, nfe.SupplierTradeName, nfe.SupplierDocument, null, null, null, null, "Criado pela importação de NF-e.", true);
            if (updated.IsFailure)
            {
                supplier.Update(nfe.SupplierName, nfe.SupplierTradeName, null, null, null, null, null, $"Documento informado na NF-e: {nfe.SupplierDocument}", true);
            }

            repository.Add(supplier);
        }

        var entry = PurchaseEntry.Create(tenant.RequireTenantId(), location.Value.Id, supplier.Id);
        var invoice = entry.SetInvoice(nfe.Number, nfe.Series, nfe.AccessKey, nfe.IssuedAt, nfe.Freight, nfe.OtherCosts, null);
        if (invoice.IsFailure)
        {
            return invoice.Error;
        }

        var links = (await repository.FindLinksAsync(supplier.Id, nfe.Items.Select(i => i.Code).Distinct().ToList(), cancellationToken)).ToDictionary(l => l.SupplierCode);
        foreach (var item in nfe.Items)
        {
            // Um item com vários lotes vira uma linha por lote (cada uma com sua validade).
            var parts = item.Lots.Count > 0 && item.Lots.Sum(l => l.Quantity) == item.Quantity
                ? item.Lots.Select(l => (l.Quantity, (NfeLot?)l)).ToList()
                : [(item.Quantity, item.Lots.FirstOrDefault())];
            foreach (var (quantity, lot) in parts)
            {
                var line = entry.AddLine(item.Code, item.Description, item.Barcode, item.Ncm, item.Unit, quantity, item.UnitCost, lot?.Number, lot?.ExpiresOn, lot?.ManufacturedOn);
                if (line.IsFailure)
                {
                    return line.Error;
                }

                if (links.TryGetValue(item.Code, out var link))
                {
                    line.Value.AutoLink(link.ItemId, link.VariantId, link.Factor);
                }
            }
        }

        repository.Add(entry);
        await repository.SaveChangesAsync(cancellationToken);
        return entry.Id;
    }
}

public sealed record GetEntryQuery(Guid Id) : IQuery<EntryDto>;

internal sealed class GetEntryHandler(IInventoryRepository repository) : IQueryHandler<GetEntryQuery, EntryDto>
{
    public async Task<Result<EntryDto>> Handle(GetEntryQuery r, CancellationToken cancellationToken)
    {
        var entry = await repository.GetEntryAsync(r.Id, cancellationToken);
        if (entry is null)
        {
            return InventoryErrors.EntryNotFound;
        }

        var supplier = entry.SupplierId is { } sid ? await repository.GetSupplierAsync(sid, cancellationToken) : null;
        return PurchaseMapping.ToDto(entry, supplier?.Name);
    }
}

public sealed record ListEntriesQuery(string? Status, int Page = 1, int PageSize = 25) : IQuery<PagedResult<EntryListItemDto>>;

internal sealed class ListEntriesHandler(IInventoryRepository repository) : IQueryHandler<ListEntriesQuery, PagedResult<EntryListItemDto>>
{
    public async Task<Result<PagedResult<EntryListItemDto>>> Handle(ListEntriesQuery r, CancellationToken cancellationToken)
    {
        var page = await repository.ListEntriesAsync(r.Status, new PageRequest(r.Page, r.PageSize), cancellationToken);
        var suppliers = new Dictionary<Guid, string>();
        foreach (var sid in page.Items.Where(e => e.SupplierId is not null).Select(e => e.SupplierId!.Value).Distinct())
        {
            if (await repository.GetSupplierAsync(sid, cancellationToken) is { } s)
            {
                suppliers[sid] = s.Name;
            }
        }

        var items = page.Items.Select(e => new EntryListItemDto(e.Id, e.Status.ToString(), e.SupplierId is { } id && suppliers.TryGetValue(id, out var n) ? n : null, e.InvoiceNumber, e.IssuedAt, e.Total, e.Lines.Count, e.Lines.Count(l => l.ItemId is null))).ToList();
        return new PagedResult<EntryListItemDto>(items, page.Page, page.PageSize, page.TotalCount);
    }
}

/// <summary>Vincula a linha da nota a um item do catálogo; <paramref name="Remember"/> memoriza para as próximas notas do fornecedor.</summary>
public sealed record LinkEntryLineCommand(Guid EntryId, Guid LineId, Guid ItemId, Guid? VariantId, decimal Factor = 1, bool Remember = true) : ICommand;

internal sealed class LinkEntryLineHandler(ITenantContext tenant, IInventoryRepository repository, StockPoster poster) : ICommandHandler<LinkEntryLineCommand>
{
    public async Task<Result> Handle(LinkEntryLineCommand r, CancellationToken cancellationToken)
    {
        var entry = await repository.GetEntryAsync(r.EntryId, cancellationToken);
        if (entry is null)
        {
            return InventoryErrors.EntryNotFound;
        }

        var item = await poster.GetItemAsync(r.ItemId, r.VariantId, cancellationToken);
        if (item.IsFailure)
        {
            return item.Error;
        }

        var linked = entry.Link(r.LineId, r.ItemId, r.VariantId, r.Factor);
        if (linked.IsFailure)
        {
            return linked;
        }

        var line = entry.Lines.First(l => l.Id == r.LineId);
        if (r.Remember && entry.SupplierId is { } supplierId && line.SupplierCode is { } code)
        {
            var existing = (await repository.FindLinksAsync(supplierId, [code], cancellationToken)).FirstOrDefault();
            if (existing is null)
            {
                var created = SupplierItemLink.Create(tenant.RequireTenantId(), supplierId, code, r.ItemId, r.VariantId, r.Factor);
                if (created.IsFailure)
                {
                    return created.Error;
                }

                repository.Add(created.Value);
            }
            else
            {
                existing.Change(r.ItemId, r.VariantId, r.Factor);
            }

            // Outras linhas da mesma nota com o mesmo código já saem vinculadas.
            foreach (var other in entry.Lines.Where(l => l.Id != line.Id && l.SupplierCode == code && l.ItemId is null))
            {
                entry.Link(other.Id, r.ItemId, r.VariantId, r.Factor);
            }
        }

        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed record PostEntryCommand(Guid EntryId) : ICommand;

/// <summary>Lança a entrada: um movimento por linha, com custo de entrada já com frete/despesas rateados (RN-INV-02).</summary>
internal sealed class PostEntryHandler(IInventoryRepository repository, StockPoster poster, IClock clock, IEventBus bus, IFinanceService? finance = null) : ICommandHandler<PostEntryCommand>
{
    public async Task<Result> Handle(PostEntryCommand r, CancellationToken cancellationToken)
    {
        var entry = await repository.GetEntryAsync(r.EntryId, cancellationToken);
        if (entry is null)
        {
            return InventoryErrors.EntryNotFound;
        }

        var marked = entry.MarkPosted(clock.UtcNow);
        if (marked.IsFailure)
        {
            return marked;
        }

        var source = new MovementSource(StockDocumentTypes.PurchaseEntry, entry.Id, entry.InvoiceNumber is null ? null : $"NF {entry.InvoiceNumber}");
        foreach (var line in entry.Lines)
        {
            var posted = await poster.PostAsync(
                new PostRequest(line.ItemId!.Value, line.VariantId, entry.LocationId, MovementKind.PurchaseIn, line.Quantity * line.Factor, entry.LandedUnitCost(line), source, line.LotNumber, line.LotExpiresOn, line.LotManufacturedOn),
                cancellationToken);
            if (posted.IsFailure)
            {
                return posted.Error;
            }
        }

        var supplier = entry.SupplierId is { } sid ? await repository.GetSupplierAsync(sid, cancellationToken) : null;
        var dueDays = supplier?.PaymentTermDays ?? 30;
        bus.Publish(new PurchaseEntryPostedIntegrationEvent(entry.TenantId, entry.Id, entry.SupplierId, entry.Total, supplier?.PaymentTermDays, entry.InvoiceNumber));
        await (finance?.RegisterPurchasePayableAsync(entry.Id, entry.InvoiceNumber, entry.SupplierId, entry.Total, clock.UtcNow.AddDays(dueDays), cancellationToken) ?? Task.CompletedTask);
        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed record CancelEntryCommand(Guid EntryId) : ICommand;

internal sealed class CancelEntryHandler(IInventoryRepository repository) : ICommandHandler<CancelEntryCommand>
{
    public async Task<Result> Handle(CancelEntryCommand r, CancellationToken cancellationToken)
    {
        var entry = await repository.GetEntryAsync(r.EntryId, cancellationToken);
        if (entry is null)
        {
            return InventoryErrors.EntryNotFound;
        }

        var result = entry.Cancel();
        if (result.IsSuccess)
        {
            await repository.SaveChangesAsync(cancellationToken);
        }

        return result;
    }
}
