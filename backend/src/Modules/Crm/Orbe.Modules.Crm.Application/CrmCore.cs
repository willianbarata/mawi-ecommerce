using Orbe.Application.Abstractions;
using Orbe.Application.Messaging;
using Orbe.Modules.Crm.Domain;
using Orbe.Modules.Customers.Contracts;
using Orbe.Modules.Notifications.Contracts;
using Orbe.Modules.Sales.Contracts;
using Orbe.Modules.Scheduling.Contracts;
using Orbe.Modules.ServiceOrders.Contracts;
using Orbe.Modules.Storefront.Contracts;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.Time;

namespace Orbe.Modules.Crm.Application;

// ============================================================
// Porta
// ============================================================

public interface ICrmRepository
{
    Task<CrmSettings?> GetSettingsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<CustomerMetric>> ListMetricsAsync(IReadOnlyCollection<Guid>? customerIds, CancellationToken cancellationToken);

    Task<IReadOnlyList<Pipeline>> ListPipelinesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<Deal>> SearchDealsAsync(Guid? pipelineId, DealStatus? status, Guid? customerId, string? text, int take, CancellationToken cancellationToken);

    Task<Deal?> GetDealAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Lead>> ListLeadsAsync(LeadStatus? status, int take, CancellationToken cancellationToken);

    Task<Lead?> GetLeadAsync(Guid id, CancellationToken cancellationToken);

    Task<int> CountRecentLeadsAsync(string? phone, string? email, DateTimeOffset since, CancellationToken cancellationToken);

    Task<IReadOnlyList<Activity>> ListActivitiesAsync(Guid? customerId, Guid? dealId, bool? open, DateTimeOffset? dueBefore, int take, CancellationToken cancellationToken);

    Task<Activity?> GetActivityAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Segment>> ListSegmentsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<Campaign>> ListCampaignsAsync(CancellationToken cancellationToken);

    Task<Campaign?> GetCampaignAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<CampaignRecipient>> ListRecipientsAsync(Guid? campaignId, Guid? customerId, CancellationToken cancellationToken);

    /// <summary>Clientes que receberam campanha desde a data (limite de frequência — RN-CRM-03).</summary>
    Task<IReadOnlyCollection<Guid>> ListMessagedSinceAsync(DateTimeOffset since, CancellationToken cancellationToken);

    Task<LoyaltyProgram?> GetLoyaltyProgramAsync(CancellationToken cancellationToken);

    Task<LoyaltyAccount?> GetAccountAsync(Guid customerId, CancellationToken cancellationToken);

    Task<LoyaltyAccount?> GetAccountByTokenAsync(string token, CancellationToken cancellationToken);

    Task<IReadOnlyList<LoyaltyEntry>> ListEntriesAsync(Guid? customerId, Guid? orderId, CancellationToken cancellationToken);

    /// <summary>Clientes com crédito vencido (candidatos ao vencimento).</summary>
    Task<IReadOnlyList<Guid>> ListCustomersWithExpiredCreditsAsync(DateTimeOffset now, CancellationToken cancellationToken);

