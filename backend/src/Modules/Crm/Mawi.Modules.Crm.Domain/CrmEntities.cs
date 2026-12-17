using System.Security.Cryptography;
using Mawi.SharedKernel.Domain;
using Mawi.SharedKernel.Results;

namespace Mawi.Modules.Crm.Domain;

// ============================================================
// Indicadores e RFM (RN-CRM-02, CA-CRM-01)
// ============================================================

/// <summary>Classificação automática do cliente pelo comportamento de compra.</summary>
public enum RfmClass
{
    New = 0,
    Champion = 1,
    Loyal = 2,
    AtRisk = 3,
    Lost = 4,
}

/// <summary>
/// RFM interpretável: a recência é comparada ao ciclo do próprio cliente (intervalo médio entre compras).
/// Até 2 ciclos sem comprar está ativo; acima de 2 ciclos está "Em risco"; a partir de 4 ciclos (ou 1 ano) está "Perdido".
/// Ativos com 5+ compras e gasto no topo da base são "Campeões"; com 3+ compras, "Fiéis"; os demais, "Novos".
/// </summary>
public static class RfmClassifier
{
    public static double AverageIntervalDays(int orders, DateTimeOffset firstAt, DateTimeOffset lastAt) =>
        orders < 2 ? 0 : Math.Round((lastAt - firstAt).TotalDays / (orders - 1), 1);

    public static RfmClass Classify(int orders, DateTimeOffset firstAt, DateTimeOffset lastAt, decimal total, DateTimeOffset now, decimal championThreshold)
    {
        var recency = (now - lastAt).TotalDays;
        if (orders <= 1)
        {
            return recency <= 60 ? RfmClass.New : recency <= 180 ? RfmClass.AtRisk : RfmClass.Lost;
        }

        var cycle = Math.Max(AverageIntervalDays(orders, firstAt, lastAt), 7);
        var ratio = recency / cycle;
        if (ratio >= 4 || recency > 365)
        {
            return RfmClass.Lost;
        }

        if (ratio > 2)
        {
            return RfmClass.AtRisk;
        }

        if (orders >= 5 && total >= championThreshold)
        {
            return RfmClass.Champion;
        }

        return orders >= 3 ? RfmClass.Loyal : RfmClass.New;
    }

    /// <summary>Limite de gasto dos 20% que mais compram (base dos Campeões).</summary>
    public static decimal ChampionThreshold(IReadOnlyCollection<decimal> totals)
    {
        if (totals.Count == 0)
        {
            return decimal.MaxValue;
        }

        var sorted = totals.OrderByDescending(t => t).ToList();
        return sorted[Math.Max(0, (int)Math.Ceiling(sorted.Count * 0.2) - 1)];
    }
}

/// <summary>Indicadores calculados por cliente (atualizados pelo job e a cada compra paga).</summary>
public sealed class CustomerMetric : AggregateRoot<Guid>
{
    private CustomerMetric()
    {
    }

    private CustomerMetric(Guid tenantId, Guid customerId)
        : base(Ids.New(), tenantId) => CustomerId = customerId;

    public Guid CustomerId { get; private set; }

    public int Orders { get; private set; }

    public decimal Total { get; private set; }

    public decimal AvgTicket { get; private set; }

    public DateTimeOffset FirstAt { get; private set; }

    public DateTimeOffset LastAt { get; private set; }

    public double AvgIntervalDays { get; private set; }

    public RfmClass Class { get; private set; }

    public DateTimeOffset UpdatedOn { get; private set; }

    public static CustomerMetric Create(Guid tenantId, Guid customerId) => new(tenantId, customerId);

    public void Update(int orders, decimal total, DateTimeOffset firstAt, DateTimeOffset lastAt, DateTimeOffset now, decimal championThreshold)
    {
        Orders = orders;
        Total = decimal.Round(total, 2);
        AvgTicket = orders == 0 ? 0 : decimal.Round(total / orders, 2);
        FirstAt = firstAt;
        LastAt = lastAt;
        AvgIntervalDays = RfmClassifier.AverageIntervalDays(orders, firstAt, lastAt);
        Class = RfmClassifier.Classify(orders, firstAt, lastAt, total, now, championThreshold);
        UpdatedOn = now;
    }
}

// ============================================================
// Configurações (RN-CRM-03 e RN-CRM-05)
// ============================================================

/// <summary>Retorno sugerido (RN-CRM-05): quem comprou o item volta em X dias (sobrancelha 20, revisão 180, vacina 365).</summary>
public sealed record ReturnRule(Guid ItemId, string ItemName, int Days);

public sealed class CrmSettings : AggregateRoot<Guid>
{
    private List<ReturnRule> _returnRules = [];

    private CrmSettings()
    {
    }

