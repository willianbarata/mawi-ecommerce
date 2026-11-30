using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Orbe.Application;
using Orbe.Application.Abstractions;
using Orbe.Application.Messaging;
using Orbe.Infrastructure;
using Orbe.Infrastructure.Outbox;
using Orbe.Infrastructure.Persistence;
using Orbe.Modules.Crm.Application;
using Orbe.Modules.Crm.Contracts;
using Orbe.Modules.Crm.Domain;
using Orbe.Web.Auth;
using Orbe.Web.Http;
using Orbe.Web.Modules;

namespace Orbe.Modules.Crm.Infrastructure;

public sealed class CrmDbContext(DbContextOptions<CrmDbContext> options, IServiceProvider services) : ModuleDbContext(options, services)
{
    public override string Schema => CrmModuleInfo.Schema;

    public DbSet<CrmSettings> Settings => Set<CrmSettings>();

    public DbSet<CustomerMetric> Metrics => Set<CustomerMetric>();

    public DbSet<Pipeline> Pipelines => Set<Pipeline>();

    public DbSet<Deal> Deals => Set<Deal>();

    public DbSet<Lead> Leads => Set<Lead>();

    public DbSet<Activity> Activities => Set<Activity>();

    public DbSet<Segment> Segments => Set<Segment>();

    public DbSet<Campaign> Campaigns => Set<Campaign>();

    public DbSet<CampaignRecipient> Recipients => Set<CampaignRecipient>();

    public DbSet<LoyaltyProgram> LoyaltyPrograms => Set<LoyaltyProgram>();

    public DbSet<LoyaltyAccount> LoyaltyAccounts => Set<LoyaltyAccount>();

    public DbSet<LoyaltyEntry> LoyaltyEntries => Set<LoyaltyEntry>();

    public DbSet<StampCard> StampCards => Set<StampCard>();

    public DbSet<StampEntry> StampEntries => Set<StampEntry>();

    public DbSet<Survey> Surveys => Set<Survey>();

    protected override void BeforeConfigurations(ModelBuilder modelBuilder)
    {
        modelBuilder.Ignore<ReturnRule>();
        modelBuilder.Ignore<PipelineStage>();
        modelBuilder.Ignore<DealItem>();
        modelBuilder.Ignore<DealEvent>();
        modelBuilder.Ignore<SegmentFilter>();
    }
}