    Task<IReadOnlyList<StampCard>> ListStampCardsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<StampEntry>> ListStampEntriesAsync(Guid? customerId, Guid? orderId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Survey>> ListSurveysAsync(DateTimeOffset? from, DateTimeOffset? to, Guid? customerId, Guid? orderId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Survey>> ListDueSurveysAsync(DateTimeOffset now, int take, CancellationToken cancellationToken);

    Task<Survey?> GetSurveyByTokenAsync(string token, CancellationToken cancellationToken);

    void Add<T>(T entity)
        where T : class;

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

// ============================================================
// DTOs
// ============================================================

public sealed record CustomerIndicatorsDto(int Orders, decimal Total, decimal AvgTicket, DateTimeOffset? FirstAt, DateTimeOffset? LastAt, double AvgIntervalDays, int? DaysSinceLast, string? Class);

public sealed record TimelineEntryDto(DateTimeOffset At, string Kind, string Title, string? Detail, decimal? Amount, Guid? RefId);

public sealed record LoyaltySummaryDto(string Type, decimal Balance, decimal MoneyValue, string Token);

public sealed record StampProgressDto(Guid CardId, string Name, int Stamps, int Required, string Reward, int RewardsAvailable);

public sealed record ActivityDto(Guid Id, string Type, string Title, string? Notes, DateTimeOffset? DueAt, Guid? OwnerUserId, Guid? CustomerId, string? CustomerName, Guid? DealId, Guid? ServiceOrderId,
    DateTimeOffset? DoneAt, string? Outcome, bool Overdue, DateTimeOffset RegisteredAt);

public sealed record DealItemDto(Guid ItemId, string Name, decimal Quantity, decimal UnitPrice);

public sealed record DealDto(Guid Id, Guid PipelineId, Guid StageId, string StageName, string Title, Guid? CustomerId, string CustomerName, decimal Value, Guid? OwnerUserId, string? Source,
    DateOnly? ExpectedCloseDate, string? Notes, string Status, string? LostReason, DateTimeOffset StageEnteredAt, DateTimeOffset? ClosedAt, bool OverSla, string? GeneratedType, Guid? GeneratedId,
    long? GeneratedNumber, IReadOnlyList<DealItemDto> Items, IReadOnlyList<DealEvent> History);

public sealed record Customer360Dto(Guid CustomerId, string Name, string? Phone, string? Email, CustomerIndicatorsDto Indicators, LoyaltySummaryDto? Loyalty, IReadOnlyList<StampProgressDto> Stamps,
    int? LastNps, IReadOnlyList<DealDto> OpenDeals, IReadOnlyList<ActivityDto> OpenActivities, IReadOnlyList<TimelineEntryDto> Timeline);

public sealed record BirthdayDto(Guid CustomerId, string Name, string? Phone, DateOnly BirthDate, bool Today);

public sealed record SuggestedReturnDto(Guid CustomerId, string Name, string? Phone, string ItemName, DateTimeOffset LastAt, DateOnly DueDate);

public sealed record RiskDto(Guid CustomerId, string Name, string? Phone, decimal Total, int Orders, DateTimeOffset LastAt, int DaysSinceLast);

public sealed record TodayDto(IReadOnlyList<ActivityDto> Tasks, IReadOnlyList<BirthdayDto> Birthdays, IReadOnlyList<SuggestedReturnDto> Returns, IReadOnlyList<RiskDto> AtRisk, IReadOnlyList<DealDto> StaleDeals);

public sealed record CrmSettingsDto(int MarketingIntervalDays, int QuietStartHour, int QuietEndHour, bool SurveyEnabled, int SurveyDelayHours, int SurveyCooldownDays, int AttributionDays, IReadOnlyList<ReturnRule> ReturnRules);

internal static class CrmTime
{
    public static readonly TimeSpan Offset = TimeSpan.FromHours(-3);

    public static DateTimeOffset Local(DateTimeOffset utc) => utc.ToOffset(Offset);

    public static DateOnly Today(DateTimeOffset utc) => DateOnly.FromDateTime(Local(utc).DateTime);

    public static DateTimeOffset EndOfLocalDay(DateTimeOffset utc) => new DateTimeOffset(Today(utc).ToDateTime(new TimeOnly(23, 59, 59)), Offset).ToUniversalTime();

    public static string Recipient(string phone) => phone.Length <= 11 ? "+55" + phone : "+" + phone;

    public static string FirstName(string name) => name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? name;
}

internal static class CrmMapping
{
    public static ActivityDto ToDto(Activity a, DateTimeOffset now) =>
        new(a.Id, a.Type.ToString(), a.Title, a.Notes, a.DueAt, a.OwnerUserId, a.CustomerId, a.CustomerName, a.DealId, a.ServiceOrderId, a.DoneAt, a.Outcome, a.Overdue(now), a.RegisteredAt);

    public static DealDto ToDto(Deal d, Pipeline? pipeline, DateTimeOffset now) =>
        new(d.Id, d.PipelineId, d.StageId, pipeline?.Stage(d.StageId)?.Name ?? string.Empty, d.Title, d.CustomerId, d.CustomerName, d.Value, d.OwnerUserId, d.Source, d.ExpectedCloseDate, d.Notes,
            d.Status.ToString(), d.LostReason, d.StageEnteredAt, d.ClosedAt, pipeline is not null && d.OverSla(pipeline, now), d.GeneratedType, d.GeneratedId, d.GeneratedNumber,
            d.Items.Select(i => new DealItemDto(i.ItemId, i.Name, i.Quantity, i.UnitPrice)).ToList(), d.History);

    public static CrmSettingsDto ToDto(CrmSettings s) =>
        new(s.MarketingIntervalDays, s.QuietStartHour, s.QuietEndHour, s.SurveyEnabled, s.SurveyDelayHours, s.SurveyCooldownDays, s.AttributionDays, s.ReturnRules);

    public static CustomerIndicatorsDto ToIndicators(CustomerMetric? m, DateTimeOffset now) =>
        m is null || m.Orders == 0
            ? new CustomerIndicatorsDto(0, 0, 0, null, null, 0, null, null)
            : new CustomerIndicatorsDto(m.Orders, m.Total, m.AvgTicket, m.FirstAt, m.LastAt, m.AvgIntervalDays, (int)Math.Floor((now - m.LastAt).TotalDays), m.Class.ToString());
}

// ============================================================
// Serviços de apoio
// ============================================================

/// <summary>
/// Configurações, funil e programa de fidelidade padrão criados na primeira leitura. Guarda o que criou na
/// requisição: chamado de novo antes de salvar (ex.: envio de campanha), não cria um segundo registro.
/// </summary>
internal sealed class CrmDefaults(ICrmRepository repository, ITenantContext tenant)
{
    private CrmSettings? _settings;
    private IReadOnlyList<Pipeline>? _pipelines;
    private LoyaltyProgram? _loyalty;

    public async Task<CrmSettings> SettingsAsync(CancellationToken cancellationToken)
    {
        if (_settings is not null)
        {
            return _settings;
        }

        var s = await repository.GetSettingsAsync(cancellationToken);
        if (s is null)
        {
            s = CrmSettings.CreateDefault(tenant.RequireTenantId());
            repository.Add(s);
        }

        return _settings = s;
    }

    public async Task<IReadOnlyList<Pipeline>> PipelinesAsync(CancellationToken cancellationToken)
    {
        if (_pipelines is not null)
        {
            return _pipelines;
        }

        var list = await repository.ListPipelinesAsync(cancellationToken);
        if (list.Count > 0)
        {
            return _pipelines = list;
        }

        var p = Pipeline.CreateDefault(tenant.RequireTenantId());
        repository.Add(p);
        return _pipelines = [p];
    }

    public async Task<LoyaltyProgram> LoyaltyAsync(CancellationToken cancellationToken)
    {
        if (_loyalty is not null)
        {
            return _loyalty;
        }

        var p = await repository.GetLoyaltyProgramAsync(cancellationToken);
        if (p is null)
        {
            p = LoyaltyProgram.CreateDefault(tenant.RequireTenantId());
            repository.Add(p);
        }

        return _loyalty = p;
    }
}

/// <summary>Indicadores e RFM (RN-CRM-02) a partir das compras pagas do núcleo de vendas.</summary>
internal sealed class CustomerMetrics(ICrmRepository repository, ISalesCrmService sales, ITenantContext tenant, IClock clock)
{
    /// <summary>Recalcula (todos, ou os informados) e grava; devolve quantos clientes têm indicador.</summary>
    public async Task<int> RefreshAsync(IReadOnlyCollection<Guid>? customerIds, CancellationToken cancellationToken)
    {
        var stats = await sales.GetCustomerStatsAsync(customerIds, cancellationToken);
        var existing = await repository.ListMetricsAsync(null, cancellationToken);
        var totals = customerIds is null
            ? stats.Select(s => s.Total).ToList()
            : existing.Where(m => !customerIds.Contains(m.CustomerId)).Select(m => m.Total).Concat(stats.Select(s => s.Total)).ToList();
        var threshold = RfmClassifier.ChampionThreshold(totals);
        var now = clock.UtcNow;
        var byCustomer = existing.ToDictionary(m => m.CustomerId);
        foreach (var s in stats)
        {
            if (!byCustomer.TryGetValue(s.CustomerId, out var metric))
            {
                metric = CustomerMetric.Create(tenant.RequireTenantId(), s.CustomerId);
                repository.Add(metric);
                byCustomer[s.CustomerId] = metric;
            }

            metric.Update(s.Orders, s.Total, s.FirstAt, s.LastAt, now, threshold);
        }

        // Recência muda todo dia: no recálculo geral, quem não comprou de novo também é reclassificado.
        if (customerIds is null)
        {
            foreach (var m in existing.Where(m => stats.All(s => s.CustomerId != m.CustomerId) && m.Orders > 0))
            {
                m.Update(m.Orders, m.Total, m.FirstAt, m.LastAt, now, threshold);
            }
        }

        await repository.SaveChangesAsync(cancellationToken);
        return byCustomer.Count;
    }
}

/// <summary>Monta candidatos de segmento: cadastro do cliente + indicadores.</summary>
internal sealed class SegmentAudience(ICrmRepository repository, ICustomerQueries customers)
{
    public async Task<IReadOnlyList<SegmentCandidate>> CandidatesAsync(CancellationToken cancellationToken)
    {
        var directory = await customers.ListDirectoryAsync(null, cancellationToken);
        var metrics = (await repository.ListMetricsAsync(null, cancellationToken)).ToDictionary(m => m.CustomerId);
        return directory.Select(c =>
        {
            metrics.TryGetValue(c.Id, out var m);
            return new SegmentCandidate(c.Id, c.Name, c.Phone, c.Email, c.BirthDate, c.Tags, c.Consents, m?.Orders ?? 0, m?.Total ?? 0, m?.AvgTicket ?? 0, m is { Orders: > 0 } ? m.LastAt : null,
                m is { Orders: > 0 } ? m.Class : null);
        }).ToList();
    }
}

/// <summary>Mensagens ao cliente pela fila de notificações (provedor simulado).</summary>
internal sealed class CrmMessenger(INotificationsService notifications, IStorefrontLinks links)
{
    public Task<string?> BaseUrlAsync(CancellationToken cancellationToken) => links.GetPublicBaseUrlAsync(cancellationToken);

    public async Task<bool> SendAsync(string channel, string? phone, string? email, string? subject, string body, string reference, Guid referenceId, CancellationToken cancellationToken)
    {
        var to = channel == "Email" ? email : phone is { Length: >= 10 } p ? CrmTime.Recipient(p) : null;
        if (string.IsNullOrWhiteSpace(to))
        {
            return false;
        }

        return (await notifications.EnqueueAsync(new SendNotificationRequest(channel, to, subject, body, reference, referenceId), cancellationToken)).IsSuccess;
    }
}

// ============================================================
// Indicadores e ficha 360 (F11-BE-01, F11-FE-01, RN-CRM-01)
// ============================================================

/// <summary>Job/painel: recalcula indicadores e RFM de todos os clientes.</summary>
public sealed record RefreshCustomerMetricsCommand : ICommand<int>;

internal sealed class RefreshCustomerMetricsHandler(CustomerMetrics metrics) : ICommandHandler<RefreshCustomerMetricsCommand, int>
{
    public async Task<Result<int>> Handle(RefreshCustomerMetricsCommand r, CancellationToken cancellationToken) => await metrics.RefreshAsync(null, cancellationToken);
}

public sealed record GetCustomer360Query(Guid CustomerId) : IQuery<Customer360Dto>;

internal sealed class GetCustomer360Handler(
    ICrmRepository repository, CustomerMetrics metrics, ICustomerQueries customers, ISalesCrmService sales, ISchedulingQueries scheduling, IServiceOrdersApi serviceOrders, CrmDefaults defaults, IClock clock)
    : IQueryHandler<GetCustomer360Query, Customer360Dto>
{
    public async Task<Result<Customer360Dto>> Handle(GetCustomer360Query r, CancellationToken cancellationToken)
    {
        var customer = await customers.GetAsync(r.CustomerId, cancellationToken);
        if (customer is null)
        {
            return CrmErrors.NotFound;
        }

        var now = clock.UtcNow;
        await metrics.RefreshAsync([customer.Id], cancellationToken);
        var metric = (await repository.ListMetricsAsync([customer.Id], cancellationToken)).FirstOrDefault();
        var purchases = await sales.GetPurchasesAsync([customer.Id], null, 50, cancellationToken);
        var appointments = await scheduling.ListByCustomerAsync(customer.Id, customer.Phone, cancellationToken);
        var orders = await serviceOrders.ListByCustomerAsync(customer.Id, cancellationToken);
        var activities = await repository.ListActivitiesAsync(customer.Id, null, null, null, 100, cancellationToken);
        var pipelines = await defaults.PipelinesAsync(cancellationToken);
        var deals = await repository.SearchDealsAsync(null, null, customer.Id, null, 50, cancellationToken);
        var surveys = await repository.ListSurveysAsync(null, null, customer.Id, null, cancellationToken);
        var entries = await repository.ListEntriesAsync(customer.Id, null, cancellationToken);
        var messages = await repository.ListRecipientsAsync(null, customer.Id, cancellationToken);
        var campaigns = (await repository.ListCampaignsAsync(cancellationToken)).ToDictionary(c => c.Id);

        var timeline = new List<TimelineEntryDto>();
        timeline.AddRange(purchases.Select(p => new TimelineEntryDto(p.At, "Purchase", p.Number is { } n ? $"Pedido {n}" : "Pedido", string.Join(", ", p.Lines.Take(3).Select(l => l.Name)), p.Total, p.OrderId)));
        timeline.AddRange(appointments.Select(a => new TimelineEntryDto(a.StartAt, "Appointment", a.ServiceName, AppointmentStatusText(a.Status), a.Price, a.Id)));
        timeline.AddRange(orders.Select(o => new TimelineEntryDto(o.OpenedAt, "ServiceOrder", $"OS {o.Number}", o.AssetLabel ?? o.Report, o.Total, o.Id)));
        timeline.AddRange(activities.Select(a => new TimelineEntryDto(a.DoneAt ?? a.DueAt ?? a.RegisteredAt, "Activity", a.Title, a.Outcome ?? a.Notes, null, a.Id)));
        timeline.AddRange(deals.Select(d => new TimelineEntryDto(d.ClosedAt ?? d.StageEnteredAt, "Deal", d.Title,
            d.Status switch { DealStatus.Won => "Ganho", DealStatus.Lost => $"Perdido: {d.LostReason}", _ => pipelines.FirstOrDefault(p => p.Id == d.PipelineId)?.Stage(d.StageId)?.Name ?? "Em aberto" }, d.Value, d.Id)));
        timeline.AddRange(surveys.Where(s => s.AnsweredAt is not null).Select(s => new TimelineEntryDto(s.AnsweredAt!.Value, "Survey", $"NPS {s.Score}", s.Comment, null, s.Id)));
        timeline.AddRange(entries.Select(e => new TimelineEntryDto(e.At, "Loyalty", e.Description, e.Kind.ToString(), e.Amount, e.OrderId)));
        timeline.AddRange(messages.Where(m => m.Status == RecipientStatus.Sent).Select(m => new TimelineEntryDto(m.At, "Campaign", campaigns.TryGetValue(m.CampaignId, out var c) ? c.Name : "Campanha", null, null, m.CampaignId)));

        LoyaltySummaryDto? loyalty = null;
        var program = await repository.GetLoyaltyProgramAsync(cancellationToken);
        var account = await repository.GetAccountAsync(customer.Id, cancellationToken);
        if (program is { Active: true } || entries.Count > 0)
        {
            var balance = entries.Sum(e => e.Amount);
            loyalty = new LoyaltySummaryDto((program?.Type ?? LoyaltyType.Cashback).ToString(), balance, program?.MoneyValue(balance) ?? balance, account?.Token ?? string.Empty);
        }

        var stamps = StampProgress(await repository.ListStampCardsAsync(cancellationToken), await repository.ListStampEntriesAsync(customer.Id, null, cancellationToken));
        var byId = pipelines.ToDictionary(p => p.Id);
        await repository.SaveChangesAsync(cancellationToken);
        return new Customer360Dto(customer.Id, customer.Name, customer.Phone, customer.Email, CrmMapping.ToIndicators(metric, now), loyalty, stamps,
            surveys.Where(s => s.Score is not null).OrderByDescending(s => s.AnsweredAt).FirstOrDefault()?.Score,
            deals.Where(d => d.Status == DealStatus.Open).Select(d => CrmMapping.ToDto(d, byId.GetValueOrDefault(d.PipelineId), now)).ToList(),
            activities.Where(a => !a.Done).OrderBy(a => a.DueAt ?? DateTimeOffset.MaxValue).Select(a => CrmMapping.ToDto(a, now)).ToList(),
            timeline.OrderByDescending(t => t.At).Take(200).ToList());
    }

    private static string AppointmentStatusText(string status) => status switch
    {
        "Pending" => "Aguardando sinal",
        "Scheduled" => "Agendado",
        "Confirmed" => "Confirmado",
        "CheckedIn" => "Em atendimento",
        "Completed" => "Concluído",
        "Canceled" => "Cancelado",
        "NoShow" => "Faltou",
        "Expired" => "Expirado",
        _ => status,
    };

    internal static IReadOnlyList<StampProgressDto> StampProgress(IReadOnlyList<StampCard> cards, IReadOnlyList<StampEntry> entries) =>
        cards.Select(c =>
        {
            var total = entries.Where(e => e.CardId == c.Id).Sum(e => e.Stamps);
            return new StampProgressDto(c.Id, c.Name, total % c.Required, c.Required, c.Reward, total / c.Required);
        }).Where(s => s.Stamps > 0 || s.RewardsAvailable > 0).ToList();
}

// ============================================================
// Hoje (F11-BE-03, F11-FE-03, RN-CRM-05/07)
// ============================================================

public sealed record GetCrmTodayQuery : IQuery<TodayDto>;

internal sealed class GetCrmTodayHandler(ICrmRepository repository, CrmDefaults defaults, ICustomerQueries customers, ISalesCrmService sales, IClock clock) : IQueryHandler<GetCrmTodayQuery, TodayDto>
{
    public async Task<Result<TodayDto>> Handle(GetCrmTodayQuery r, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var today = CrmTime.Today(now);
        var settings = await defaults.SettingsAsync(cancellationToken);
        var pipelines = await defaults.PipelinesAsync(cancellationToken);
        var tasks = (await repository.ListActivitiesAsync(null, null, true, CrmTime.EndOfLocalDay(now), 200, cancellationToken))
            .OrderBy(a => a.DueAt).Select(a => CrmMapping.ToDto(a, now)).ToList();

        var directory = await customers.ListDirectoryAsync(null, cancellationToken);
        var names = directory.ToDictionary(c => c.Id);
        var birthdays = directory.Where(c => c.BirthDate is not null)
            .Select(c => (c, next: NextBirthday(c.BirthDate!.Value, today)))
            .Where(x => x.next.DayNumber - today.DayNumber is >= 0 and <= 6)
            .OrderBy(x => x.next).Select(x => new BirthdayDto(x.c.Id, x.c.Name, x.c.Phone, x.c.BirthDate!.Value, x.next == today)).Take(50).ToList();

        // RN-CRM-05: última compra do item + dias do retorno, na janela de uma semana para trás ou para frente.
        var returns = new List<SuggestedReturnDto>();
        if (settings.ReturnRules.Count > 0)
        {
            var since = now.AddDays(-settings.ReturnRules.Max(x => x.Days) - 8);
            var purchases = await sales.GetPurchasesAsync(null, since, 20_000, cancellationToken);
            foreach (var rule in settings.ReturnRules)
            {
                var last = purchases.Where(p => p.Lines.Any(l => l.ItemId == rule.ItemId)).GroupBy(p => p.CustomerId).Select(g => (Customer: g.Key, At: g.Max(p => p.At)));
                foreach (var (customer, at) in last)
                {
                    var due = DateOnly.FromDateTime(CrmTime.Local(at).DateTime).AddDays(rule.Days);
                    if (Math.Abs(due.DayNumber - today.DayNumber) <= 7 && names.TryGetValue(customer, out var c))
                    {
                        returns.Add(new SuggestedReturnDto(customer, c.Name, c.Phone, rule.ItemName, at, due));
                    }
                }
            }
        }

        var atRisk = (await repository.ListMetricsAsync(null, cancellationToken)).Where(m => m.Class == RfmClass.AtRisk && names.ContainsKey(m.CustomerId))
            .OrderByDescending(m => m.Total).Take(15)
            .Select(m => new RiskDto(m.CustomerId, names[m.CustomerId].Name, names[m.CustomerId].Phone, m.Total, m.Orders, m.LastAt, (int)(now - m.LastAt).TotalDays)).ToList();

        var byId = pipelines.ToDictionary(p => p.Id);
        var stale = (await repository.SearchDealsAsync(null, DealStatus.Open, null, null, 500, cancellationToken))
            .Where(d => byId.TryGetValue(d.PipelineId, out var p) && d.OverSla(p, now)).Take(30).Select(d => CrmMapping.ToDto(d, byId[d.PipelineId], now)).ToList();
        await repository.SaveChangesAsync(cancellationToken);
        return new TodayDto(tasks, birthdays, returns.OrderBy(x => x.DueDate).Take(50).ToList(), atRisk, stale);
    }

    private static DateOnly NextBirthday(DateOnly birth, DateOnly today)
    {
        var day = Math.Min(birth.Day, DateTime.DaysInMonth(today.Year, birth.Month));
        var thisYear = new DateOnly(today.Year, birth.Month, day);
        return thisYear >= today ? thisYear : new DateOnly(today.Year + 1, birth.Month, Math.Min(birth.Day, DateTime.DaysInMonth(today.Year + 1, birth.Month)));
    }
}

// ============================================================
// Configurações
// ============================================================

public sealed record GetCrmSettingsQuery : IQuery<CrmSettingsDto>;

internal sealed class GetCrmSettingsHandler(CrmDefaults defaults, ICrmRepository repository) : IQueryHandler<GetCrmSettingsQuery, CrmSettingsDto>
{
    public async Task<Result<CrmSettingsDto>> Handle(GetCrmSettingsQuery r, CancellationToken cancellationToken)
    {
        var s = await defaults.SettingsAsync(cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        return CrmMapping.ToDto(s);
    }
}

public sealed record UpdateCrmSettingsCommand(int MarketingIntervalDays, int QuietStartHour, int QuietEndHour, bool SurveyEnabled, int SurveyDelayHours, int SurveyCooldownDays, int AttributionDays,
    IReadOnlyList<ReturnRule>? ReturnRules) : ICommand<CrmSettingsDto>;

internal sealed class UpdateCrmSettingsHandler(CrmDefaults defaults, ICrmRepository repository) : ICommandHandler<UpdateCrmSettingsCommand, CrmSettingsDto>
{
    public async Task<Result<CrmSettingsDto>> Handle(UpdateCrmSettingsCommand r, CancellationToken cancellationToken)
    {
        var s = await defaults.SettingsAsync(cancellationToken);
        var updated = s.Update(r.MarketingIntervalDays, r.QuietStartHour, r.QuietEndHour, r.SurveyEnabled, r.SurveyDelayHours, r.SurveyCooldownDays, r.AttributionDays, r.ReturnRules ?? []);
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return CrmMapping.ToDto(s);
    }
}