    private CrmSettings(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    /// <summary>Intervalo mínimo entre mensagens de marketing para o mesmo cliente (RN-CRM-03).</summary>
    public int MarketingIntervalDays { get; private set; } = 3;

    /// <summary>Horário de silêncio (hora local): não envia campanhas entre o início e o fim.</summary>
    public int QuietStartHour { get; private set; } = 21;

    public int QuietEndHour { get; private set; } = 8;

    public bool SurveyEnabled { get; private set; } = true;

    /// <summary>Horas depois da compra/atendimento para enviar o NPS.</summary>
    public int SurveyDelayHours { get; private set; } = 24;

    /// <summary>Mínimo de dias entre duas pesquisas para o mesmo cliente.</summary>
    public int SurveyCooldownDays { get; private set; } = 30;

    /// <summary>Janela de atribuição de receita das campanhas.</summary>
    public int AttributionDays { get; private set; } = 7;

    public IReadOnlyList<ReturnRule> ReturnRules => _returnRules;

    public static CrmSettings CreateDefault(Guid tenantId) => new(tenantId);

    public Result Update(int marketingIntervalDays, int quietStart, int quietEnd, bool surveyEnabled, int surveyDelayHours, int surveyCooldownDays, int attributionDays, IReadOnlyList<ReturnRule> rules)
    {
        if (marketingIntervalDays is < 0 or > 60 || quietStart is < 0 or > 23 || quietEnd is < 0 or > 23 || surveyDelayHours is < 0 or > 720
            || surveyCooldownDays is < 0 or > 365 || attributionDays is < 1 or > 60 || rules.Count > 100 || rules.Any(r => r.Days is < 1 or > 1095 || r.ItemId == Guid.Empty))
        {
            return CrmErrors.InvalidSettings;
        }

        MarketingIntervalDays = marketingIntervalDays;
        QuietStartHour = quietStart;
        QuietEndHour = quietEnd;
        SurveyEnabled = surveyEnabled;
        SurveyDelayHours = surveyDelayHours;
        SurveyCooldownDays = surveyCooldownDays;
        AttributionDays = attributionDays;
        _returnRules = rules.DistinctBy(r => r.ItemId).ToList();
        return Result.Success();
    }

    /// <summary>Hora local dentro do silêncio (o intervalo pode virar a meia-noite: 21h → 8h).</summary>
    public bool IsQuiet(int localHour) =>
        QuietStartHour != QuietEndHour && (QuietStartHour < QuietEndHour ? localHour >= QuietStartHour && localHour < QuietEndHour : localHour >= QuietStartHour || localHour < QuietEndHour);
}

// ============================================================
// Funil de vendas (F11-BE-02, RN-CRM-06, CA-CRM-04)
// ============================================================

public sealed record PipelineStage(Guid Id, string Name, int Probability, int SlaDays);

public sealed class Pipeline : AggregateRoot<Guid>
{
    private List<PipelineStage> _stages = [];

    private List<string> _lossReasons = [];

    private Pipeline()
    {
    }

    private Pipeline(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public string Name { get; private set; } = string.Empty;

    public bool IsDefault { get; private set; }

    public IReadOnlyList<PipelineStage> Stages => _stages;

    public IReadOnlyList<string> LossReasons => _lossReasons;

    public static Result<Pipeline> Create(Guid tenantId, string name, IReadOnlyList<PipelineStage> stages, IReadOnlyList<string> lossReasons, bool isDefault)
    {
        var p = new Pipeline(tenantId) { IsDefault = isDefault };
        var r = p.Update(name, stages, lossReasons);
        return r.IsFailure ? r.Error : p;
    }

    public static Pipeline CreateDefault(Guid tenantId) => Create(tenantId, "Vendas",
        [new(Ids.New(), "Novo contato", 10, 2), new(Ids.New(), "Qualificado", 30, 5), new(Ids.New(), "Proposta enviada", 60, 7), new(Ids.New(), "Negociação", 80, 7)],
        ["Preço", "Prazo", "Escolheu concorrente", "Sem resposta", "Desistiu"], true).Value;

    public Result Update(string name, IReadOnlyList<PipelineStage> stages, IReadOnlyList<string> lossReasons)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 80 || stages.Count is < 1 or > 12
            || stages.Any(s => string.IsNullOrWhiteSpace(s.Name) || s.Name.Trim().Length > 60 || s.Probability is < 0 or > 100 || s.SlaDays is < 0 or > 365)
            || lossReasons.Count > 30)
        {
            return CrmErrors.InvalidPipeline;
        }

        Name = name.Trim();
        _stages = stages.Select(s => s with { Id = s.Id == Guid.Empty ? Ids.New() : s.Id, Name = s.Name.Trim() }).ToList();
        _lossReasons = lossReasons.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r.Trim()).Distinct().ToList();
        return Result.Success();
    }

    public PipelineStage? Stage(Guid id) => _stages.FirstOrDefault(s => s.Id == id);
}

public enum DealStatus
{
    Open = 0,
    Won = 1,
    Lost = 2,
}

public sealed record DealItem(Guid ItemId, string Name, decimal Quantity, decimal UnitPrice);

public sealed record DealEvent(DateTimeOffset At, string Text, Guid? UserId);

public sealed class Deal : AggregateRoot<Guid>
{
    private List<DealItem> _items = [];

    private List<DealEvent> _history = [];

    private Deal()
    {
    }

