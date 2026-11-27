using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Orbe.Application;
using Orbe.Application.Abstractions;
using Orbe.Application.Messaging;
using Orbe.Infrastructure;
using Orbe.Infrastructure.Outbox;
using Orbe.Infrastructure.Persistence;
using Orbe.Modules.Notifications.Application;
using Orbe.Modules.Notifications.Contracts;
using Orbe.Modules.Notifications.Domain;
using Orbe.Web.Auth;
using Orbe.Web.Http;
using Orbe.Web.Modules;

namespace Orbe.Modules.Notifications.Infrastructure;

public sealed class NotificationsDbContext(DbContextOptions<NotificationsDbContext> options, IServiceProvider services) : ModuleDbContext(options, services)
{
    public override string Schema => NotificationsModuleInfo.Schema;

    public DbSet<NotificationTemplate> Templates => Set<NotificationTemplate>();

    public DbSet<NotificationMessage> Messages => Set<NotificationMessage>();

    public DbSet<NotificationOptOut> OptOuts => Set<NotificationOptOut>();

    public DbSet<NotificationPreference> Preferences => Set<NotificationPreference>();
}

internal sealed class NotificationTemplateConfiguration : IEntityTypeConfiguration<NotificationTemplate>
{
    public void Configure(EntityTypeBuilder<NotificationTemplate> b)
    {
        b.ToTable("templates");
        b.HasKey(x => x.Id);
        b.Property(x => x.Code).HasMaxLength(60).IsRequired();
        b.Property(x => x.Channel).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Subject).HasMaxLength(200);
        b.Property(x => x.Body).HasColumnType("text").IsRequired();
        b.HasIndex(x => new { x.TenantId, x.Code, x.Channel }).IsUnique();
    }
}

internal sealed class NotificationMessageConfiguration : IEntityTypeConfiguration<NotificationMessage>
{
    public void Configure(EntityTypeBuilder<NotificationMessage> b)
    {
        b.ToTable("messages");
        b.HasKey(x => x.Id);
        b.Property(x => x.Channel).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Recipient).HasMaxLength(120).IsRequired();
        b.Property(x => x.Subject).HasMaxLength(200);
        b.Property(x => x.Body).HasColumnType("text").IsRequired();
        b.Property(x => x.ReferenceType).HasMaxLength(50);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.LastError).HasMaxLength(500);
        b.Property(x => x.Cost).HasPrecision(18, 4);
        b.HasIndex(x => new { x.TenantId, x.Status });
    }
}

internal sealed class NotificationOptOutConfiguration : IEntityTypeConfiguration<NotificationOptOut>
{
    public void Configure(EntityTypeBuilder<NotificationOptOut> b)
    {
        b.ToTable("opt_outs");
        b.HasKey(x => x.Id);
        b.Property(x => x.Channel).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Recipient).HasMaxLength(120).IsRequired();
        b.Property(x => x.Reason).HasMaxLength(200);
        b.HasIndex(x => new { x.TenantId, x.Channel, x.Recipient }).IsUnique();
    }
}

internal sealed class NotificationPreferenceConfiguration : IEntityTypeConfiguration<NotificationPreference>
{
    public void Configure(EntityTypeBuilder<NotificationPreference> b)
    {
        b.ToTable("preferences");
        b.HasKey(x => x.Id);
        b.HasIndex(x => x.TenantId).IsUnique();
    }
}

internal sealed class NotificationsDbContextDesignFactory : IDesignTimeDbContextFactory<NotificationsDbContext>
{
    public NotificationsDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<NotificationsDbContext>()
            .UseNpgsql("Host=localhost;Database=orbe", o => o.MigrationsHistoryTable("__ef_migrations_history", NotificationsModuleInfo.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        return new NotificationsDbContext(options, new ServiceCollection().AddOrbeInfrastructure().BuildServiceProvider());
    }
}

// ---------- Repositories ----------

internal sealed class NotificationTemplateRepository(NotificationsDbContext db) : INotificationTemplateRepository
{
    public Task<NotificationTemplate?> GetByCodeAsync(string code, NotificationChannel channel, CancellationToken cancellationToken) =>
        db.Templates.SingleOrDefaultAsync(x => x.Code == code.ToLowerInvariant() && x.Channel == channel, cancellationToken);

    public async Task<IReadOnlyList<NotificationTemplate>> ListAsync(CancellationToken cancellationToken) =>
        await db.Templates.OrderBy(x => x.Code).ToListAsync(cancellationToken);