internal sealed class CrmConfigurations :
    IEntityTypeConfiguration<CrmSettings>, IEntityTypeConfiguration<CustomerMetric>, IEntityTypeConfiguration<Pipeline>, IEntityTypeConfiguration<Deal>, IEntityTypeConfiguration<Lead>,
    IEntityTypeConfiguration<Activity>, IEntityTypeConfiguration<Segment>, IEntityTypeConfiguration<Campaign>, IEntityTypeConfiguration<CampaignRecipient>, IEntityTypeConfiguration<LoyaltyProgram>,
    IEntityTypeConfiguration<LoyaltyAccount>, IEntityTypeConfiguration<LoyaltyEntry>, IEntityTypeConfiguration<StampCard>, IEntityTypeConfiguration<StampEntry>, IEntityTypeConfiguration<Survey>
{
    public void Configure(EntityTypeBuilder<CrmSettings> b)
    {
        b.ToTable("settings");
        b.HasKey(x => x.Id);
        b.Ignore(x => x.ReturnRules);
        b.Property<List<ReturnRule>>("_returnRules").HasColumnName("return_rules").HasJsonConversion();
        b.HasIndex(x => x.TenantId).IsUnique();
    }

    public void Configure(EntityTypeBuilder<CustomerMetric> b)
    {
        b.ToTable("customer_metrics");
        b.HasKey(x => x.Id);
        b.Property(x => x.Total).HasPrecision(18, 2);
        b.Property(x => x.AvgTicket).HasPrecision(18, 2);
        b.Property(x => x.Class).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(x => new { x.TenantId, x.CustomerId }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.Class });
    }

    public void Configure(EntityTypeBuilder<Pipeline> b)
    {
        b.ToTable("pipelines");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(80);
        b.Ignore(x => x.Stages);
        b.Ignore(x => x.LossReasons);
        b.Property<List<PipelineStage>>("_stages").HasColumnName("stages").HasJsonConversion();
        b.Property<List<string>>("_lossReasons").HasColumnName("loss_reasons").HasJsonConversion();
    }

    public void Configure(EntityTypeBuilder<Deal> b)
    {
        b.ToTable("deals");
        b.HasKey(x => x.Id);
        b.Property(x => x.Title).HasMaxLength(160);
        b.Property(x => x.CustomerName).HasMaxLength(160);
        b.Property(x => x.Value).HasPrecision(18, 2);
        b.Property(x => x.Source).HasMaxLength(60);
        b.Property(x => x.Notes).HasMaxLength(2000);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.LostReason).HasMaxLength(200);
        b.Property(x => x.GeneratedType).HasMaxLength(20);
        b.Ignore(x => x.Items);
        b.Ignore(x => x.History);
        b.Property<List<DealItem>>("_items").HasColumnName("items").HasJsonConversion();
        b.Property<List<DealEvent>>("_history").HasColumnName("history").HasJsonConversion();
        b.HasIndex(x => new { x.TenantId, x.PipelineId, x.Status });
        b.HasIndex(x => new { x.TenantId, x.CustomerId });
    }

    public void Configure(EntityTypeBuilder<Lead> b)
    {
        b.ToTable("leads");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(120);
        b.Property(x => x.Phone).HasMaxLength(20);
        b.Property(x => x.Email).HasMaxLength(160);
        b.Property(x => x.Company).HasMaxLength(120);
        b.Property(x => x.Source).HasMaxLength(40);
        b.Property(x => x.Message).HasMaxLength(2000);
        b.Property(x => x.UtmSource).HasMaxLength(80);
        b.Property(x => x.UtmMedium).HasMaxLength(80);
        b.Property(x => x.UtmCampaign).HasMaxLength(120);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(12);
        b.HasIndex(x => new { x.TenantId, x.Status, x.ReceivedAt });
        b.HasIndex(x => new { x.TenantId, x.Phone });
    }

    public void Configure(EntityTypeBuilder<Activity> b)
    {
        b.ToTable("activities");
        b.HasKey(x => x.Id);
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(12);
        b.Property(x => x.Title).HasMaxLength(160);
        b.Property(x => x.Notes).HasMaxLength(4000);
        b.Property(x => x.CustomerName).HasMaxLength(160);
        b.Property(x => x.Outcome).HasMaxLength(500);
        b.Ignore(x => x.Done);
        b.HasIndex(x => new { x.TenantId, x.CustomerId });
        b.HasIndex(x => new { x.TenantId, x.DealId });
        b.HasIndex(x => new { x.TenantId, x.DoneAt, x.DueAt });
    }

    public void Configure(EntityTypeBuilder<Segment> b)
    {
        b.ToTable("segments");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(80);
        b.Property(x => x.Filter).HasJsonConversion();
    }

    public void Configure(EntityTypeBuilder<Campaign> b)
    {
        b.ToTable("campaigns");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(120);
        b.Property(x => x.Message).HasMaxLength(1000);
        b.Property(x => x.CouponCode).HasMaxLength(40);
        b.Property(x => x.Channel).HasConversion<string>().HasMaxLength(12);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(12);
        b.HasIndex(x => new { x.TenantId, x.Status, x.ScheduledAt });
    }

    public void Configure(EntityTypeBuilder<CampaignRecipient> b)
    {
        b.ToTable("campaign_recipients");
        b.HasKey(x => x.Id);
        b.Property(x => x.CustomerName).HasMaxLength(160);
        b.Property(x => x.Reason).HasMaxLength(120);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
        b.HasIndex(x => new { x.TenantId, x.CampaignId });
        b.HasIndex(x => new { x.TenantId, x.CustomerId, x.At });
    }

    public void Configure(EntityTypeBuilder<LoyaltyProgram> b)
    {
        b.ToTable("loyalty_programs");
        b.HasKey(x => x.Id);
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.CashbackPercent).HasPrecision(5, 2);
        b.Property(x => x.PointsPerReal).HasPrecision(8, 2);
        b.Property(x => x.PointValue).HasPrecision(10, 4);
        b.Property(x => x.MinimumRedeem).HasPrecision(18, 2);
        b.Ignore(x => x.ExcludedItemIds);
        b.Property<List<Guid>>("_excludedItemIds").HasColumnName("excluded_item_ids").HasJsonConversion();
        b.HasIndex(x => x.TenantId).IsUnique();
    }

    public void Configure(EntityTypeBuilder<LoyaltyAccount> b)
    {
        b.ToTable("loyalty_accounts");
        b.HasKey(x => x.Id);
        b.Property(x => x.Token).HasMaxLength(32);
        b.HasIndex(x => new { x.TenantId, x.CustomerId }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.Token }).IsUnique();
    }

    public void Configure(EntityTypeBuilder<LoyaltyEntry> b)
    {
        b.ToTable("loyalty_entries");
        b.HasKey(x => x.Id);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(10);
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.Property(x => x.Description).HasMaxLength(200);
        b.HasIndex(x => new { x.TenantId, x.CustomerId, x.At });
        b.HasIndex(x => new { x.TenantId, x.OrderId });
    }

    public void Configure(EntityTypeBuilder<StampCard> b)
    {
        b.ToTable("stamp_cards");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(80);
        b.Property(x => x.Reward).HasMaxLength(160);
        b.Ignore(x => x.ItemIds);
        b.Property<List<Guid>>("_itemIds").HasColumnName("item_ids").HasJsonConversion();
    }

    public void Configure(EntityTypeBuilder<StampEntry> b)
    {
        b.ToTable("stamp_entries");
        b.HasKey(x => x.Id);
        b.Property(x => x.Description).HasMaxLength(200);
        b.HasIndex(x => new { x.TenantId, x.CustomerId });
        b.HasIndex(x => new { x.TenantId, x.CardId, x.OrderId }).IsUnique().HasFilter("order_id IS NOT NULL");
    }

    public void Configure(EntityTypeBuilder<Survey> b)
    {
        b.ToTable("surveys");
        b.HasKey(x => x.Id);
        b.Property(x => x.CustomerName).HasMaxLength(160);
        b.Property(x => x.Phone).HasMaxLength(20);
        b.Property(x => x.Channel).HasMaxLength(20);
        b.Property(x => x.Token).HasMaxLength(32);
        b.Property(x => x.Comment).HasMaxLength(1000);
        b.HasIndex(x => new { x.TenantId, x.Token }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.CustomerId });
        b.HasIndex(x => new { x.TenantId, x.SentAt, x.SendAt });
    }
}