    private Deal(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public Guid PipelineId { get; private set; }

    public Guid StageId { get; private set; }

    public string Title { get; private set; } = string.Empty;

    public Guid? CustomerId { get; private set; }

    public string CustomerName { get; private set; } = string.Empty;

    public Guid? LeadId { get; private set; }

    public decimal Value { get; private set; }

    public Guid? OwnerUserId { get; private set; }

    public string? Source { get; private set; }

    public DateOnly? ExpectedCloseDate { get; private set; }

    public string? Notes { get; private set; }

    public DealStatus Status { get; private set; }

    public string? LostReason { get; private set; }

    public DateTimeOffset StageEnteredAt { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    /// <summary>Documento gerado ao ganhar: "ServiceOrder" ou "Quote" (RN-CRM-06).</summary>
    public string? GeneratedType { get; private set; }

    public Guid? GeneratedId { get; private set; }

    public long? GeneratedNumber { get; private set; }

    public IReadOnlyList<DealItem> Items => _items;

    public IReadOnlyList<DealEvent> History => _history;

    public static Result<Deal> Create(Guid tenantId, Pipeline pipeline, Guid? stageId, string title, Guid? customerId, string customerName, Guid? leadId, decimal value,
        Guid? ownerUserId, string? source, DateOnly? expectedClose, IReadOnlyList<DealItem> items, string? notes, DateTimeOffset now, Guid? userId)
    {
        var stage = stageId is { } sid ? pipeline.Stage(sid) : pipeline.Stages.FirstOrDefault();
        if (stage is null)
        {
            return CrmErrors.InvalidStage;
        }

        var deal = new Deal(tenantId) { PipelineId = pipeline.Id, StageId = stage.Id, StageEnteredAt = now, CustomerId = customerId, LeadId = leadId, Status = DealStatus.Open };
        var r = deal.Update(title, customerName, value, ownerUserId, source, expectedClose, items, notes);
        if (r.IsFailure)
        {
            return r.Error;
        }

        deal._history = [new DealEvent(now, $"Criado em {stage.Name}", userId)];
        return deal;
    }

    public Result Update(string title, string customerName, decimal value, Guid? ownerUserId, string? source, DateOnly? expectedClose, IReadOnlyList<DealItem> items, string? notes)
    {
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > 160 || string.IsNullOrWhiteSpace(customerName) || value < 0 || items.Count > 50
            || items.Any(i => i.Quantity <= 0 || i.UnitPrice < 0) || (notes ?? string.Empty).Length > 2000)
        {
            return CrmErrors.InvalidDeal;
        }

        Title = title.Trim();
        CustomerName = customerName.Trim()[..Math.Min(customerName.Trim().Length, 160)];
        _items = items.ToList();
        Value = items.Count > 0 && value == 0 ? decimal.Round(items.Sum(i => i.Quantity * i.UnitPrice), 2) : decimal.Round(value, 2);
        OwnerUserId = ownerUserId;
        Source = string.IsNullOrWhiteSpace(source) ? null : source.Trim()[..Math.Min(source.Trim().Length, 60)];
        ExpectedCloseDate = expectedClose;
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        return Result.Success();
    }

    public Result MoveTo(Pipeline pipeline, Guid stageId, DateTimeOffset now, Guid? userId)
    {
        var stage = pipeline.Stage(stageId);
        if (Status != DealStatus.Open || stage is null || pipeline.Id != PipelineId)
        {
            return CrmErrors.InvalidStage;
        }

        if (stageId != StageId)
        {
            StageId = stageId;
            StageEnteredAt = now;
            _history = [.. _history, new DealEvent(now, $"Movido para {stage.Name}", userId)];
        }

        return Result.Success();
    }

    public Result Win(DateTimeOffset now, Guid? userId)
    {
        if (Status != DealStatus.Open)
        {
            return CrmErrors.DealClosed;
        }

        Status = DealStatus.Won;
        ClosedAt = now;
        _history = [.. _history, new DealEvent(now, "Ganho", userId)];
        return Result.Success();
    }

    public Result Lose(string reason, DateTimeOffset now, Guid? userId)
    {
        if (Status != DealStatus.Open)
        {
            return CrmErrors.DealClosed;
        }

        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 200)
        {
            return CrmErrors.LossReasonRequired;
        }

        Status = DealStatus.Lost;
        LostReason = reason.Trim();
        ClosedAt = now;
        _history = [.. _history, new DealEvent(now, $"Perdido: {LostReason}", userId)];
        return Result.Success();
    }

    public void LinkCustomer(Guid customerId, string name)
    {
        CustomerId = customerId;
        CustomerName = name;
    }

    public void MarkGenerated(string type, Guid id, long number, DateTimeOffset now, Guid? userId)
    {
        GeneratedType = type;
        GeneratedId = id;
        GeneratedNumber = number;
        _history = [.. _history, new DealEvent(now, type == "ServiceOrder" ? $"OS {number} gerada" : $"Orçamento {number} gerado", userId)];
    }

    /// <summary>Etapa parada além do SLA.</summary>
    public bool OverSla(Pipeline pipeline, DateTimeOffset now) =>
        Status == DealStatus.Open && pipeline.Stage(StageId) is { SlaDays: > 0 } s && (now - StageEnteredAt).TotalDays > s.SlaDays;
}

// ============================================================
// Leads (F11-BE-02/08, RN-CRM-08)
// ============================================================

public enum LeadStatus
{
    New = 0,
    Converted = 1,
    Discarded = 2,
}

public sealed class Lead : AggregateRoot<Guid>
{
    private Lead()
    {
    }