    public void Add(NotificationTemplate template) => db.Templates.Add(template);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

internal sealed class NotificationMessageRepository(NotificationsDbContext db) : INotificationMessageRepository
{
    public Task<NotificationMessage?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.Messages.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<IReadOnlyList<NotificationMessage>> GetPendingQueuedAsync(int limit, CancellationToken cancellationToken) =>
        await db.Messages.Where(x => x.Status == NotificationStatus.Queued)
            .OrderBy(x => EF.Property<DateTimeOffset>(x, ModuleDbContext.CreatedAt))
            .Take(limit)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<NotificationMessage>> ListAsync(int take, CancellationToken cancellationToken) =>
        await db.Messages.OrderByDescending(x => EF.Property<DateTimeOffset>(x, ModuleDbContext.CreatedAt)).Take(take).ToListAsync(cancellationToken);

    public void Add(NotificationMessage message) => db.Messages.Add(message);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

internal sealed class NotificationOptOutRepository(NotificationsDbContext db) : INotificationOptOutRepository
{
    public Task<bool> IsOptedOutAsync(NotificationChannel channel, string recipient, CancellationToken cancellationToken) =>
        db.OptOuts.AnyAsync(x => x.Channel == channel && x.Recipient == recipient, cancellationToken);

    public void Add(NotificationOptOut optOut) => db.OptOuts.Add(optOut);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

internal sealed class NotificationPreferenceRepository(NotificationsDbContext db) : INotificationPreferenceRepository
{
    public Task<NotificationPreference?> GetAsync(CancellationToken cancellationToken) =>
        db.Preferences.SingleOrDefaultAsync(cancellationToken);

    public void Add(NotificationPreference preference) => db.Preferences.Add(preference);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

// ---------- Channel Senders ----------

internal sealed class WhatsAppCloudApiSender : INotificationChannelSender
{
    public NotificationChannel Channel => NotificationChannel.WhatsApp;

    public Task<SendChannelResult> SendAsync(NotificationMessage message, CancellationToken cancellationToken)
    {
        // Simulação da WhatsApp Business Cloud API oficial da Meta (F3-BE-11, docs/20 §20.11)
        return Task.FromResult(new SendChannelResult(true, null, 0.05m));
    }
}

internal sealed class EmailSender : INotificationChannelSender
{
    public NotificationChannel Channel => NotificationChannel.Email;

    public Task<SendChannelResult> SendAsync(NotificationMessage message, CancellationToken cancellationToken)
    {
        // Simulação de envio de e-mail transacional
        return Task.FromResult(new SendChannelResult(true, null, 0.001m));
    }
}

// ---------- Background Worker ----------

public sealed class NotificationDispatcherBackgroundService(
    IServiceScopeFactory scopeFactory,
    ILogger<NotificationDispatcherBackgroundService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(Interval, stoppingToken);
                await using var scope = scopeFactory.CreateAsyncScope();
                var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();
                await dispatcher.Send(new ProcessNotificationQueueCommand(20), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Erro no ciclo de envio de notificações em fila.");
            }
        }
    }
}

// ---------- Module Definition & Endpoints ----------

public sealed class NotificationsModule : IModule, IModuleMigrator
{
    public string Code => NotificationsModuleInfo.Code;

    public bool IsCore => true;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<NotificationsDbContext>(NotificationsModuleInfo.Schema, sp => sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString);
        services.AddScoped<INotificationTemplateRepository, NotificationTemplateRepository>();
        services.AddScoped<INotificationMessageRepository, NotificationMessageRepository>();
        services.AddScoped<INotificationOptOutRepository, NotificationOptOutRepository>();
        services.AddScoped<INotificationPreferenceRepository, NotificationPreferenceRepository>();
        services.AddSingleton<INotificationChannelSender, WhatsAppCloudApiSender>();
        services.AddSingleton<INotificationChannelSender, EmailSender>();
        services.AddScoped<INotificationsService, NotificationsService>();
        services.AddHandlersFromAssembly(typeof(NotificationsService).Assembly);

        if (configuration.GetValue("Outbox:Enabled", true))
        {
            services.AddSingleton<IHostedService, OutboxProcessor<NotificationsDbContext>>();
            services.AddHostedService<NotificationDispatcherBackgroundService>();
        }
    }

