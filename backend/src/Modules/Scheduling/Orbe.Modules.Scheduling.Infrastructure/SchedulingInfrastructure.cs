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
using Npgsql;
using Orbe.Application;
using Orbe.Application.Abstractions;
using Orbe.Application.Messaging;
using Orbe.Infrastructure;
using Orbe.Infrastructure.Outbox;
using Orbe.Infrastructure.Persistence;
using Orbe.Modules.Scheduling.Application;
using Orbe.Modules.Scheduling.Contracts;
using Orbe.Modules.Scheduling.Domain;
using Orbe.Web.Auth;
using Orbe.Web.Http;
using Orbe.Web.Modules;

namespace Orbe.Modules.Scheduling.Infrastructure;

public sealed class SchedulingDbContext(DbContextOptions<SchedulingDbContext> options, IServiceProvider services) : ModuleDbContext(options, services)
{
    public override string Schema => SchedulingModuleInfo.Schema;

    public DbSet<SchedulingSettings> Settings => Set<SchedulingSettings>();

    public DbSet<Professional> Professionals => Set<Professional>();

    public DbSet<BookableService> Services => Set<BookableService>();

    public DbSet<ScheduleBlock> Blocks => Set<ScheduleBlock>();

    public DbSet<Appointment> Appointments => Set<Appointment>();

    public DbSet<PackageBalance> Packages => Set<PackageBalance>();

    public DbSet<CommissionEntry> Commissions => Set<CommissionEntry>();

    public DbSet<CommissionClosing> CommissionClosings => Set<CommissionClosing>();

    public DbSet<WaitlistEntry> Waitlist => Set<WaitlistEntry>();

    public DbSet<Resource> Resources => Set<Resource>();

    public DbSet<ClassSession> ClassSessions => Set<ClassSession>();

    public DbSet<ClassBooking> ClassBookings => Set<ClassBooking>();

    public DbSet<FormTemplate> FormTemplates => Set<FormTemplate>();

    public DbSet<FormResponse> FormResponses => Set<FormResponse>();

    public DbSet<ServiceRecord> ServiceRecords => Set<ServiceRecord>();

    protected override void BeforeConfigurations(ModelBuilder modelBuilder)
    {
        modelBuilder.Ignore<WorkingHours>();
        modelBuilder.Ignore<ServiceDuration>();
        modelBuilder.Ignore<AppointmentStatusChange>();
        modelBuilder.Ignore<FormQuestion>();
        modelBuilder.Ignore<ServiceCommission>();
        modelBuilder.Ignore<VariantDuration>();
    }
}

internal sealed class SchedulingSettingsConfiguration : IEntityTypeConfiguration<SchedulingSettings>
{
    public void Configure(EntityTypeBuilder<SchedulingSettings> b)
    {
        b.ToTable("settings");
        b.HasKey(x => x.Id);
        b.HasIndex(x => x.TenantId).IsUnique();
    }
}

internal sealed class ProfessionalConfiguration : IEntityTypeConfiguration<Professional>
{
    public void Configure(EntityTypeBuilder<Professional> b)
    {
        b.ToTable("professionals");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(80);
        b.Property(x => x.Color).HasMaxLength(20);
        b.Property(x => x.CommissionPercent).HasPrecision(5, 2);
        b.Ignore(x => x.Hours);
        b.Ignore(x => x.ServiceIds);
        b.Property<List<WorkingHours>>("_hours").HasColumnName("hours").HasJsonConversion();
        b.Property<List<Guid>>("_serviceIds").HasColumnName("service_ids").HasJsonConversion();
        b.Ignore(x => x.ServiceCommissions);
        b.Property<List<ServiceCommission>>("_serviceCommissions").HasColumnName("service_commissions").HasJsonConversion();
    }
}

internal sealed class BookableServiceConfiguration : IEntityTypeConfiguration<BookableService>
{
    public void Configure(EntityTypeBuilder<BookableService> b)
    {
        b.ToTable("services");
        b.HasKey(x => x.Id);
        b.Property(x => x.DepositPercent).HasPrecision(5, 2);
        b.Ignore(x => x.Durations);
        b.Ignore(x => x.GapMinutes);
        b.Ignore(x => x.ResourceIds);
        b.Property<List<Guid>>("_resourceIds").HasColumnName("resource_ids").HasJsonConversion();
        b.Ignore(x => x.VariantDurations);
        b.Property<List<VariantDuration>>("_variantDurations").HasColumnName("variant_durations").HasJsonConversion();
        b.Property<List<ServiceDuration>>("_durations").HasColumnName("durations").HasJsonConversion();
        b.HasIndex(x => new { x.TenantId, x.ItemId }).IsUnique();
    }
}

internal sealed class ScheduleBlockConfiguration : IEntityTypeConfiguration<ScheduleBlock>
{
    public void Configure(EntityTypeBuilder<ScheduleBlock> b)
    {
        b.ToTable("blocks");
        b.HasKey(x => x.Id);
        b.Property(x => x.Reason).HasMaxLength(200);
        b.HasIndex(x => new { x.TenantId, x.ProfessionalId, x.StartAt });
    }
}