    private Lead(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public string Name { get; private set; } = string.Empty;

    public string? Phone { get; private set; }

    public string? Email { get; private set; }

    public string? Company { get; private set; }

    public string Source { get; private set; } = "manual";

    public string? Message { get; private set; }

    public string? UtmSource { get; private set; }

    public string? UtmMedium { get; private set; }

    public string? UtmCampaign { get; private set; }

    public LeadStatus Status { get; private set; }

    public Guid? CustomerId { get; private set; }

    public Guid? DealId { get; private set; }

    public DateTimeOffset ReceivedAt { get; private set; }

    public DateTimeOffset? ConvertedAt { get; private set; }

    public static Result<Lead> Create(Guid tenantId, string name, string? phone, string? email, string? company, string? source, string? message, string? utmSource, string? utmMedium, string? utmCampaign, DateTimeOffset now)
    {
        var digits = new string((phone ?? string.Empty).Where(char.IsDigit).ToArray());
        var mail = string.IsNullOrWhiteSpace(email) ? null : email.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 120 || (digits.Length == 0 && mail is null) || (digits.Length > 0 && digits.Length is < 10 or > 13)
            || (mail is not null && (mail.Length > 160 || !mail.Contains('@'))) || (message ?? string.Empty).Length > 2000)
        {
            return CrmErrors.InvalidLead;
        }

        static string? Clip(string? v, int max) => string.IsNullOrWhiteSpace(v) ? null : v.Trim()[..Math.Min(v.Trim().Length, max)];
        return new Lead(tenantId)
        {
            Name = name.Trim(),
            Phone = digits.Length == 0 ? null : digits,
            Email = mail,
            Company = Clip(company, 120),
            Source = Clip(source, 40) ?? "manual",
            Message = Clip(message, 2000),
            UtmSource = Clip(utmSource, 80),
            UtmMedium = Clip(utmMedium, 80),
            UtmCampaign = Clip(utmCampaign, 120),
            Status = LeadStatus.New,
            ReceivedAt = now,
        };
    }

    public Result Convert(Guid customerId, Guid? dealId, DateTimeOffset now)
    {
        if (Status != LeadStatus.New)
        {
            return CrmErrors.LeadClosed;
        }

        Status = LeadStatus.Converted;
        CustomerId = customerId;
        DealId = dealId;
        ConvertedAt = now;
        return Result.Success();
    }

    public Result Discard()
    {
        if (Status != LeadStatus.New)
        {
            return CrmErrors.LeadClosed;
        }

        Status = LeadStatus.Discarded;
        return Result.Success();
    }
}

// ============================================================
// Atividades (F11-BE-03, RN-CRM-07)
// ============================================================

public enum ActivityType
{
    Task = 0,
    Call = 1,
    Meeting = 2,
    Visit = 3,
    WhatsApp = 4,
    Note = 5,
    Email = 6,
}

public sealed class Activity : AggregateRoot<Guid>
{
    private Activity()
    {
    }

    private Activity(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public ActivityType Type { get; private set; }

    public string Title { get; private set; } = string.Empty;

    public string? Notes { get; private set; }

    public DateTimeOffset? DueAt { get; private set; }

    public Guid? OwnerUserId { get; private set; }

    public Guid? CustomerId { get; private set; }

    public string? CustomerName { get; private set; }

    public Guid? DealId { get; private set; }

    public Guid? ServiceOrderId { get; private set; }

    public DateTimeOffset? DoneAt { get; private set; }

    public string? Outcome { get; private set; }

    public DateTimeOffset RegisteredAt { get; private set; }

    public bool Done => DoneAt is not null;

    public static Result<Activity> Create(Guid tenantId, ActivityType type, string title, string? notes, DateTimeOffset? dueAt, Guid? ownerUserId, Guid? customerId, string? customerName,
        Guid? dealId, Guid? serviceOrderId, DateTimeOffset now)
    {
        var a = new Activity(tenantId) { Type = type, RegisteredAt = now, CustomerId = customerId, CustomerName = customerName, DealId = dealId, ServiceOrderId = serviceOrderId };
        var r = a.Update(title, notes, dueAt, ownerUserId);
        if (r.IsFailure)
        {
            return r.Error;
        }

        if (type == ActivityType.Note)
        {
            a.DoneAt = now; // nota é registro, não tarefa
        }

        return a;
    }

    public Result Update(string title, string? notes, DateTimeOffset? dueAt, Guid? ownerUserId)
    {
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > 160 || (notes ?? string.Empty).Length > 4000)
        {
            return CrmErrors.InvalidActivity;
        }

        Title = title.Trim();
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        DueAt = dueAt;
        OwnerUserId = ownerUserId;
        return Result.Success();
    }

    public Result Complete(string? outcome, DateTimeOffset now)
    {
        if (Done)
        {
            return CrmErrors.ActivityDone;
        }

        DoneAt = now;
        Outcome = string.IsNullOrWhiteSpace(outcome) ? null : outcome.Trim()[..Math.Min(outcome.Trim().Length, 500)];
        return Result.Success();
    }

    /// <summary>RN-CRM-07: atividade com prazo vencido e não concluída.</summary>
    public bool Overdue(DateTimeOffset now) => !Done && DueAt is { } due && due < now;
}

// ============================================================
// Segmentos e campanhas (F11-BE-04/05, RN-CRM-03, CA-CRM-02)
// ============================================================