internal sealed class CrmRepository(CrmDbContext db) : ICrmRepository
{
    public Task<CrmSettings?> GetSettingsAsync(CancellationToken cancellationToken) => db.Settings.FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<CustomerMetric>> ListMetricsAsync(IReadOnlyCollection<Guid>? customerIds, CancellationToken cancellationToken)
    {
        var q = db.Metrics.AsQueryable();
        if (customerIds is not null)
        {
            var ids = customerIds.ToList();
            q = q.Where(m => ids.Contains(m.CustomerId));
        }

        return await q.ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Pipeline>> ListPipelinesAsync(CancellationToken cancellationToken) => await db.Pipelines.ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Deal>> SearchDealsAsync(Guid? pipelineId, DealStatus? status, Guid? customerId, string? text, int take, CancellationToken cancellationToken)
    {
        var q = db.Deals.AsQueryable();
        if (pipelineId is { } p)
        {
            q = q.Where(d => d.PipelineId == p);
        }

        if (status is { } s)
        {
            q = q.Where(d => d.Status == s);
        }

        if (customerId is { } c)
        {
            q = q.Where(d => d.CustomerId == c);
        }

        if (!string.IsNullOrWhiteSpace(text))
        {
            var like = $"%{text.Trim().Replace("%", string.Empty).Replace("_", string.Empty)}%";
            q = q.Where(d => EF.Functions.ILike(d.Title, like) || EF.Functions.ILike(d.CustomerName, like));
        }

        return await q.OrderByDescending(d => d.StageEnteredAt).Take(take).ToListAsync(cancellationToken);
    }

    public Task<Deal?> GetDealAsync(Guid id, CancellationToken cancellationToken) => db.Deals.SingleOrDefaultAsync(d => d.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Lead>> ListLeadsAsync(LeadStatus? status, int take, CancellationToken cancellationToken) =>
        await db.Leads.Where(l => status == null || l.Status == status).OrderByDescending(l => l.ReceivedAt).Take(take).ToListAsync(cancellationToken);

    public Task<Lead?> GetLeadAsync(Guid id, CancellationToken cancellationToken) => db.Leads.SingleOrDefaultAsync(l => l.Id == id, cancellationToken);

    public Task<int> CountRecentLeadsAsync(string? phone, string? email, DateTimeOffset since, CancellationToken cancellationToken) =>
        db.Leads.CountAsync(l => l.ReceivedAt >= since && ((phone != null && l.Phone == phone) || (email != null && l.Email == email)), cancellationToken);

    public async Task<IReadOnlyList<Activity>> ListActivitiesAsync(Guid? customerId, Guid? dealId, bool? open, DateTimeOffset? dueBefore, int take, CancellationToken cancellationToken)
    {
        var q = db.Activities.AsQueryable();
        if (customerId is { } c)
        {
            q = q.Where(a => a.CustomerId == c);
        }

        if (dealId is { } d)
        {
            q = q.Where(a => a.DealId == d);
        }

        if (open is { } o)
        {
            q = o ? q.Where(a => a.DoneAt == null) : q.Where(a => a.DoneAt != null);
        }

        if (dueBefore is { } due)
        {
            q = q.Where(a => a.DueAt != null && a.DueAt <= due);
        }

        return await q.OrderByDescending(a => a.RegisteredAt).Take(take).ToListAsync(cancellationToken);
    }

    public Task<Activity?> GetActivityAsync(Guid id, CancellationToken cancellationToken) => db.Activities.SingleOrDefaultAsync(a => a.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Segment>> ListSegmentsAsync(CancellationToken cancellationToken) => await db.Segments.OrderBy(s => s.Name).ToListAsync(cancellationToken);

    // As campanhas mais novas aparecem primeiro (coluna de auditoria de criação).
    public async Task<IReadOnlyList<Campaign>> ListCampaignsAsync(CancellationToken cancellationToken) =>
        await db.Campaigns.OrderByDescending(c => EF.Property<DateTimeOffset>(c, ModuleDbContext.CreatedAt)).ToListAsync(cancellationToken);

    public Task<Campaign?> GetCampaignAsync(Guid id, CancellationToken cancellationToken) => db.Campaigns.SingleOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<IReadOnlyList<CampaignRecipient>> ListRecipientsAsync(Guid? campaignId, Guid? customerId, CancellationToken cancellationToken) =>
        await db.Recipients.AsNoTracking().Where(r => (campaignId == null || r.CampaignId == campaignId) && (customerId == null || r.CustomerId == customerId)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyCollection<Guid>> ListMessagedSinceAsync(DateTimeOffset since, CancellationToken cancellationToken) =>
        (await db.Recipients.Where(r => r.Status == RecipientStatus.Sent && r.At >= since).Select(r => r.CustomerId).Distinct().ToListAsync(cancellationToken)).ToHashSet();

    public Task<LoyaltyProgram?> GetLoyaltyProgramAsync(CancellationToken cancellationToken) => db.LoyaltyPrograms.FirstOrDefaultAsync(cancellationToken);

    public Task<LoyaltyAccount?> GetAccountAsync(Guid customerId, CancellationToken cancellationToken) => db.LoyaltyAccounts.SingleOrDefaultAsync(a => a.CustomerId == customerId, cancellationToken);

    public Task<LoyaltyAccount?> GetAccountByTokenAsync(string token, CancellationToken cancellationToken) => db.LoyaltyAccounts.SingleOrDefaultAsync(a => a.Token == token, cancellationToken);

    public async Task<IReadOnlyList<LoyaltyEntry>> ListEntriesAsync(Guid? customerId, Guid? orderId, CancellationToken cancellationToken) =>
        await db.LoyaltyEntries.Where(e => (customerId == null || e.CustomerId == customerId) && (orderId == null || e.OrderId == orderId)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListCustomersWithExpiredCreditsAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        await db.LoyaltyEntries.Where(e => e.Amount > 0 && e.ExpiresAt != null && e.ExpiresAt <= now).Select(e => e.CustomerId).Distinct().ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<StampCard>> ListStampCardsAsync(CancellationToken cancellationToken) => await db.StampCards.ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<StampEntry>> ListStampEntriesAsync(Guid? customerId, Guid? orderId, CancellationToken cancellationToken) =>
        await db.StampEntries.Where(e => (customerId == null || e.CustomerId == customerId) && (orderId == null || e.OrderId == orderId)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Survey>> ListSurveysAsync(DateTimeOffset? from, DateTimeOffset? to, Guid? customerId, Guid? orderId, CancellationToken cancellationToken) =>
        await db.Surveys.Where(s => (from == null || s.SendAt >= from) && (to == null || s.SendAt < to) && (customerId == null || s.CustomerId == customerId) && (orderId == null || s.OrderId == orderId))
            .Take(5000).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Survey>> ListDueSurveysAsync(DateTimeOffset now, int take, CancellationToken cancellationToken) =>
        await db.Surveys.Where(s => s.SentAt == null && s.AnsweredAt == null && s.SendAt <= now).OrderBy(s => s.SendAt).Take(take).ToListAsync(cancellationToken);

    public Task<Survey?> GetSurveyByTokenAsync(string token, CancellationToken cancellationToken) => db.Surveys.SingleOrDefaultAsync(s => s.Token == token, cancellationToken);

    public void Add<T>(T entity)
        where T : class => db.Add(entity);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

internal sealed class CrmDesignFactory : IDesignTimeDbContextFactory<CrmDbContext>
{
    public CrmDbContext CreateDbContext(string[] args)
    {
        var services = new ServiceCollection().AddOrbeInfrastructure().BuildServiceProvider();
        var options = new DbContextOptionsBuilder<CrmDbContext>()
            .UseNpgsql("Host=localhost;Database=orbe", o => o.MigrationsHistoryTable("__ef_migrations_history", CrmModuleInfo.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        return new CrmDbContext(options, services);
    }
}

public sealed record DealStageRequest(Guid StageId);

public sealed record WinDealRequest(string? Action);

public sealed record LoseDealRequest(string Reason);

public sealed record ConvertLeadRequest(bool CreateDeal = true, Guid? PipelineId = null, string? DealTitle = null, decimal Value = 0);

public sealed record CompleteActivityRequest(string? Outcome);

public sealed record ScheduleCampaignRequest(DateTimeOffset? At);

public sealed record LoyaltyAmountRequest(decimal Amount, string? Description);

public sealed record StampRedeemRequest(Guid CustomerId);

public sealed record SurveyAnswerRequest(int Score, string? Comment);

public sealed class CrmModule : IModule, IModuleMigrator
{
    public string Code => CrmModuleInfo.Code;

    public bool IsCore => true;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<CrmDbContext>(CrmModuleInfo.Schema, sp => sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString);
        services.AddScoped<ICrmRepository, CrmRepository>();
        services.AddScoped<CrmDefaults>();
        services.AddScoped<CustomerMetrics>();
        services.AddScoped<SegmentAudience>();
        services.AddScoped<CrmMessenger>();
        services.AddScoped<CampaignSender>();
        services.AddScoped<LoyaltyAccounts>();
        services.AddScoped<ITenantRoutine, CrmMetricsRoutine>();
        services.AddScoped<ITenantRoutine, CrmCampaignsRoutine>();
        services.AddScoped<ITenantRoutine, CrmSurveysRoutine>();
        services.AddScoped<ITenantRoutine, CrmLoyaltyExpirationRoutine>();
        services.AddHandlersFromAssembly(typeof(ICrmRepository).Assembly);
        if (configuration.GetValue("Outbox:Enabled", true))
        {
            services.AddSingleton<IHostedService, OutboxProcessor<CrmDbContext>>();
        }
    }

    public async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        await services.GetRequiredService<CrmDbContext>().Database.MigrateAsync(cancellationToken);

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        var g = api.MapGroup("/crm").WithTags("CRM");
        const string Read = CrmPermissions.Read;
        const string Write = CrmPermissions.Write;
        const string Campaigns = CrmPermissions.Campaigns;
        const string Manage = CrmPermissions.Settings;

        g.MapGet("/today", async (IDispatcher d, CancellationToken ct) => (await d.Send(new GetCrmTodayQuery(), ct)).ToHttp())
            .RequirePermission(Read).Produces<TodayDto>().WithName("GetCrmToday");
        g.MapGet("/customers/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new GetCustomer360Query(id), ct)).ToHttp())
            .RequirePermission(Read).Produces<Customer360Dto>().ProducesProblem(StatusCodes.Status404NotFound).WithName("GetCustomer360");
        g.MapPost("/metrics/refresh", async (IDispatcher d, CancellationToken ct) => (await d.Send(new RefreshCustomerMetricsCommand(), ct)).ToHttp())
            .RequirePermission(Write).Produces<int>().WithName("RefreshCustomerMetrics");
        g.MapGet("/settings", async (IDispatcher d, CancellationToken ct) => (await d.Send(new GetCrmSettingsQuery(), ct)).ToHttp())
            .RequirePermission(Read).Produces<CrmSettingsDto>().WithName("GetCrmSettings");
        g.MapPut("/settings", async (UpdateCrmSettingsCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(Manage).Produces<CrmSettingsDto>().ProducesValidationProblem().WithName("UpdateCrmSettings");

        g.MapGet("/pipelines", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ListPipelinesQuery(), ct)).ToHttp())
            .RequirePermission(Read).Produces<IReadOnlyList<PipelineDto>>().WithName("ListPipelines");
        g.MapPost("/pipelines", async (SavePipelineCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = null }, ct)).ToHttp())
            .RequirePermission(Manage).Produces<PipelineDto>().ProducesValidationProblem().WithName("CreatePipeline");
        g.MapPut("/pipelines/{id:guid}", async (Guid id, SavePipelineCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = id }, ct)).ToHttp())
            .RequirePermission(Manage).Produces<PipelineDto>().ProducesValidationProblem().WithName("UpdatePipeline");

        g.MapGet("/deals", async (Guid? pipelineId, string? status, Guid? customerId, string? q, IDispatcher d, CancellationToken ct) => (await d.Send(new SearchDealsQuery(pipelineId, status, customerId, q), ct)).ToHttp())
            .RequirePermission(Read).Produces<IReadOnlyList<DealDto>>().WithName("SearchDeals");
        g.MapPost("/deals", async (SaveDealCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = null }, ct)).ToHttp())
            .RequirePermission(Write).Produces<DealDto>().ProducesValidationProblem().WithName("CreateDeal");
        g.MapGet("/deals/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new GetDealQuery(id), ct)).ToHttp())
            .RequirePermission(Read).Produces<DealDto>().ProducesProblem(StatusCodes.Status404NotFound).WithName("GetDeal");
        g.MapPut("/deals/{id:guid}", async (Guid id, SaveDealCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = id }, ct)).ToHttp())
            .RequirePermission(Write).Produces<DealDto>().ProducesValidationProblem().WithName("UpdateDeal");
        g.MapPatch("/deals/{id:guid}/stage", async (Guid id, DealStageRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new MoveDealCommand(id, body.StageId), ct)).ToHttp())
            .RequirePermission(Write).Produces<DealDto>().ProducesValidationProblem().WithName("MoveDeal");
        g.MapPost("/deals/{id:guid}/win", async (Guid id, WinDealRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new WinDealCommand(id, body.Action), ct)).ToHttp())
            .RequirePermission(Write).Produces<DealDto>().ProducesValidationProblem().WithName("WinDeal");
        g.MapPost("/deals/{id:guid}/lose", async (Guid id, LoseDealRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new LoseDealCommand(id, body.Reason), ct)).ToHttp())
            .RequirePermission(Write).Produces<DealDto>().ProducesValidationProblem().WithName("LoseDeal");

        g.MapGet("/leads", async (string? status, IDispatcher d, CancellationToken ct) => (await d.Send(new ListLeadsQuery(status), ct)).ToHttp())
            .RequirePermission(Read).Produces<IReadOnlyList<LeadDto>>().WithName("ListLeads");
        g.MapPost("/leads", async (CreateLeadCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(Write).Produces<LeadDto>().ProducesValidationProblem().WithName("CreateLead");
        g.MapPost("/leads/{id:guid}/convert", async (Guid id, ConvertLeadRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new ConvertLeadCommand(id, body.CreateDeal, body.PipelineId, body.DealTitle, body.Value), ct)).ToHttp())
            .RequirePermission(Write).Produces<LeadDto>().ProducesValidationProblem().WithName("ConvertLead");
        g.MapPost("/leads/{id:guid}/discard", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new DiscardLeadCommand(id), ct)).ToHttp())
            .RequirePermission(Write).Produces<LeadDto>().WithName("DiscardLead");

        g.MapGet("/activities", async (Guid? customerId, Guid? dealId, bool? open, IDispatcher d, CancellationToken ct) => (await d.Send(new ListActivitiesQuery(customerId, dealId, open), ct)).ToHttp())
            .RequirePermission(Read).Produces<IReadOnlyList<ActivityDto>>().WithName("ListActivities");
        g.MapPost("/activities", async (SaveActivityCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = null }, ct)).ToHttp())
            .RequirePermission(Write).Produces<ActivityDto>().ProducesValidationProblem().WithName("CreateActivity");
        g.MapPut("/activities/{id:guid}", async (Guid id, SaveActivityCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = id }, ct)).ToHttp())
            .RequirePermission(Write).Produces<ActivityDto>().ProducesValidationProblem().WithName("UpdateActivity");
        g.MapPost("/activities/{id:guid}/complete", async (Guid id, CompleteActivityRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new CompleteActivityCommand(id, body.Outcome), ct)).ToHttp())
            .RequirePermission(Write).Produces<ActivityDto>().WithName("CompleteActivity");

        g.MapGet("/segments", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ListSegmentsQuery(), ct)).ToHttp())
            .RequirePermission(Read).Produces<IReadOnlyList<CrmSegmentDto>>().WithName("ListSegments");
        g.MapPost("/segments", async (SaveSegmentCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = null }, ct)).ToHttp())
            .RequirePermission(Campaigns).Produces<CrmSegmentDto>().ProducesValidationProblem().WithName("CreateSegment");
        g.MapPut("/segments/{id:guid}", async (Guid id, SaveSegmentCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = id }, ct)).ToHttp())
            .RequirePermission(Campaigns).Produces<CrmSegmentDto>().ProducesValidationProblem().WithName("UpdateSegment");
        g.MapPost("/segments/preview", async (SegmentFilter body, IDispatcher d, CancellationToken ct) => (await d.Send(new PreviewSegmentQuery(body), ct)).ToHttp())
            .RequirePermission(Read).Produces<SegmentPreviewDto>().ProducesValidationProblem().WithName("PreviewSegment");
        g.MapGet("/segments/{id:guid}/customers", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new PreviewSegmentQuery(new SegmentFilter(), id), ct)).ToHttp())
            .RequirePermission(Read).Produces<SegmentPreviewDto>().ProducesProblem(StatusCodes.Status404NotFound).WithName("ListSegmentCustomers");

        g.MapGet("/campaigns", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ListCampaignsQuery(), ct)).ToHttp())
            .RequirePermission(Campaigns).Produces<IReadOnlyList<CampaignDto>>().WithName("ListCampaigns");
        g.MapPost("/campaigns", async (SaveCampaignCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = null }, ct)).ToHttp())
            .RequirePermission(Campaigns).Produces<CampaignDto>().ProducesValidationProblem().WithName("CreateCampaign");
        g.MapPut("/campaigns/{id:guid}", async (Guid id, SaveCampaignCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = id }, ct)).ToHttp())
            .RequirePermission(Campaigns).Produces<CampaignDto>().ProducesValidationProblem().WithName("UpdateCampaign");
        g.MapPost("/campaigns/{id:guid}/schedule", async (Guid id, ScheduleCampaignRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new ScheduleCampaignCommand(id, body.At), ct)).ToHttp())
            .RequirePermission(Campaigns).Produces<CampaignDto>().ProducesValidationProblem().WithName("ScheduleCampaign");
        g.MapPost("/campaigns/{id:guid}/cancel", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new CancelCampaignCommand(id), ct)).ToHttp())
            .RequirePermission(Campaigns).Produces<CampaignDto>().WithName("CancelCampaign");
        g.MapGet("/campaigns/{id:guid}/metrics", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new GetCampaignMetricsQuery(id), ct)).ToHttp())
            .RequirePermission(Campaigns).Produces<CampaignMetricsDto>().ProducesProblem(StatusCodes.Status404NotFound).WithName("GetCampaignMetrics");
        g.MapPost("/campaigns/dispatch", async (IDispatcher d, CancellationToken ct) => (await d.Send(new DispatchCampaignsCommand(), ct)).ToHttp())
            .RequirePermission(Campaigns).Produces<int>().WithName("DispatchCampaigns");

        g.MapGet("/loyalty/program", async (IDispatcher d, CancellationToken ct) => (await d.Send(new GetLoyaltyProgramQuery(), ct)).ToHttp())
            .RequirePermission(Read).Produces<LoyaltyProgramDto>().WithName("GetLoyaltyProgram");
        g.MapPut("/loyalty/program", async (UpdateLoyaltyProgramCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(Manage).Produces<LoyaltyProgramDto>().ProducesValidationProblem().WithName("UpdateLoyaltyProgram");
        g.MapGet("/loyalty/{customerId:guid}/ledger", async (Guid customerId, IDispatcher d, CancellationToken ct) => (await d.Send(new GetLoyaltyLedgerQuery(customerId), ct)).ToHttp())
            .RequirePermission(Read).Produces<LoyaltyLedgerDto>().ProducesProblem(StatusCodes.Status404NotFound).WithName("GetLoyaltyLedger");
        g.MapPost("/loyalty/{customerId:guid}/redeem", async (Guid customerId, LoyaltyAmountRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new RedeemLoyaltyCommand(customerId, body.Amount), ct)).ToHttp())
            .RequirePermission(Write).Produces<LoyaltyLedgerDto>().ProducesValidationProblem().WithName("RedeemLoyalty");
        g.MapPost("/loyalty/{customerId:guid}/adjust", async (Guid customerId, LoyaltyAmountRequest body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new AdjustLoyaltyCommand(customerId, body.Amount, body.Description ?? string.Empty), ct)).ToHttp())
            .RequirePermission(Manage).Produces<LoyaltyLedgerDto>().ProducesValidationProblem().WithName("AdjustLoyalty");
        g.MapPost("/loyalty/expire", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ExpireLoyaltyCommand(), ct)).ToHttp())
            .RequirePermission(Manage).Produces<int>().WithName("ExpireLoyalty");

        g.MapGet("/stamp-cards", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ListStampCardsQuery(), ct)).ToHttp())
            .RequirePermission(Read).Produces<IReadOnlyList<StampCardDto>>().WithName("ListStampCards");
        g.MapPost("/stamp-cards", async (SaveStampCardCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = null }, ct)).ToHttp())
            .RequirePermission(Manage).Produces<StampCardDto>().ProducesValidationProblem().WithName("CreateStampCard");
        g.MapPut("/stamp-cards/{id:guid}", async (Guid id, SaveStampCardCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = id }, ct)).ToHttp())
            .RequirePermission(Manage).Produces<StampCardDto>().ProducesValidationProblem().WithName("UpdateStampCard");
        g.MapPost("/stamp-cards/{id:guid}/redeem", async (Guid id, StampRedeemRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new RedeemStampRewardCommand(id, body.CustomerId), ct)).ToHttp())
            .RequirePermission(Write).Produces<LoyaltyLedgerDto>().ProducesValidationProblem().WithName("RedeemStampReward");

        g.MapGet("/nps", async (DateOnly from, DateOnly to, IDispatcher d, CancellationToken ct) => (await d.Send(new GetNpsQuery(from, to), ct)).ToHttp())
            .RequirePermission(Read).Produces<NpsDto>().ProducesValidationProblem().WithName("GetNps");
        g.MapPost("/surveys", async (StampRedeemRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new SendSurveyCommand(body.CustomerId), ct)).ToHttp())
            .RequirePermission(Write).Produces<SurveyLinkDto>().ProducesValidationProblem().WithName("SendSurvey");
        g.MapPost("/surveys/dispatch", async (IDispatcher d, CancellationToken ct) => (await d.Send(new DispatchSurveysCommand(), ct)).ToHttp())
            .RequirePermission(Write).Produces<int>().WithName("DispatchSurveys");

        // Público (empresa pelo domínio da loja): formulário de contato, saldo de fidelidade e NPS pelo link.
        var pub = api.MapGroup("/public/crm").WithTags("CRM - Public").AllowAnonymous();
        pub.MapPost("/leads", async (PlacePublicLeadCommand body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(body, ct)) is { IsFailure: true } failed ? ResultExtensions.Problem(failed.Error) : Results.NoContent())
            .Produces(StatusCodes.Status204NoContent).ProducesValidationProblem().WithName("PlacePublicLead");
        pub.MapGet("/loyalty/{token}", async (string token, IDispatcher d, CancellationToken ct) => (await d.Send(new GetPublicLoyaltyQuery(token), ct)).ToHttp())
            .Produces<PublicLoyaltyDto>().ProducesProblem(StatusCodes.Status404NotFound).WithName("GetPublicLoyalty");
        pub.MapGet("/surveys/{token}", async (string token, IDispatcher d, CancellationToken ct) => (await d.Send(new GetPublicSurveyQuery(token), ct)).ToHttp())
            .Produces<PublicSurveyDto>().ProducesProblem(StatusCodes.Status404NotFound).WithName("GetPublicSurvey");
        pub.MapPost("/surveys/{token}", async (string token, SurveyAnswerRequest body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new AnswerPublicSurveyCommand(token, body.Score, body.Comment), ct)) is { IsFailure: true } failed ? ResultExtensions.Problem(failed.Error) : Results.NoContent())
            .Produces(StatusCodes.Status204NoContent).ProducesValidationProblem().WithName("AnswerPublicSurvey");
    }
}