internal sealed class AppointmentConfiguration : IEntityTypeConfiguration<Appointment>
{
    public void Configure(EntityTypeBuilder<Appointment> b)
    {
        b.ToTable("appointments");
        b.HasKey(x => x.Id);
        b.Property(x => x.Token).HasMaxLength(32);
        b.Property(x => x.CustomerName).HasMaxLength(120);
        b.Property(x => x.CustomerPhone).HasMaxLength(20);
        b.Property(x => x.ServiceName).HasMaxLength(200);
        b.Property(x => x.Source).HasMaxLength(20);
        b.Property(x => x.Notes).HasMaxLength(500);
        b.Property(x => x.Address).HasMaxLength(300);
        b.Property(x => x.Price).HasPrecision(18, 2);
        b.Property(x => x.Deposit).HasPrecision(18, 2);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Ignore(x => x.History);
        b.Ignore(x => x.Active);
        b.Property<List<AppointmentStatusChange>>("_history").HasColumnName("history").HasJsonConversion();
        b.HasIndex(x => new { x.TenantId, x.Token }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.StartAt });
        b.HasIndex(x => new { x.TenantId, x.CustomerPhone });
    }
}

internal sealed class PackageBalanceConfiguration : IEntityTypeConfiguration<PackageBalance>
{
    public void Configure(EntityTypeBuilder<PackageBalance> b)
    {
        b.ToTable("package_balances");
        b.HasKey(x => x.Id);
        b.Property(x => x.CustomerName).HasMaxLength(120);
        b.Property(x => x.CustomerPhone).HasMaxLength(20);
        b.Property(x => x.Name).HasMaxLength(120);
        b.Ignore(x => x.Remaining);
        b.HasIndex(x => new { x.TenantId, x.CustomerPhone });
    }
}

internal sealed class CommissionClosingConfiguration : IEntityTypeConfiguration<CommissionClosing>
{
    public void Configure(EntityTypeBuilder<CommissionClosing> b)
    {
        b.ToTable("commission_closings");
        b.HasKey(x => x.Id);
        b.Property(x => x.ProfessionalName).HasMaxLength(80);
        b.Property(x => x.Total).HasPrecision(18, 2);
        b.HasIndex(x => new { x.TenantId, x.ProfessionalId, x.ClosedAt });
    }
}

internal sealed class CommissionEntryConfiguration : IEntityTypeConfiguration<CommissionEntry>
{
    public void Configure(EntityTypeBuilder<CommissionEntry> b)
    {
        b.ToTable("commissions");
        b.HasKey(x => x.Id);
        b.Property(x => x.Description).HasMaxLength(300);
        b.Property(x => x.BaseAmount).HasPrecision(18, 2);
        b.Property(x => x.Percent).HasPrecision(5, 2);
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.HasIndex(x => new { x.TenantId, x.AppointmentId }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.ProfessionalId, x.At });
    }
}

internal sealed class FormTemplateConfiguration : IEntityTypeConfiguration<FormTemplate>
{
    public void Configure(EntityTypeBuilder<FormTemplate> b)
    {
        b.ToTable("form_templates");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(120);
        b.Property(x => x.ConsentText).HasMaxLength(2000);
        b.Ignore(x => x.Questions);
        b.Ignore(x => x.ServiceItemIds);
        b.Property<List<FormQuestion>>("_questions").HasColumnName("questions").HasJsonConversion();
        b.Property<List<Guid>>("_serviceItemIds").HasColumnName("service_item_ids").HasJsonConversion();
    }
}

/// <summary>Respostas cifradas (AES-GCM) em <c>answers_protected</c>: nunca em texto puro no banco.</summary>
internal sealed class FormResponseConfiguration : IEntityTypeConfiguration<FormResponse>
{
    public void Configure(EntityTypeBuilder<FormResponse> b)
    {
        b.ToTable("form_responses");
        b.HasKey(x => x.Id);
        b.Property(x => x.TemplateName).HasMaxLength(120);
        b.Property(x => x.CustomerName).HasMaxLength(120);
        b.Property(x => x.CustomerPhone).HasMaxLength(20);
        b.Property(x => x.ConsentText).HasMaxLength(2000);
        b.Property(x => x.Source).HasMaxLength(20);
        b.HasIndex(x => new { x.TenantId, x.AppointmentId, x.TemplateId });
        b.HasIndex(x => new { x.TenantId, x.CustomerPhone });
    }
}

internal sealed class ServiceRecordConfiguration : IEntityTypeConfiguration<ServiceRecord>
{
    public void Configure(EntityTypeBuilder<ServiceRecord> b)
    {
        b.ToTable("service_records");
        b.HasKey(x => x.Id);
        b.Property(x => x.CustomerName).HasMaxLength(120);
        b.Property(x => x.CustomerPhone).HasMaxLength(20);
        b.HasIndex(x => new { x.TenantId, x.AppointmentId });
        b.HasIndex(x => new { x.TenantId, x.CustomerPhone });
        b.Ignore(x => x.PhotoFileIds);
        b.Property<List<Guid>>("_photoFileIds").HasColumnName("photo_file_ids").HasJsonConversion();
    }
}