/// <summary>Cliente com os dados usados nos filtros (cadastro + indicadores).</summary>
public sealed record SegmentCandidate(Guid CustomerId, string Name, string? Phone, string? Email, DateOnly? BirthDate, IReadOnlyList<string> Tags, IReadOnlyList<string> Consents,
    int Orders, decimal Total, decimal AvgTicket, DateTimeOffset? LastAt, RfmClass? Class);

/// <summary>Filtro dinâmico salvo: todos os critérios informados precisam valer (E).</summary>
public sealed record SegmentFilter(
    int? MinOrders = null,
    int? MaxOrders = null,
    decimal? MinTotal = null,
    decimal? MinAvgTicket = null,
    int? InactiveDays = null,
    int? ActiveWithinDays = null,
    IReadOnlyList<string>? Classes = null,
    IReadOnlyList<string>? Tags = null,
    bool BirthdayThisMonth = false,
    string? Consent = null)
{
    public bool Matches(SegmentCandidate c, DateTimeOffset now, int localMonth)
    {
        var days = c.LastAt is { } last ? (now - last).TotalDays : double.MaxValue;
        return (MinOrders is null || c.Orders >= MinOrders)
            && (MaxOrders is null || c.Orders <= MaxOrders)
            && (MinTotal is null || c.Total >= MinTotal)
            && (MinAvgTicket is null || c.AvgTicket >= MinAvgTicket)
            && (InactiveDays is null || days >= InactiveDays)
            && (ActiveWithinDays is null || days <= ActiveWithinDays)
            && (Classes is not { Count: > 0 } || (c.Class is { } cls && Classes.Contains(cls.ToString(), StringComparer.OrdinalIgnoreCase)))
            && (Tags is not { Count: > 0 } || c.Tags.Any(t => Tags.Contains(t, StringComparer.OrdinalIgnoreCase)))
            && (!BirthdayThisMonth || c.BirthDate?.Month == localMonth)
            && (string.IsNullOrWhiteSpace(Consent) || c.Consents.Contains(Consent));
    }

    public bool Valid =>
        (MinOrders ?? 0) >= 0 && (MaxOrders ?? 0) >= 0 && (MinTotal ?? 0) >= 0 && (MinAvgTicket ?? 0) >= 0 && (InactiveDays ?? 0) >= 0 && (ActiveWithinDays ?? 0) >= 0
        && (Classes ?? []).All(c => Enum.TryParse<RfmClass>(c, true, out _)) && (Tags ?? []).Count <= 20;
}

public sealed class Segment : AggregateRoot<Guid>
{
    private Segment()
    {
    }

    private Segment(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public string Name { get; private set; } = string.Empty;

    public SegmentFilter Filter { get; private set; } = new();

    public static Result<Segment> Create(Guid tenantId, string name, SegmentFilter filter)
    {
        var s = new Segment(tenantId);
        var r = s.Update(name, filter);
        return r.IsFailure ? r.Error : s;
    }

    public Result Update(string name, SegmentFilter filter)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 80 || !filter.Valid)
        {
            return CrmErrors.InvalidSegment;
        }

        Name = name.Trim();
        Filter = filter;
        return Result.Success();
    }
}

public enum CampaignChannel
{
    WhatsApp = 0,
    Email = 1,
}

public enum CampaignStatus
{
    Draft = 0,
    Scheduled = 1,
    Sent = 2,
    Canceled = 3,
}

public sealed class Campaign : AggregateRoot<Guid>
{
    private Campaign()
    {
    }

    private Campaign(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public string Name { get; private set; } = string.Empty;

    public Guid SegmentId { get; private set; }

    public CampaignChannel Channel { get; private set; }

    /// <summary>Texto com {nome} e {cupom}.</summary>
    public string Message { get; private set; } = string.Empty;

    public string? CouponCode { get; private set; }

    public CampaignStatus Status { get; private set; }

    public DateTimeOffset? ScheduledAt { get; private set; }

    public DateTimeOffset? SentAt { get; private set; }

    public int Targeted { get; private set; }

    public int SentCount { get; private set; }

    public int ExcludedCount { get; private set; }

    public static Result<Campaign> Create(Guid tenantId, string name, Guid segmentId, CampaignChannel channel, string message, string? couponCode)
    {
        var c = new Campaign(tenantId) { Status = CampaignStatus.Draft };
        var r = c.Update(name, segmentId, channel, message, couponCode);
        return r.IsFailure ? r.Error : c;
    }

    public Result Update(string name, Guid segmentId, CampaignChannel channel, string message, string? couponCode)
    {
        if (Status is not (CampaignStatus.Draft or CampaignStatus.Scheduled))
        {
            return CrmErrors.CampaignLocked;
        }

        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 120 || string.IsNullOrWhiteSpace(message) || message.Trim().Length > 1000 || !Enum.IsDefined(channel)
            || (couponCode ?? string.Empty).Length > 40)
        {
            return CrmErrors.InvalidCampaign;
        }

        Name = name.Trim();
        SegmentId = segmentId;
        Channel = channel;
        Message = message.Trim();
        CouponCode = string.IsNullOrWhiteSpace(couponCode) ? null : couponCode.Trim().ToUpperInvariant();
        return Result.Success();
    }

