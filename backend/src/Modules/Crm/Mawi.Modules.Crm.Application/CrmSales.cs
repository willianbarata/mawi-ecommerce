using Mawi.Application.Abstractions;
using Mawi.Application.Messaging;
using Mawi.Modules.Catalog.Contracts;
using Mawi.Modules.Crm.Domain;
using Mawi.Modules.Customers.Contracts;
using Mawi.Modules.Sales.Contracts;
using Mawi.Modules.ServiceOrders.Contracts;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.Time;

namespace Mawi.Modules.Crm.Application;

public sealed record PipelineDto(Guid Id, string Name, bool IsDefault, IReadOnlyList<PipelineStage> Stages, IReadOnlyList<string> LossReasons);

public sealed record LeadDto(Guid Id, string Name, string? Phone, string? Email, string? Company, string Source, string? Message, string? UtmSource, string? UtmMedium, string? UtmCampaign,
    string Status, Guid? CustomerId, Guid? DealId, DateTimeOffset ReceivedAt);

internal static class SalesMapping
{
    public static PipelineDto ToDto(Pipeline p) => new(p.Id, p.Name, p.IsDefault, p.Stages, p.LossReasons);

    public static LeadDto ToDto(Lead l) =>
        new(l.Id, l.Name, l.Phone, l.Email, l.Company, l.Source, l.Message, l.UtmSource, l.UtmMedium, l.UtmCampaign, l.Status.ToString(), l.CustomerId, l.DealId, l.ReceivedAt);
}

// ============================================================
// Funis (F11-BE-02)
// ============================================================

public sealed record ListPipelinesQuery : IQuery<IReadOnlyList<PipelineDto>>;