    public async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        await services.GetRequiredService<NotificationsDbContext>().Database.MigrateAsync(cancellationToken);

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        var g = api.MapGroup("/notifications").WithTags("Notifications");

        // Mensagens
        g.MapPost("/messages/send", async (SendNotificationApiRequest body, IDispatcher d, CancellationToken ct) =>
            (await d.Send(new EnqueueNotificationCommand(body.Channel, body.Recipient, body.Subject, body.Body, body.ReferenceType, body.ReferenceId), ct)).ToHttp())
            .RequirePermission(NotificationsPermissions.MessagesWrite)
            .Produces<Guid>()
            .WithName("SendNotification");

        g.MapGet("/messages", async (int? take, IDispatcher d, CancellationToken ct) =>
            (await d.Send(new ListNotificationMessagesQuery(take ?? 50), ct)).ToHttp())
            .RequirePermission(NotificationsPermissions.MessagesRead)
            .Produces<IReadOnlyList<NotificationMessageDto>>()
            .WithName("ListNotificationMessages");

        g.MapPost("/messages/process-queue", async (IDispatcher d, CancellationToken ct) =>
            (await d.Send(new ProcessNotificationQueueCommand(50), ct)).ToHttp())
            .RequirePermission(NotificationsPermissions.MessagesWrite)
            .Produces<int>()
            .WithName("ProcessNotificationQueue");

        // Opt-out
        g.MapPost("/opt-out", async (OptOutApiRequest body, IDispatcher d, CancellationToken ct) =>
            (await d.Send(new RegisterOptOutCommand(body.Channel, body.Recipient, body.Reason, body.TenantId), ct)).ToHttp())
            .AllowAnonymous()
            .Produces<bool>()
            .WithName("RegisterNotificationOptOut");

        // Templates
        g.MapGet("/templates", async (IDispatcher d, CancellationToken ct) =>
            (await d.Send(new ListNotificationTemplatesQuery(), ct)).ToHttp())
            .RequirePermission(NotificationsPermissions.TemplatesRead)
            .Produces<IReadOnlyList<NotificationTemplateDto>>()
            .WithName("ListNotificationTemplates");

        g.MapGet("/templates/{channel}/{code}", async (string channel, string code, IDispatcher d, CancellationToken ct) =>
            (await d.Send(new GetNotificationTemplateQuery(code, channel), ct)).ToHttp())
            .RequirePermission(NotificationsPermissions.TemplatesRead)
            .Produces<NotificationTemplateDto>()
            .WithName("GetNotificationTemplate");

        g.MapPut("/templates/{channel}/{code}", async (string channel, string code, SaveTemplateApiRequest body, IDispatcher d, CancellationToken ct) =>
            (await d.Send(new SaveNotificationTemplateCommand(code, channel, body.Subject, body.Body, body.IsActive), ct)).ToHttp())
            .RequirePermission(NotificationsPermissions.TemplatesWrite)
            .Produces<NotificationTemplateDto>()
            .WithName("SaveNotificationTemplate");

        // Preferências
        g.MapGet("/preferences", async (IDispatcher d, CancellationToken ct) =>
            (await d.Send(new GetNotificationPreferenceQuery(), ct)).ToHttp())
            .RequirePermission(NotificationsPermissions.PreferencesRead)
            .Produces<NotificationPreferenceDto>()
            .WithName("GetNotificationPreferences");

        g.MapPut("/preferences", async (SavePreferencesApiRequest body, IDispatcher d, CancellationToken ct) =>
            (await d.Send(new SaveNotificationPreferenceCommand(body.QuietHoursStart, body.QuietHoursEnd, body.WhatsAppEnabled, body.EmailEnabled), ct)).ToHttp())
            .RequirePermission(NotificationsPermissions.PreferencesWrite)
            .Produces<NotificationPreferenceDto>()
            .WithName("SaveNotificationPreferences");
    }
}

public sealed record SendNotificationApiRequest(
    string Channel,
    string Recipient,
    string? Subject,
    string Body,
    string? ReferenceType = null,
    Guid? ReferenceId = null);

public sealed record OptOutApiRequest(
    string Channel,
    string Recipient,
    string Reason,
    Guid? TenantId = null);

public sealed record SaveTemplateApiRequest(
    string? Subject,
    string Body,
    bool IsActive);

public sealed record SavePreferencesApiRequest(
    string QuietHoursStart,
    string QuietHoursEnd,
    bool WhatsAppEnabled,
    bool EmailEnabled);