    public Result Schedule(DateTimeOffset at)
    {
        if (Status is not (CampaignStatus.Draft or CampaignStatus.Scheduled))
        {
            return CrmErrors.CampaignLocked;
        }

        Status = CampaignStatus.Scheduled;
        ScheduledAt = at;
        return Result.Success();
    }

    public Result Cancel()
    {
        if (Status is not (CampaignStatus.Draft or CampaignStatus.Scheduled))
        {
            return CrmErrors.CampaignLocked;
        }

        Status = CampaignStatus.Canceled;
        return Result.Success();
    }

    public void MarkSent(int targeted, int sent, int excluded, DateTimeOffset now)
    {
        Status = CampaignStatus.Sent;
        SentAt = now;
        Targeted = targeted;
        SentCount = sent;
        ExcludedCount = excluded;
    }

    public string Render(string customerName) =>
        Message.Replace("{nome}", customerName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? customerName, StringComparison.OrdinalIgnoreCase)
            .Replace("{cupom}", CouponCode ?? string.Empty, StringComparison.OrdinalIgnoreCase);
}

public enum RecipientStatus
{
    Sent = 0,
    Excluded = 1,
}

/// <summary>Destinatário de campanha: enviado ou excluído com o motivo (CA-CRM-02); base do limite de frequência.</summary>
public sealed class CampaignRecipient : AggregateRoot<Guid>
{
    private CampaignRecipient()
    {
    }

    public CampaignRecipient(Guid tenantId, Guid campaignId, Guid customerId, string customerName, RecipientStatus status, string? reason, DateTimeOffset at)
        : base(Ids.New(), tenantId)
    {
        CampaignId = campaignId;
        CustomerId = customerId;
        CustomerName = customerName;
        Status = status;
        Reason = reason;
        At = at;
    }

    public Guid CampaignId { get; private set; }

    public Guid CustomerId { get; private set; }

    public string CustomerName { get; private set; } = string.Empty;

    public RecipientStatus Status { get; private set; }

    public string? Reason { get; private set; }

    public DateTimeOffset At { get; private set; }
}

// ============================================================
// Fidelidade (F11-BE-06, RN-CRM-04, CA-CRM-03)
// ============================================================

public enum LoyaltyType
{
    Cashback = 0,
    Points = 1,
}

public sealed class LoyaltyProgram : AggregateRoot<Guid>
{
    private List<Guid> _excludedItemIds = [];

    private LoyaltyProgram()
    {
    }

    private LoyaltyProgram(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public LoyaltyType Type { get; private set; }

    public bool Active { get; private set; }

    /// <summary>Cashback: % do valor pago.</summary>
    public decimal CashbackPercent { get; private set; } = 5;

    /// <summary>Pontos: pontos por R$ 1.</summary>
    public decimal PointsPerReal { get; private set; } = 1;

    /// <summary>Pontos: valor de cada ponto no resgate (R$).</summary>
    public decimal PointValue { get; private set; } = 0.05m;

    /// <summary>Validade do saldo ganho (0 = não expira).</summary>
    public int ExpirationDays { get; private set; } = 180;

    /// <summary>Resgate mínimo (na unidade do programa: R$ ou pontos).</summary>
    public decimal MinimumRedeem { get; private set; } = 10;

    public IReadOnlyList<Guid> ExcludedItemIds => _excludedItemIds;

    public static LoyaltyProgram CreateDefault(Guid tenantId) => new(tenantId);

    public Result Update(LoyaltyType type, bool active, decimal cashbackPercent, decimal pointsPerReal, decimal pointValue, int expirationDays, decimal minimumRedeem, IReadOnlyList<Guid> excluded)
    {
        if (!Enum.IsDefined(type) || cashbackPercent is < 0 or > 50 || pointsPerReal is < 0 or > 100 || pointValue is < 0 or > 100 || expirationDays is < 0 or > 1095 || minimumRedeem < 0 || excluded.Count > 500)
        {
            return CrmErrors.InvalidLoyalty;
        }

        Type = type;
        Active = active;
        CashbackPercent = decimal.Round(cashbackPercent, 2);
        PointsPerReal = decimal.Round(pointsPerReal, 2);
        PointValue = decimal.Round(pointValue, 4);
        ExpirationDays = expirationDays;
        MinimumRedeem = decimal.Round(minimumRedeem, 2);
        _excludedItemIds = excluded.Distinct().ToList();
        return Result.Success();
    }

    /// <summary>Quanto a compra gera (R$ de cashback ou pontos), sem os itens excluídos.</summary>
    public decimal EarnFor(decimal orderTotal, IEnumerable<(Guid ItemId, decimal Total)> lines)
    {
        var excluded = lines.Where(l => _excludedItemIds.Contains(l.ItemId)).Sum(l => l.Total);
        var eligible = Math.Max(0, orderTotal - excluded);
        return Type == LoyaltyType.Cashback ? decimal.Round(eligible * CashbackPercent / 100m, 2, MidpointRounding.ToZero) : Math.Floor(eligible * PointsPerReal);
    }

    /// <summary>Valor em R$ de um saldo (cashback já é R$; pontos × valor do ponto).</summary>
    public decimal MoneyValue(decimal balance) => Type == LoyaltyType.Cashback ? balance : decimal.Round(balance * PointValue, 2, MidpointRounding.ToZero);
}

/// <summary>Conta do cliente no programa com o link público de consulta de saldo.</summary>
public sealed class LoyaltyAccount : AggregateRoot<Guid>
{
    private LoyaltyAccount()
    {
    }