internal sealed class RecordsRepository(SchedulingDbContext db) : IRecordsRepository
{
    public async Task<IReadOnlyList<FormTemplate>> ListTemplatesAsync(CancellationToken cancellationToken) => await db.FormTemplates.ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<FormResponse>> ListResponsesAsync(Guid? appointmentId, string? phone, CancellationToken cancellationToken) =>
        await db.FormResponses.Where(x => (appointmentId == null || x.AppointmentId == appointmentId) && (phone == null || x.CustomerPhone == phone)).Take(500).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ServiceRecord>> ListRecordsAsync(Guid? appointmentId, string? phone, CancellationToken cancellationToken) =>
        await db.ServiceRecords.Where(x => (appointmentId == null || x.AppointmentId == appointmentId) && (phone == null || x.CustomerPhone == phone)).Take(500).ToListAsync(cancellationToken);

    public void Add<T>(T entity)
        where T : class => db.Add(entity);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

internal sealed class ClassSessionConfiguration : IEntityTypeConfiguration<ClassSession>
{
    public void Configure(EntityTypeBuilder<ClassSession> b)
    {
        b.ToTable("class_sessions");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(200);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Ignore(x => x.SpotsLeft);
        b.HasIndex(x => new { x.TenantId, x.StartAt });
    }
}

internal sealed class ClassBookingConfiguration : IEntityTypeConfiguration<ClassBooking>
{
    public void Configure(EntityTypeBuilder<ClassBooking> b)
    {
        b.ToTable("class_bookings");
        b.HasKey(x => x.Id);
        b.Property(x => x.CustomerName).HasMaxLength(120);
        b.Property(x => x.CustomerPhone).HasMaxLength(20);
        b.Property(x => x.Source).HasMaxLength(20);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Ignore(x => x.Holds);
        b.HasIndex(x => new { x.TenantId, x.ClassSessionId });

        // Um celular por aula (fora as reservas canceladas).
        b.HasIndex(x => new { x.TenantId, x.ClassSessionId, x.CustomerPhone }).IsUnique().HasFilter("status <> 'Canceled'");
    }
}

internal sealed class ClassRepository(SchedulingDbContext db) : IClassRepository
{
    public async Task<IReadOnlyList<ClassSession>> ListSessionsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
        await db.ClassSessions.Where(x => x.StartAt < to && x.EndAt > from).Take(1000).ToListAsync(cancellationToken);

    public Task<ClassSession?> GetSessionAsync(Guid id, CancellationToken cancellationToken) => db.ClassSessions.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ClassBooking>> ListBookingsAsync(Guid sessionId, CancellationToken cancellationToken) =>
        await db.ClassBookings.Where(x => x.ClassSessionId == sessionId).ToListAsync(cancellationToken);

    public Task<ClassBooking?> GetBookingAsync(Guid id, CancellationToken cancellationToken) => db.ClassBookings.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, int>> CountWaitlistedAsync(IReadOnlyCollection<Guid> sessionIds, CancellationToken cancellationToken) =>
        await db.ClassBookings.Where(x => sessionIds.Contains(x.ClassSessionId) && x.Status == ClassBookingStatus.Waitlisted)
            .GroupBy(x => x.ClassSessionId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);

    public void Add<T>(T entity)
        where T : class => db.Add(entity);

    public async Task<bool> TrySaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (Exception ex) when (ex is DbUpdateConcurrencyException || Unique(ex))
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }

    private static bool Unique(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
        {
            if (e is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.DeadlockDetected })
            {
                return true;
            }
        }

        return false;
    }
}

internal sealed class ResourceConfiguration : IEntityTypeConfiguration<Resource>
{
    public void Configure(EntityTypeBuilder<Resource> b)
    {
        b.ToTable("resources");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(80);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
    }
}

internal sealed class WaitlistEntryConfiguration : IEntityTypeConfiguration<WaitlistEntry>
{
    public void Configure(EntityTypeBuilder<WaitlistEntry> b)
    {
        b.ToTable("waitlist");
        b.HasKey(x => x.Id);
        b.Property(x => x.CustomerName).HasMaxLength(120);
        b.Property(x => x.CustomerPhone).HasMaxLength(20);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(x => new { x.TenantId, x.Date });
    }
}

internal sealed class WaitlistRepository(SchedulingDbContext db) : IWaitlistRepository
{
    public async Task<IReadOnlyList<WaitlistEntry>> ListAsync(DateOnly? date, CancellationToken cancellationToken) =>
        await db.Waitlist.Where(x => date == null || x.Date == date).OrderBy(x => x.RequestedAt).Take(500).ToListAsync(cancellationToken);

    public Task<WaitlistEntry?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Waitlist.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

    public void Add(WaitlistEntry entry) => db.Add(entry);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

internal sealed class SchedulingRepository(SchedulingDbContext db) : ISchedulingRepository
{
    private static readonly AppointmentStatus[] Inactive = [AppointmentStatus.Canceled, AppointmentStatus.NoShow, AppointmentStatus.Expired];