internal sealed class ListPipelinesHandler(CrmDefaults defaults, ICrmRepository repository) : IQueryHandler<ListPipelinesQuery, IReadOnlyList<PipelineDto>>
{
    public async Task<Result<IReadOnlyList<PipelineDto>>> Handle(ListPipelinesQuery r, CancellationToken cancellationToken)
    {
        var list = await defaults.PipelinesAsync(cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success<IReadOnlyList<PipelineDto>>(list.OrderByDescending(p => p.IsDefault).ThenBy(p => p.Name).Select(SalesMapping.ToDto).ToList());
    }
}

public sealed record SavePipelineCommand(Guid? Id, string Name, IReadOnlyList<PipelineStage> Stages, IReadOnlyList<string>? LossReasons) : ICommand<PipelineDto>;

internal sealed class SavePipelineHandler(CrmDefaults defaults, ICrmRepository repository, ITenantContext tenant) : ICommandHandler<SavePipelineCommand, PipelineDto>
{
    public async Task<Result<PipelineDto>> Handle(SavePipelineCommand r, CancellationToken cancellationToken)
    {
        var list = await defaults.PipelinesAsync(cancellationToken);
        Pipeline pipeline;
        if (r.Id is { } id)
        {
            var found = list.FirstOrDefault(p => p.Id == id);
            if (found is null)
            {
                return CrmErrors.NotFound;
            }

            // Etapa com negócio aberto não pode sumir do funil.
            var open = await repository.SearchDealsAsync(id, DealStatus.Open, null, null, 5000, cancellationToken);
            if (open.Any(d => (r.Stages ?? []).All(s => s.Id != d.StageId)))
            {
                return CrmErrors.InvalidStage;
            }

            var updated = found.Update(r.Name, r.Stages ?? [], r.LossReasons ?? []);
            if (updated.IsFailure)
            {
                return updated.Error;
            }

            pipeline = found;
        }
        else
        {
            var created = Pipeline.Create(tenant.RequireTenantId(), r.Name, r.Stages ?? [], r.LossReasons ?? [], false);
            if (created.IsFailure)
            {
                return created.Error;
            }

            pipeline = created.Value;
            repository.Add(pipeline);
        }

        await repository.SaveChangesAsync(cancellationToken);
        return SalesMapping.ToDto(pipeline);
    }
}

// ============================================================
// Negócios (F11-BE-02, RN-CRM-06, CA-CRM-04)
// ============================================================

public sealed record SearchDealsQuery(Guid? PipelineId, string? Status, Guid? CustomerId, string? Q) : IQuery<IReadOnlyList<DealDto>>;

internal sealed class SearchDealsHandler(ICrmRepository repository, CrmDefaults defaults, IClock clock) : IQueryHandler<SearchDealsQuery, IReadOnlyList<DealDto>>
{
    public async Task<Result<IReadOnlyList<DealDto>>> Handle(SearchDealsQuery r, CancellationToken cancellationToken)
    {
        var pipelines = (await defaults.PipelinesAsync(cancellationToken)).ToDictionary(p => p.Id);
        DealStatus? status = Enum.TryParse<DealStatus>(r.Status, true, out var s) ? s : null;
        var now = clock.UtcNow;
        var list = await repository.SearchDealsAsync(r.PipelineId, status, r.CustomerId, r.Q, 500, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success<IReadOnlyList<DealDto>>(list.Select(d => CrmMapping.ToDto(d, pipelines.GetValueOrDefault(d.PipelineId), now)).ToList());
    }
}

public sealed record GetDealQuery(Guid Id) : IQuery<DealDto>;

internal sealed class GetDealHandler(ICrmRepository repository, CrmDefaults defaults, IClock clock) : IQueryHandler<GetDealQuery, DealDto>
{
    public async Task<Result<DealDto>> Handle(GetDealQuery r, CancellationToken cancellationToken)
    {
        var deal = await repository.GetDealAsync(r.Id, cancellationToken);
        if (deal is null)
        {
            return CrmErrors.NotFound;
        }

        var pipeline = (await defaults.PipelinesAsync(cancellationToken)).FirstOrDefault(p => p.Id == deal.PipelineId);
        return CrmMapping.ToDto(deal, pipeline, clock.UtcNow);
    }
}

public sealed record DealItemRequest(Guid ItemId, decimal Quantity);

/// <summary>Cria ou altera o negócio; itens de interesse têm nome e preço do catálogo (servidor).</summary>
public sealed record SaveDealCommand(Guid? Id, Guid? PipelineId, Guid? StageId, string Title, Guid? CustomerId, string? CustomerName, decimal Value, Guid? OwnerUserId, string? Source,
    DateOnly? ExpectedCloseDate, IReadOnlyList<DealItemRequest>? Items, string? Notes) : ICommand<DealDto>;

internal sealed class SaveDealHandler(ICrmRepository repository, CrmDefaults defaults, ICustomerQueries customers, ICatalogQueries catalog, ITenantContext tenant, ICurrentUser user, IClock clock, IDispatcher dispatcher)
    : ICommandHandler<SaveDealCommand, DealDto>
{
    public async Task<Result<DealDto>> Handle(SaveDealCommand r, CancellationToken cancellationToken)
    {
        string? customerName = r.CustomerName;
        if (r.CustomerId is { } cid)
        {
            var customer = await customers.GetAsync(cid, cancellationToken);
            if (customer is null)
            {
                return CrmErrors.NotFound;
            }

            customerName = customer.Name;
        }

        var requested = r.Items ?? [];
        var snapshots = requested.Count == 0 ? [] : await catalog.GetCostsAsync(requested.Select(i => i.ItemId).Distinct(), cancellationToken);
        if (requested.Any(i => snapshots.All(s => s.ItemId != i.ItemId)))
        {
            return CrmErrors.NotFound;
        }

        var items = requested.Select(i =>
        {
            var snap = snapshots.First(s => s.ItemId == i.ItemId);
            return new DealItem(i.ItemId, snap.Name, decimal.Round(i.Quantity, 3), snap.Price);
        }).ToList();

        var pipelines = await defaults.PipelinesAsync(cancellationToken);
        Deal deal;
        if (r.Id is { } id)
        {
            var found = await repository.GetDealAsync(id, cancellationToken);
            if (found is null)
            {
                return CrmErrors.NotFound;
            }

            if (found.Status != DealStatus.Open)
            {
                return CrmErrors.DealClosed;
            }

            var updated = found.Update(r.Title, customerName ?? found.CustomerName, r.Value, r.OwnerUserId, r.Source, r.ExpectedCloseDate, items, r.Notes);
            if (updated.IsFailure)
            {
                return updated.Error;
            }

            if (r.CustomerId is { } linked && found.CustomerId != linked)
            {
                found.LinkCustomer(linked, customerName!);
            }

            deal = found;
        }
        else
        {
            var pipeline = r.PipelineId is { } pid ? pipelines.FirstOrDefault(p => p.Id == pid) : pipelines.FirstOrDefault(p => p.IsDefault) ?? pipelines[0];
            if (pipeline is null)
            {
                return CrmErrors.NotFound;
            }

            var created = Deal.Create(tenant.RequireTenantId(), pipeline, r.StageId, r.Title, r.CustomerId, customerName ?? string.Empty, null, r.Value, r.OwnerUserId ?? user.UserId, r.Source,
                r.ExpectedCloseDate, items, r.Notes, clock.UtcNow, user.UserId);
            if (created.IsFailure)
            {
                return created.Error;
            }

            deal = created.Value;
            repository.Add(deal);
        }

        await repository.SaveChangesAsync(cancellationToken);
        return await dispatcher.Send(new GetDealQuery(deal.Id), cancellationToken);
    }
}

public sealed record MoveDealCommand(Guid Id, Guid StageId) : ICommand<DealDto>;

internal sealed class MoveDealHandler(ICrmRepository repository, CrmDefaults defaults, ICurrentUser user, IClock clock, IDispatcher dispatcher) : ICommandHandler<MoveDealCommand, DealDto>
{
    public async Task<Result<DealDto>> Handle(MoveDealCommand r, CancellationToken cancellationToken)
    {
        var deal = await repository.GetDealAsync(r.Id, cancellationToken);
        var pipeline = deal is null ? null : (await defaults.PipelinesAsync(cancellationToken)).FirstOrDefault(p => p.Id == deal.PipelineId);
        if (deal is null || pipeline is null)
        {
            return CrmErrors.NotFound;
        }

        var moved = deal.MoveTo(pipeline, r.StageId, clock.UtcNow, user.UserId);
        if (moved.IsFailure)
        {
            return moved.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return await dispatcher.Send(new GetDealQuery(deal.Id), cancellationToken);
    }
}

/// <param name="Action">"None", "ServiceOrder" (gera OS com cliente e itens — CA-CRM-04) ou "Quote" (gera orçamento).</param>
public sealed record WinDealCommand(Guid Id, string? Action) : ICommand<DealDto>;

internal sealed class WinDealHandler(ICrmRepository repository, IServiceOrdersApi serviceOrders, ISalesCrmService sales, ICurrentUser user, IClock clock, IDispatcher dispatcher) : ICommandHandler<WinDealCommand, DealDto>
{
    public async Task<Result<DealDto>> Handle(WinDealCommand r, CancellationToken cancellationToken)
    {
        var deal = await repository.GetDealAsync(r.Id, cancellationToken);
        if (deal is null)
        {
            return CrmErrors.NotFound;
        }

        if (deal.Status != DealStatus.Open)
        {
            return CrmErrors.DealClosed;
        }

        var action = string.IsNullOrWhiteSpace(r.Action) ? "None" : r.Action.Trim();
        if (action is "ServiceOrder" or "Quote")
        {
            if (deal.CustomerId is not { } customerId)
            {
                return Error.Validation("crm.customer_required", "Vincule um cliente ao negócio para gerar o documento.");
            }

            if (action == "ServiceOrder")
            {
                var os = await serviceOrders.OpenAsync(customerId, $"{deal.Title}{(deal.Notes is null ? string.Empty : $" — {deal.Notes}")}", deal.Items.Select(i => new ServiceOrderLineRequest(i.ItemId, i.Quantity)).ToList(), cancellationToken);
                if (os.IsFailure)
                {
                    return os.Error;
                }

                deal.MarkGenerated("ServiceOrder", os.Value.Id, os.Value.Number, clock.UtcNow, user.UserId);
            }
            else
            {
                if (deal.Items.Count == 0)
                {
                    return Error.Validation("crm.items_required", "Inclua os produtos ou serviços de interesse para gerar o orçamento.");
                }

                var quote = await sales.CreateQuoteAsync(customerId, deal.Items.Select(i => new CrmQuoteLine(i.ItemId, i.Quantity)).ToList(), deal.Title, cancellationToken);
                if (quote.IsFailure)
                {
                    return quote.Error;
                }

                deal.MarkGenerated("Quote", quote.Value.Id, quote.Value.Number, clock.UtcNow, user.UserId);
            }
        }
        else if (action != "None")
        {
            return CrmErrors.InvalidDeal;
        }

        deal.Win(clock.UtcNow, user.UserId);
        await repository.SaveChangesAsync(cancellationToken);
        return await dispatcher.Send(new GetDealQuery(deal.Id), cancellationToken);
    }
}

public sealed record LoseDealCommand(Guid Id, string Reason) : ICommand<DealDto>;

internal sealed class LoseDealHandler(ICrmRepository repository, ICurrentUser user, IClock clock, IDispatcher dispatcher) : ICommandHandler<LoseDealCommand, DealDto>
{
    public async Task<Result<DealDto>> Handle(LoseDealCommand r, CancellationToken cancellationToken)
    {
        var deal = await repository.GetDealAsync(r.Id, cancellationToken);
        if (deal is null)
        {
            return CrmErrors.NotFound;
        }

        var lost = deal.Lose(r.Reason, clock.UtcNow, user.UserId);
        if (lost.IsFailure)
        {
            return lost.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return await dispatcher.Send(new GetDealQuery(deal.Id), cancellationToken);
    }
}

// ============================================================
// Leads (F11-BE-02/08, RN-CRM-08)
// ============================================================

public sealed record ListLeadsQuery(string? Status) : IQuery<IReadOnlyList<LeadDto>>;

internal sealed class ListLeadsHandler(ICrmRepository repository) : IQueryHandler<ListLeadsQuery, IReadOnlyList<LeadDto>>
{
    public async Task<Result<IReadOnlyList<LeadDto>>> Handle(ListLeadsQuery r, CancellationToken cancellationToken)
    {
        LeadStatus? status = Enum.TryParse<LeadStatus>(r.Status, true, out var s) ? s : null;
        return Result.Success<IReadOnlyList<LeadDto>>((await repository.ListLeadsAsync(status, 500, cancellationToken)).OrderByDescending(l => l.ReceivedAt).Select(SalesMapping.ToDto).ToList());
    }
}

public sealed record CreateLeadCommand(string Name, string? Phone, string? Email, string? Company, string? Source, string? Message, string? UtmSource = null, string? UtmMedium = null, string? UtmCampaign = null)
    : ICommand<LeadDto>;

internal sealed class CreateLeadHandler(ICrmRepository repository, ITenantContext tenant, IClock clock) : ICommandHandler<CreateLeadCommand, LeadDto>
{
    public async Task<Result<LeadDto>> Handle(CreateLeadCommand r, CancellationToken cancellationToken)
    {
        var lead = Lead.Create(tenant.RequireTenantId(), r.Name, r.Phone, r.Email, r.Company, r.Source, r.Message, r.UtmSource, r.UtmMedium, r.UtmCampaign, clock.UtcNow);
        if (lead.IsFailure)
        {
            return lead.Error;
        }

        repository.Add(lead.Value);
        await repository.SaveChangesAsync(cancellationToken);
        return SalesMapping.ToDto(lead.Value);
    }
}

/// <summary>Formulário público (site da loja): campo isca e até 3 contatos por celular/e-mail em 24 h (RN-CRM-08).</summary>
public sealed record PlacePublicLeadCommand(string Name, string? Phone, string? Email, string? Message, string? Source, string? UtmSource, string? UtmMedium, string? UtmCampaign, string? Website) : ICommand;

internal sealed class PlacePublicLeadHandler(ICrmRepository repository, ITenantContext tenant, IClock clock) : ICommandHandler<PlacePublicLeadCommand>
{
    public async Task<Result> Handle(PlacePublicLeadCommand r, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(r.Website))
        {
            return CrmErrors.InvalidLead;
        }