    private LoyaltyAccount(Guid tenantId, Guid customerId)
        : base(Ids.New(), tenantId)
    {
        CustomerId = customerId;
        Token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
    }

    public Guid CustomerId { get; private set; }

    public string Token { get; private set; } = string.Empty;

    public static LoyaltyAccount Create(Guid tenantId, Guid customerId) => new(tenantId, customerId);
}

public enum LoyaltyEntryKind
{
    Earn = 0,
    Reverse = 1,
    Redeem = 2,
    Expire = 3,
    Adjust = 4,
}

/// <summary>Lançamento do extrato (positivo = crédito; negativo = débito).</summary>
public sealed class LoyaltyEntry : AggregateRoot<Guid>
{
    private LoyaltyEntry()
    {
    }

    public LoyaltyEntry(Guid tenantId, Guid customerId, LoyaltyEntryKind kind, decimal amount, string description, DateTimeOffset at, Guid? orderId = null, Guid? referenceId = null, DateTimeOffset? expiresAt = null)
        : base(Ids.New(), tenantId)
    {
        CustomerId = customerId;
        Kind = kind;
        Amount = amount;
        Description = description[..Math.Min(description.Length, 200)];
        At = at;
        OrderId = orderId;
        ReferenceId = referenceId;
        ExpiresAt = expiresAt;
    }

    public Guid CustomerId { get; private set; }

    public LoyaltyEntryKind Kind { get; private set; }

    public decimal Amount { get; private set; }

    public string Description { get; private set; } = string.Empty;

    public DateTimeOffset At { get; private set; }

    public Guid? OrderId { get; private set; }

    /// <summary>Devolução (estorno) ou resgate que originou o lançamento.</summary>
    public Guid? ReferenceId { get; private set; }

    public DateTimeOffset? ExpiresAt { get; private set; }
}

public static class LoyaltyMath
{
    /// <summary>Estorno proporcional à devolução, limitado ao que ainda não foi estornado (RN-CRM-04).</summary>
    public static decimal Reversal(decimal earned, decimal alreadyReversed, decimal returnAmount, decimal orderTotal)
    {
        if (earned <= 0 || orderTotal <= 0)
        {
            return 0;
        }

        var proportional = returnAmount >= orderTotal ? earned : decimal.Round(earned * returnAmount / orderTotal, 2, MidpointRounding.AwayFromZero);
        return Math.Max(0, Math.Min(proportional, earned - alreadyReversed));
    }

    /// <summary>
    /// Vencimento: os débitos (resgates, estornos e vencimentos anteriores) consomem primeiro o saldo mais antigo; o que
    /// sobrar dos créditos já vencidos expira agora.
    /// </summary>
    public static decimal ToExpire(IEnumerable<LoyaltyEntry> entries, DateTimeOffset now)
    {
        var list = entries.ToList();
        var expiredCredits = list.Where(e => e.Amount > 0 && e.ExpiresAt is { } x && x <= now).Sum(e => e.Amount);
        var debits = -list.Where(e => e.Amount < 0).Sum(e => e.Amount);
        var balance = list.Sum(e => e.Amount);
        return Math.Max(0, Math.Min(balance, expiredCredits - debits));
    }
}

/// <summary>Cartão de selos digital ("10 cortes = 1 grátis").</summary>
public sealed class StampCard : AggregateRoot<Guid>
{
    private List<Guid> _itemIds = [];

    private StampCard()
    {
    }

    private StampCard(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public string Name { get; private set; } = string.Empty;

    public int Required { get; private set; }

    public string Reward { get; private set; } = string.Empty;

    public bool Active { get; private set; } = true;

    public IReadOnlyList<Guid> ItemIds => _itemIds;

    public static Result<StampCard> Create(Guid tenantId, string name, IReadOnlyList<Guid> itemIds, int required, string reward)
    {
        var c = new StampCard(tenantId);
        var r = c.Update(name, itemIds, required, reward, true);
        return r.IsFailure ? r.Error : c;
    }

    public Result Update(string name, IReadOnlyList<Guid> itemIds, int required, string reward, bool active)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 80 || itemIds.Count is < 1 or > 50 || required is < 2 or > 50 || string.IsNullOrWhiteSpace(reward) || reward.Trim().Length > 160)
        {
            return CrmErrors.InvalidStampCard;
        }

        Name = name.Trim();
        _itemIds = itemIds.Distinct().ToList();
        Required = required;
        Reward = reward.Trim();
        Active = active;
        return Result.Success();
    }

    /// <summary>Selos da compra: 1 por unidade dos itens do cartão.</summary>
    public int StampsFor(IEnumerable<(Guid ItemId, decimal Quantity)> lines) =>
        (int)Math.Floor(lines.Where(l => _itemIds.Contains(l.ItemId)).Sum(l => l.Quantity));
}

public sealed class StampEntry : AggregateRoot<Guid>
{
    private StampEntry()
    {
    }

    public StampEntry(Guid tenantId, Guid cardId, Guid customerId, int stamps, string description, DateTimeOffset at, Guid? orderId)
        : base(Ids.New(), tenantId)
    {
        CardId = cardId;
        CustomerId = customerId;
        Stamps = stamps;
        Description = description[..Math.Min(description.Length, 200)];
        At = at;
        OrderId = orderId;
    }