    public Task<SchedulingSettings?> GetSettingsAsync(CancellationToken cancellationToken) => db.Settings.FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<Professional>> ListProfessionalsAsync(CancellationToken cancellationToken) => await db.Professionals.ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<BookableService>> ListServicesAsync(CancellationToken cancellationToken) => await db.Services.ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Resource>> ListResourcesAsync(CancellationToken cancellationToken) => await db.Resources.ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ScheduleBlock>> ListBlocksAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
        await db.Blocks.Where(x => x.StartAt < to && x.EndAt > from).ToListAsync(cancellationToken);

    public Task<ScheduleBlock?> GetBlockAsync(Guid id, CancellationToken cancellationToken) => db.Blocks.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Appointment>> ListAppointmentsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
        await db.Appointments.Where(x => x.StartAt < to && x.BlockedUntil > from).Take(2000).ToListAsync(cancellationToken);

    public Task<Appointment?> GetAppointmentAsync(Guid id, CancellationToken cancellationToken) => db.Appointments.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Appointment>> ListByCustomerAsync(Guid customerId, string? phone, int take, CancellationToken cancellationToken) =>
        await db.Appointments.AsNoTracking().Where(x => x.CustomerId == customerId || (phone != null && x.CustomerPhone == phone)).OrderByDescending(x => x.StartAt).Take(take).ToListAsync(cancellationToken);

    public Task<Appointment?> GetAppointmentByTokenAsync(string token, CancellationToken cancellationToken) => db.Appointments.SingleOrDefaultAsync(x => x.Token == token, cancellationToken);

    public async Task ExpirePendingAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var overdue = await db.Appointments.Where(x => x.Status == AppointmentStatus.Pending && x.ExpiresAt < now).ToListAsync(cancellationToken);
        if (overdue.Count == 0)
        {
            return;
        }

        overdue.ForEach(a => a.Expire(now));
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> TrySaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (Exception ex) when (LostTheRace(ex))
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }

    /// <summary>
    /// Outro agendamento ganhou o intervalo: violação do EXCLUDE ou, com duas inserções conflitantes ao mesmo tempo nas
    /// duas restrições (profissional e recurso), deadlock — o Postgres aborta uma e a outra grava. A estratégia de
    /// repetição do EF pode embrulhar o erro, então a cadeia inteira é examinada.
    /// </summary>
    private static bool LostTheRace(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
        {
            if (e is PostgresException { SqlState: PostgresErrorCodes.ExclusionViolation or PostgresErrorCodes.DeadlockDetected })
            {
                return true;
            }
        }

        return false;
    }

    public Task<int> CountNoShowsAsync(string phone, CancellationToken cancellationToken) =>
        db.Appointments.CountAsync(x => x.CustomerPhone == phone && x.Status == AppointmentStatus.NoShow, cancellationToken);