        var now = clock.UtcNow;
        var lead = Lead.Create(tenant.RequireTenantId(), r.Name, r.Phone, r.Email, null, string.IsNullOrWhiteSpace(r.Source) ? "site" : r.Source, r.Message, r.UtmSource, r.UtmMedium, r.UtmCampaign, now);
        if (lead.IsFailure)
        {
            return lead.Error;
        }

        if (await repository.CountRecentLeadsAsync(lead.Value.Phone, lead.Value.Email, now.AddDays(-1), cancellationToken) >= 3)
        {
            return CrmErrors.TooManyLeads;
        }

        repository.Add(lead.Value);
        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

/// <summary>Converte o contato em cliente (cadastro existente pelo celular/e-mail ou novo) e, opcionalmente, em negócio.</summary>
public sealed record ConvertLeadCommand(Guid Id, bool CreateDeal = true, Guid? PipelineId = null, string? DealTitle = null, decimal Value = 0) : ICommand<LeadDto>;

internal sealed class ConvertLeadHandler(ICrmRepository repository, CrmDefaults defaults, ICustomerQueries customers, ITenantContext tenant, ICurrentUser user, IClock clock) : ICommandHandler<ConvertLeadCommand, LeadDto>
{
    public async Task<Result<LeadDto>> Handle(ConvertLeadCommand r, CancellationToken cancellationToken)
    {
        var lead = await repository.GetLeadAsync(r.Id, cancellationToken);
        if (lead is null)
        {
            return CrmErrors.NotFound;
        }

        if (lead.Status != LeadStatus.New)
        {
            return CrmErrors.LeadClosed;
        }

        var now = clock.UtcNow;
        var customerId = await customers.GetOrCreateCustomerAsync(lead.Name, lead.Email, lead.Phone, null, cancellationToken);
        Guid? dealId = null;
        if (r.CreateDeal)
        {
            var pipelines = await defaults.PipelinesAsync(cancellationToken);
            var pipeline = r.PipelineId is { } pid ? pipelines.FirstOrDefault(p => p.Id == pid) : pipelines.FirstOrDefault(p => p.IsDefault) ?? pipelines[0];
            if (pipeline is null)
            {
                return CrmErrors.NotFound;
            }

            var deal = Deal.Create(tenant.RequireTenantId(), pipeline, null, string.IsNullOrWhiteSpace(r.DealTitle) ? lead.Company ?? $"Contato — {lead.Name}" : r.DealTitle, customerId, lead.Name, lead.Id,
                r.Value, user.UserId, lead.Source, null, [], lead.Message, now, user.UserId);
            if (deal.IsFailure)
            {
                return deal.Error;
            }

            repository.Add(deal.Value);
            dealId = deal.Value.Id;
        }

        lead.Convert(customerId, dealId, now);
        await repository.SaveChangesAsync(cancellationToken);
        return SalesMapping.ToDto(lead);
    }
}

public sealed record DiscardLeadCommand(Guid Id) : ICommand<LeadDto>;

internal sealed class DiscardLeadHandler(ICrmRepository repository) : ICommandHandler<DiscardLeadCommand, LeadDto>
{
    public async Task<Result<LeadDto>> Handle(DiscardLeadCommand r, CancellationToken cancellationToken)
    {
        var lead = await repository.GetLeadAsync(r.Id, cancellationToken);
        if (lead is null)
        {
            return CrmErrors.NotFound;
        }

        var discarded = lead.Discard();
        if (discarded.IsFailure)
        {
            return discarded.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return SalesMapping.ToDto(lead);
    }
}

// ============================================================
// Atividades (F11-BE-03)
// ============================================================

public sealed record ListActivitiesQuery(Guid? CustomerId, Guid? DealId, bool? Open) : IQuery<IReadOnlyList<ActivityDto>>;

internal sealed class ListActivitiesHandler(ICrmRepository repository, IClock clock) : IQueryHandler<ListActivitiesQuery, IReadOnlyList<ActivityDto>>
{
    public async Task<Result<IReadOnlyList<ActivityDto>>> Handle(ListActivitiesQuery r, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        return Result.Success<IReadOnlyList<ActivityDto>>((await repository.ListActivitiesAsync(r.CustomerId, r.DealId, r.Open, null, 500, cancellationToken))
            .OrderBy(a => a.Done).ThenBy(a => a.DueAt ?? a.RegisteredAt).Select(a => CrmMapping.ToDto(a, now)).ToList());
    }
}

public sealed record SaveActivityCommand(Guid? Id, string Type, string Title, string? Notes, DateTimeOffset? DueAt, Guid? OwnerUserId, Guid? CustomerId, Guid? DealId, Guid? ServiceOrderId) : ICommand<ActivityDto>;

internal sealed class SaveActivityHandler(ICrmRepository repository, ICustomerQueries customers, ITenantContext tenant, ICurrentUser user, IClock clock) : ICommandHandler<SaveActivityCommand, ActivityDto>
{
    public async Task<Result<ActivityDto>> Handle(SaveActivityCommand r, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        if (r.Id is { } id)
        {
            var found = await repository.GetActivityAsync(id, cancellationToken);
            if (found is null)
            {
                return CrmErrors.NotFound;
            }

            var updated = found.Update(r.Title, r.Notes, r.DueAt, r.OwnerUserId);
            if (updated.IsFailure)
            {
                return updated.Error;
            }

            await repository.SaveChangesAsync(cancellationToken);
            return CrmMapping.ToDto(found, now);
        }

        if (!Enum.TryParse<ActivityType>(r.Type, true, out var type) || !Enum.IsDefined(type))
        {
            return CrmErrors.InvalidActivity;
        }

        string? customerName = null;
        if (r.CustomerId is { } cid)
        {
            var customer = await customers.GetAsync(cid, cancellationToken);
            if (customer is null)
            {
                return CrmErrors.NotFound;
            }

            customerName = customer.Name;
        }

        if (r.DealId is { } did && await repository.GetDealAsync(did, cancellationToken) is null)
        {
            return CrmErrors.NotFound;
        }

        var created = Activity.Create(tenant.RequireTenantId(), type, r.Title, r.Notes, r.DueAt, r.OwnerUserId ?? user.UserId, r.CustomerId, customerName, r.DealId, r.ServiceOrderId, now);
        if (created.IsFailure)
        {
            return created.Error;
        }

        repository.Add(created.Value);
        await repository.SaveChangesAsync(cancellationToken);
        return CrmMapping.ToDto(created.Value, now);
    }
}

public sealed record CompleteActivityCommand(Guid Id, string? Outcome) : ICommand<ActivityDto>;

internal sealed class CompleteActivityHandler(ICrmRepository repository, IClock clock) : ICommandHandler<CompleteActivityCommand, ActivityDto>
{
    public async Task<Result<ActivityDto>> Handle(CompleteActivityCommand r, CancellationToken cancellationToken)
    {
        var activity = await repository.GetActivityAsync(r.Id, cancellationToken);
        if (activity is null)
        {
            return CrmErrors.NotFound;
        }

        var now = clock.UtcNow;
        var done = activity.Complete(r.Outcome, now);
        if (done.IsFailure)
        {
            return done.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return CrmMapping.ToDto(activity, now);
    }
}