    public Guid CardId { get; private set; }

    public Guid CustomerId { get; private set; }

    public int Stamps { get; private set; }

    public string Description { get; private set; } = string.Empty;

    public DateTimeOffset At { get; private set; }

    public Guid? OrderId { get; private set; }
}

// ============================================================
// NPS (F11-BE-07)
// ============================================================

public sealed class Survey : AggregateRoot<Guid>
{
    private Survey()
    {
    }

    private Survey(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public Guid CustomerId { get; private set; }

    public string CustomerName { get; private set; } = string.Empty;

    public string? Phone { get; private set; }

    public Guid? OrderId { get; private set; }

    public string Channel { get; private set; } = string.Empty;

    public string Token { get; private set; } = string.Empty;

    public DateTimeOffset SendAt { get; private set; }

    public DateTimeOffset? SentAt { get; private set; }

    public int? Score { get; private set; }

    public string? Comment { get; private set; }

    public DateTimeOffset? AnsweredAt { get; private set; }

    public static Survey Create(Guid tenantId, Guid customerId, string customerName, string? phone, Guid? orderId, string channel, DateTimeOffset sendAt) =>
        new(tenantId)
        {
            CustomerId = customerId,
            CustomerName = customerName,
            Phone = phone,
            OrderId = orderId,
            Channel = channel[..Math.Min(channel.Length, 20)],
            SendAt = sendAt,
            Token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant(),
        };

    public void MarkSent(DateTimeOffset now) => SentAt = now;

    public Result Answer(int score, string? comment, DateTimeOffset now)
    {
        if (AnsweredAt is not null)
        {
            return CrmErrors.SurveyAnswered;
        }

        if (score is < 0 or > 10 || (comment ?? string.Empty).Length > 1000)
        {
            return CrmErrors.InvalidSurvey;
        }

        Score = score;
        Comment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim();
        AnsweredAt = now;
        return Result.Success();
    }

    /// <summary>Promotor (9–10), neutro (7–8) ou detrator (0–6).</summary>
    public static string Category(int score) => score >= 9 ? "Promoter" : score >= 7 ? "Passive" : "Detractor";
}

public static class CrmErrors
{
    public static readonly Error NotFound = Error.NotFound("crm.not_found", "Registro não encontrado.");
    public static readonly Error InvalidSettings = Error.Validation("crm.invalid_settings", "Confira os limites das configurações do CRM.");
    public static readonly Error InvalidPipeline = Error.Validation("crm.invalid_pipeline", "Funil com nome e de 1 a 12 etapas (probabilidade de 0 a 100%).");
    public static readonly Error InvalidStage = Error.Validation("crm.invalid_stage", "Etapa inválida para este funil.");
    public static readonly Error InvalidDeal = Error.Validation("crm.invalid_deal", "Negócio com título, cliente e valores válidos.");
    public static readonly Error DealClosed = Error.Conflict("crm.deal_closed", "Este negócio já foi encerrado.");
    public static readonly Error LossReasonRequired = Error.Validation("crm.loss_reason", "Informe o motivo da perda.");
    public static readonly Error InvalidLead = Error.Validation("crm.invalid_lead", "Informe o nome e um celular (com DDD) ou e-mail válido.");
    public static readonly Error LeadClosed = Error.Conflict("crm.lead_closed", "Este contato já foi convertido ou descartado.");
    public static readonly Error TooManyLeads = Error.Validation("crm.too_many_leads", "Recebemos seu contato. Em breve falaremos com você.");
    public static readonly Error InvalidActivity = Error.Validation("crm.invalid_activity", "Atividade com título (até 160 caracteres).");
    public static readonly Error ActivityDone = Error.Conflict("crm.activity_done", "Atividade já concluída.");
    public static readonly Error InvalidSegment = Error.Validation("crm.invalid_segment", "Segmento com nome e filtros válidos.");
    public static readonly Error InvalidCampaign = Error.Validation("crm.invalid_campaign", "Campanha com nome, segmento e mensagem (até 1.000 caracteres).");
    public static readonly Error CampaignLocked = Error.Conflict("crm.campaign_locked", "A campanha já foi enviada ou cancelada.");
    public static readonly Error InvalidLoyalty = Error.Validation("crm.invalid_loyalty", "Confira os valores do programa de fidelidade.");
    public static readonly Error LoyaltyInactive = Error.Validation("crm.loyalty_inactive", "O programa de fidelidade está desligado.");
    public static readonly Error RedeemTooLow = Error.Validation("crm.redeem_too_low", "Saldo insuficiente ou abaixo do resgate mínimo.");
    public static readonly Error InvalidStampCard = Error.Validation("crm.invalid_stamp_card", "Cartão com nome, itens, de 2 a 50 selos e a recompensa.");
    public static readonly Error NoReward = Error.Validation("crm.no_reward", "O cliente ainda não completou o cartão.");
    public static readonly Error InvalidSurvey = Error.Validation("crm.invalid_survey", "Nota de 0 a 10.");
    public static readonly Error SurveyAnswered = Error.Conflict("crm.survey_answered", "Esta pesquisa já foi respondida. Obrigado!");
}