    public async Task<IReadOnlyList<PackageBalance>> ListPackagesAsync(string? phone, CancellationToken cancellationToken) =>
        await db.Packages.Where(x => phone == null || x.CustomerPhone == phone).OrderBy(x => x.CustomerName).Take(500).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<CommissionEntry>> ListCommissionsAsync(Guid? professionalId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
        await db.Commissions.Where(x => (professionalId == null || x.ProfessionalId == professionalId) && x.At >= from && x.At < to).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<CommissionClosing>> ListClosingsAsync(Guid? professionalId, CancellationToken cancellationToken) =>
        await db.CommissionClosings.Where(x => professionalId == null || x.ProfessionalId == professionalId).OrderByDescending(x => x.ClosedAt).Take(200).ToListAsync(cancellationToken);

    public void Add<T>(T entity)
        where T : class => db.Add(entity);

    public void Remove<T>(T entity)
        where T : class => db.Remove(entity);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    internal static IReadOnlyList<AppointmentStatus> InactiveStatuses => Inactive;
}

internal sealed class SchedulingDesignFactory : IDesignTimeDbContextFactory<SchedulingDbContext>
{
    public SchedulingDbContext CreateDbContext(string[] args)
    {
        var services = new ServiceCollection().AddOrbeInfrastructure().BuildServiceProvider();
        var options = new DbContextOptionsBuilder<SchedulingDbContext>()
            .UseNpgsql("Host=localhost;Database=orbe", o => o.MigrationsHistoryTable("__ef_migrations_history", SchedulingModuleInfo.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        return new SchedulingDbContext(options, services);
    }
}

public sealed record AppointmentStatusRequest(string Action, string? Reason);

public sealed record RescheduleRequest(Guid? ProfessionalId, DateTimeOffset StartAt);

public sealed record PublicRescheduleRequest(DateTimeOffset StartAt);

public sealed record FormAnswersRequest(IReadOnlyDictionary<string, string>? Answers, bool ConsentAccepted);

public sealed record ServiceRecordRequest(string? Notes, IReadOnlyList<Guid>? PhotoFileIds = null);

public sealed record ClassBookingRequest(string CustomerName, string CustomerPhone);

public sealed record PublicWaitlistRequest(string CustomerName, string CustomerPhone, Guid ServiceItemId, Guid? ProfessionalId, DateOnly Date);

public sealed record CompleteRequest(bool UsePackage, IReadOnlyList<CompletePayment>? Payments);

public sealed class SchedulingModule : IModule, IModuleMigrator
{
    public string Code => SchedulingModuleInfo.Code;

    public bool IsCore => true;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<SchedulingDbContext>(SchedulingModuleInfo.Schema, sp => sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString);
        services.AddScoped<ISchedulingRepository, SchedulingRepository>();
        services.AddScoped<SchedulingSettingsProvider>();
        services.AddScoped<ServicePricing>();
        services.AddScoped<SlotFinder>();
        services.AddScoped<Booker>();
        services.AddScoped<IWaitlistRepository, WaitlistRepository>();
        services.AddScoped<WaitlistNotifier>();
        services.AddScoped<IClassRepository, ClassRepository>();
        services.AddScoped<ClassBooker>();
        services.AddScoped<ClassSpotReleaser>();
        services.AddScoped<IRecordsRepository, RecordsRepository>();
        services.AddScoped<SensitiveRecords>();
        services.AddScoped<FormSubmitter>();
        services.AddScoped<MyProfessional>();
        services.AddScoped<ISchedulingQueries, SchedulingQueries>();
        services.AddScoped<ITenantRoutine, AppointmentRemindersRoutine>();
        services.AddHandlersFromAssembly(typeof(ISchedulingRepository).Assembly);
        if (configuration.GetValue("Outbox:Enabled", true))
        {
            services.AddSingleton<IHostedService, OutboxProcessor<SchedulingDbContext>>();
        }
    }

    public async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        await services.GetRequiredService<SchedulingDbContext>().Database.MigrateAsync(cancellationToken);

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        var g = api.MapGroup("/scheduling").WithTags("Scheduling");
        const string Read = SchedulingPermissions.AppointmentsRead;
        const string Write = SchedulingPermissions.AppointmentsWrite;
        const string Manage = SchedulingPermissions.SettingsManage;

        g.MapGet("/settings", async (IDispatcher d, CancellationToken ct) => (await d.Send(new GetSchedulingSettingsQuery(), ct)).ToHttp())
            .RequirePermission(Read).Produces<SchedulingSettingsDto>().WithName("GetSchedulingSettings");
        g.MapPut("/settings", async (UpdateSchedulingSettingsCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(Manage).Produces<SchedulingSettingsDto>().ProducesValidationProblem().WithName("UpdateSchedulingSettings");

        g.MapGet("/professionals", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ListProfessionalsQuery(), ct)).ToHttp())
            .RequirePermission(Read).Produces<IReadOnlyList<ProfessionalDto>>().WithName("ListProfessionals");
        g.MapPost("/professionals", async (SaveProfessionalCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = null }, ct)).ToHttp())
            .RequirePermission(Manage).Produces<ProfessionalDto>().ProducesValidationProblem().WithName("CreateProfessional");
        g.MapPut("/professionals/{id:guid}", async (Guid id, SaveProfessionalCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = id }, ct)).ToHttp())
            .RequirePermission(Manage).Produces<ProfessionalDto>().ProducesValidationProblem().WithName("UpdateProfessional");

        g.MapGet("/services", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ListBookableServicesQuery(), ct)).ToHttp())
            .RequirePermission(Read).Produces<IReadOnlyList<BookableServiceDto>>().WithName("ListBookableServices");
        g.MapPut("/services", async (SaveBookableServiceCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(Manage).Produces<BookableServiceDto>().ProducesValidationProblem().WithName("SaveBookableService");

        g.MapGet("/blocks", async (DateTimeOffset from, DateTimeOffset to, IDispatcher d, CancellationToken ct) => (await d.Send(new ListBlocksQuery(from, to), ct)).ToHttp())
            .RequirePermission(Read).Produces<IReadOnlyList<ScheduleBlockDto>>().WithName("ListScheduleBlocks");
        g.MapPost("/blocks", async (CreateBlockCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(Write).Produces<ScheduleBlockDto>().ProducesValidationProblem().WithName("CreateScheduleBlock");
        g.MapDelete("/blocks/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new DeleteBlockCommand(id), ct)).ToHttp())
            .RequirePermission(Write).Produces(StatusCodes.Status204NoContent).WithName("DeleteScheduleBlock");

        g.MapGet("/slots", async (Guid serviceItemId, Guid? professionalId, DateOnly date, Guid? variantId, IDispatcher d, CancellationToken ct) => (await d.Send(new GetSlotsQuery(serviceItemId, professionalId, date, false, variantId), ct)).ToHttp())
            .RequirePermission(Read).Produces<IReadOnlyList<SlotDto>>().WithName("GetSchedulingSlots");
        g.MapGet("/calendar", async (DateTimeOffset from, DateTimeOffset to, Guid? professionalId, IDispatcher d, CancellationToken ct) => (await d.Send(new GetCalendarQuery(from, to, professionalId), ct)).ToHttp())
            .RequirePermission(Read).Produces<IReadOnlyList<AppointmentDto>>().WithName("GetSchedulingCalendar");
        g.MapGet("/appointments/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new GetAppointmentQuery(id), ct)).ToHttp())
            .RequirePermission(Read).Produces<AppointmentDto>().WithName("GetAppointment");
        g.MapPost("/appointments", async (CreateAppointmentCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(Write).Produces<AppointmentDto>().ProducesValidationProblem().WithName("CreateAppointment");
        g.MapPost("/appointments/{id:guid}/reschedule", async (Guid id, RescheduleRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new RescheduleAppointmentCommand(id, body.ProfessionalId, body.StartAt), ct)).ToHttp())
            .RequirePermission(Write).Produces<AppointmentDto>().WithName("RescheduleAppointment");
        g.MapPost("/appointments/{id:guid}/status", async (Guid id, AppointmentStatusRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new ChangeAppointmentStatusCommand(id, body.Action, body.Reason), ct)).ToHttp())
            .RequirePermission(Write).Produces<AppointmentDto>().WithName("ChangeAppointmentStatus");
        g.MapPost("/appointments/{id:guid}/complete", async (Guid id, CompleteRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new CompleteAppointmentCommand(id, body.UsePackage, body.Payments), ct)).ToHttp())
            .RequirePermission(Write).Produces<AppointmentDto>().ProducesValidationProblem().WithName("CompleteAppointment");

        g.MapGet("/packages", async (string? phone, IDispatcher d, CancellationToken ct) => (await d.Send(new ListPackagesQuery(phone), ct)).ToHttp())
            .RequirePermission(Read).Produces<IReadOnlyList<PackageBalanceDto>>().WithName("ListServicePackages");
        g.MapPost("/packages", async (CreatePackageCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(Manage).Produces<PackageBalanceDto>().ProducesValidationProblem().WithName("CreateServicePackage");
        g.MapGet("/commissions", async (Guid? professionalId, DateOnly from, DateOnly to, IDispatcher d, CancellationToken ct) => (await d.Send(new GetCommissionStatementQuery(professionalId, from, to), ct)).ToHttp())
            .RequirePermission(SchedulingPermissions.CommissionsRead).Produces<CommissionStatementDto>().WithName("GetCommissionStatement");

        // Salas e equipamentos (F9-BE-01).
        g.MapGet("/resources", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ListResourcesQuery(), ct)).ToHttp())
            .RequirePermission(Read).Produces<IReadOnlyList<ResourceDto>>().WithName("ListSchedulingResources");
        g.MapPost("/resources", async (SaveResourceCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = null }, ct)).ToHttp())
            .RequirePermission(Manage).Produces<ResourceDto>().ProducesValidationProblem().WithName("CreateSchedulingResource");
        g.MapPut("/resources/{id:guid}", async (Guid id, SaveResourceCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = id }, ct)).ToHttp())
            .RequirePermission(Manage).Produces<ResourceDto>().ProducesValidationProblem().WithName("UpdateSchedulingResource");

        // Fichas/anamnese e evolução (F9-BE-10): dados sensíveis, permissão própria e leitura auditada.
        const string RecordsRead = SchedulingPermissions.RecordsRead;
        const string RecordsWrite = SchedulingPermissions.RecordsWrite;
        g.MapGet("/forms", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ListFormTemplatesQuery(), ct)).ToHttp())
            .RequirePermission(Read).Produces<IReadOnlyList<FormTemplateDto>>().WithName("ListFormTemplates");
        g.MapPost("/forms", async (SaveFormTemplateCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = null }, ct)).ToHttp())
            .RequirePermission(Manage).Produces<FormTemplateDto>().ProducesValidationProblem().WithName("CreateFormTemplate");
        g.MapPut("/forms/{id:guid}", async (Guid id, SaveFormTemplateCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = id }, ct)).ToHttp())
            .RequirePermission(Manage).Produces<FormTemplateDto>().ProducesValidationProblem().WithName("UpdateFormTemplate");
        g.MapGet("/appointments/{id:guid}/forms", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new GetAppointmentFormsQuery(id), ct)).ToHttp())
            .RequirePermission(RecordsRead).Produces<AppointmentFormsDto>().WithName("GetAppointmentForms");
        g.MapPost("/appointments/{id:guid}/forms/{templateId:guid}", async (Guid id, Guid templateId, FormAnswersRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new SubmitAppointmentFormCommand(id, templateId, body.Answers, body.ConsentAccepted), ct)).ToHttp())
            .RequirePermission(RecordsWrite).Produces(StatusCodes.Status204NoContent).ProducesValidationProblem().WithName("SubmitAppointmentForm");
        g.MapGet("/appointments/{id:guid}/records", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new ListServiceRecordsQuery(id), ct)).ToHttp())
            .RequirePermission(RecordsRead).Produces<IReadOnlyList<ServiceRecordDto>>().WithName("ListServiceRecords");
        g.MapPost("/appointments/{id:guid}/records", async (Guid id, ServiceRecordRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new AddServiceRecordCommand(id, body.Notes, body.PhotoFileIds), ct)).ToHttp())
            .RequirePermission(RecordsWrite).Produces<ServiceRecordDto>().ProducesValidationProblem().WithName("AddServiceRecord");
        g.MapGet("/records", async (string phone, IDispatcher d, CancellationToken ct) => (await d.Send(new GetCustomerRecordsQuery(phone), ct)).ToHttp())
            .RequirePermission(RecordsRead).Produces<CustomerRecordsDto>().WithName("GetCustomerRecords");

        // Lembretes por WhatsApp (F9-BE-09): um por agendamento, com o link da reserva.
        g.MapPost("/reminders", async (SendRemindersCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(Write).Produces<RemindersResultDto>().WithName("SendAppointmentReminders");

        // Fechamento de comissões (F9-BE-08): vira conta a pagar no Financeiro.
        g.MapPost("/commissions/close", async (CloseCommissionsCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(Manage).Produces<CommissionClosingDto>().ProducesValidationProblem().WithName("CloseCommissions");
        g.MapGet("/commissions/closings", async (Guid? professionalId, IDispatcher d, CancellationToken ct) => (await d.Send(new ListCommissionClosingsQuery(professionalId), ct)).ToHttp())
            .RequirePermission(SchedulingPermissions.CommissionsRead).Produces<IReadOnlyList<CommissionClosingDto>>().WithName("ListCommissionClosings");

        // App do profissional (F9-FE-07): só o que é dele.
        const string OwnRead = SchedulingPermissions.OwnRead;
        const string OwnRecords = SchedulingPermissions.OwnRecords;
        g.MapGet("/me", async (IDispatcher d, CancellationToken ct) => (await d.Send(new GetMyProfessionalQuery(), ct)).ToHttp())
            .RequirePermission(OwnRead).Produces<MyProfessionalDto>().ProducesProblem(StatusCodes.Status404NotFound).WithName("GetMyProfessional");
        g.MapGet("/me/calendar", async (DateTimeOffset from, DateTimeOffset to, IDispatcher d, CancellationToken ct) => (await d.Send(new GetMyCalendarQuery(from, to), ct)).ToHttp())
            .RequirePermission(OwnRead).Produces<IReadOnlyList<AppointmentDto>>().WithName("GetMyCalendar");
        g.MapPost("/me/appointments/{id:guid}/status", async (Guid id, AppointmentStatusRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new ChangeMyAppointmentStatusCommand(id, body.Action), ct)).ToHttp())
            .RequirePermission(OwnRead).Produces<AppointmentDto>().WithName("ChangeMyAppointmentStatus");
        g.MapGet("/me/appointments/{id:guid}/forms", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new GetMyAppointmentFormsQuery(id), ct)).ToHttp())
            .RequirePermission(OwnRecords).Produces<AppointmentFormsDto>().WithName("GetMyAppointmentForms");
        g.MapGet("/me/appointments/{id:guid}/records", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new ListMyServiceRecordsQuery(id), ct)).ToHttp())
            .RequirePermission(OwnRecords).Produces<IReadOnlyList<ServiceRecordDto>>().WithName("ListMyServiceRecords");
        g.MapPost("/me/appointments/{id:guid}/records", async (Guid id, ServiceRecordRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new AddMyServiceRecordCommand(id, body.Notes, body.PhotoFileIds), ct)).ToHttp())
            .RequirePermission(OwnRecords).Produces<ServiceRecordDto>().ProducesValidationProblem().WithName("AddMyServiceRecord");
        g.MapGet("/me/commissions", async (DateOnly from, DateOnly to, IDispatcher d, CancellationToken ct) => (await d.Send(new GetMyCommissionsQuery(from, to), ct)).ToHttp())
            .RequirePermission(OwnRead).Produces<CommissionStatementDto>().WithName("GetMyCommissions");

        // Turmas / aulas coletivas (F9-BE-11).
        g.MapGet("/classes", async (DateTimeOffset from, DateTimeOffset to, IDispatcher d, CancellationToken ct) => (await d.Send(new ListClassSessionsQuery(from, to), ct)).ToHttp())
            .RequirePermission(Read).Produces<IReadOnlyList<ClassSessionDto>>().WithName("ListClassSessions");
        g.MapPost("/classes", async (CreateClassSessionsCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(Manage).Produces<CreatedClassesDto>().ProducesValidationProblem().WithName("CreateClassSessions");
        g.MapPost("/classes/{id:guid}/cancel", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new CancelClassSessionCommand(id), ct)).ToHttp())
            .RequirePermission(Manage).Produces<ClassSessionDto>().WithName("CancelClassSession");
        g.MapGet("/classes/{id:guid}/bookings", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new ListClassBookingsQuery(id), ct)).ToHttp())
            .RequirePermission(Read).Produces<IReadOnlyList<ClassBookingDto>>().WithName("ListClassBookings");
        g.MapPost("/classes/{id:guid}/bookings", async (Guid id, ClassBookingRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new BookClassCommand(id, body.CustomerName, body.CustomerPhone), ct)).ToHttp())
            .RequirePermission(Write).Produces<ClassBookingDto>().ProducesValidationProblem().WithName("BookClass");
        g.MapPost("/class-bookings/{id:guid}/check-in", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new CheckInClassBookingCommand(id), ct)).ToHttp())
            .RequirePermission(Write).Produces<ClassBookingDto>().WithName("CheckInClassBooking");
        g.MapPost("/class-bookings/{id:guid}/cancel", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new CancelClassBookingCommand(id), ct)).ToHttp())
            .RequirePermission(Write).Produces<ClassBookingDto>().WithName("CancelClassBooking");

        // Recorrência e lista de espera (F9-BE-06).
        g.MapPost("/appointments/recurring", async (CreateRecurringAppointmentsCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(Write).Produces<RecurringResultDto>().ProducesValidationProblem().WithName("CreateRecurringAppointments");
        g.MapGet("/waitlist", async (DateOnly? date, IDispatcher d, CancellationToken ct) => (await d.Send(new ListWaitlistQuery(date), ct)).ToHttp())
            .RequirePermission(Read).Produces<IReadOnlyList<WaitlistEntryDto>>().WithName("ListWaitlist");
        g.MapPost("/waitlist", async (AddToWaitlistCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Online = false }, ct)).ToHttp())
            .RequirePermission(Write).Produces<WaitlistEntryDto>().ProducesValidationProblem().WithName("AddToWaitlist");
        g.MapDelete("/waitlist/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new RemoveFromWaitlistCommand(id), ct)).ToHttp())
            .RequirePermission(Write).Produces(StatusCodes.Status204NoContent).WithName("RemoveFromWaitlist");

        // Público (agendamento online): empresa pelo domínio; reserva pelo link secreto.
        var pub = api.MapGroup("/public/booking").WithTags("Scheduling - Public").AllowAnonymous();
        pub.MapGet("/services", async (IDispatcher d, CancellationToken ct) => (await d.Send(new GetPublicBookingServicesQuery(), ct)).ToHttp())
            .Produces<IReadOnlyList<PublicBookingServiceDto>>().WithName("GetPublicBookingServices");
        pub.MapGet("/professionals", async (Guid serviceId, IDispatcher d, CancellationToken ct) => (await d.Send(new GetPublicProfessionalsQuery(serviceId), ct)).ToHttp())
            .Produces<IReadOnlyList<PublicProfessionalDto>>().WithName("GetPublicBookingProfessionals");
        pub.MapGet("/slots", async (Guid serviceId, Guid? professionalId, DateOnly date, Guid? variantId, IDispatcher d, CancellationToken ct) => (await d.Send(new GetSlotsQuery(serviceId, professionalId, date, true, variantId), ct)).ToHttp())
            .Produces<IReadOnlyList<SlotDto>>().WithName("GetPublicBookingSlots");
        pub.MapPost("/appointments", async (PlacePublicAppointmentCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .Produces<PublicAppointmentDto>().ProducesValidationProblem().WithName("PlacePublicAppointment");
        pub.MapGet("/appointments/{token}", async (string token, IDispatcher d, CancellationToken ct) => (await d.Send(new GetPublicAppointmentQuery(token), ct)).ToHttp())
            .Produces<PublicAppointmentDto>().ProducesProblem(StatusCodes.Status404NotFound).WithName("GetPublicAppointment");
        pub.MapPost("/appointments/{token}/confirm", async (string token, IDispatcher d, CancellationToken ct) => (await d.Send(new PublicAppointmentActionCommand(token, "confirm"), ct)).ToHttp())
            .Produces<PublicAppointmentDto>().WithName("ConfirmPublicAppointment");
        pub.MapPost("/appointments/{token}/cancel", async (string token, IDispatcher d, CancellationToken ct) => (await d.Send(new PublicAppointmentActionCommand(token, "cancel"), ct)).ToHttp())
            .Produces<PublicAppointmentDto>().WithName("CancelPublicAppointment");
        pub.MapPost("/appointments/{token}/reschedule", async (string token, PublicRescheduleRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new PublicRescheduleCommand(token, body.StartAt), ct)).ToHttp())
            .Produces<PublicAppointmentDto>().ProducesValidationProblem().WithName("ReschedulePublicAppointment");
        pub.MapGet("/appointments/{token}/forms", async (string token, IDispatcher d, CancellationToken ct) => (await d.Send(new GetPublicAppointmentFormsQuery(token), ct)).ToHttp())
            .Produces<IReadOnlyList<PublicFormDto>>().ProducesProblem(StatusCodes.Status404NotFound).WithName("GetPublicAppointmentForms");
        pub.MapPost("/appointments/{token}/forms/{templateId:guid}", async (string token, Guid templateId, FormAnswersRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new SubmitPublicFormCommand(token, templateId, body.Answers, body.ConsentAccepted), ct)).ToHttp())
            .Produces(StatusCodes.Status204NoContent).ProducesValidationProblem().WithName("SubmitPublicAppointmentForm");
        pub.MapGet("/classes", async (IDispatcher d, CancellationToken ct) => (await d.Send(new GetPublicClassesQuery(), ct)).ToHttp())
            .Produces<IReadOnlyList<PublicClassDto>>().WithName("GetPublicClasses");
        pub.MapPost("/classes/{id:guid}/bookings", async (Guid id, ClassBookingRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new BookPublicClassCommand(id, body.CustomerName, body.CustomerPhone), ct)).ToHttp())
            .Produces<PublicClassBookingDto>().ProducesValidationProblem().WithName("BookPublicClass");
        pub.MapPost("/waitlist", async (PublicWaitlistRequest body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new AddToWaitlistCommand(body.CustomerName, body.CustomerPhone, body.ServiceItemId, body.ProfessionalId, body.Date, Online: true), ct)) is { IsFailure: true } failed ? ResultExtensions.Problem(failed.Error) : Results.NoContent())
            .Produces(StatusCodes.Status204NoContent).ProducesValidationProblem().WithName("JoinPublicWaitlist");
    }
}
