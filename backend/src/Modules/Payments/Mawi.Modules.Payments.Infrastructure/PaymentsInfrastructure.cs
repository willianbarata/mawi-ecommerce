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
using Mawi.Application;
using Mawi.Application.Abstractions;
using Mawi.Application.Messaging;
using Mawi.Infrastructure;
using Mawi.Infrastructure.Outbox;
using Mawi.Infrastructure.Persistence;
using Mawi.Modules.Payments.Application;
using Mawi.Modules.Payments.Contracts;
using Mawi.Modules.Payments.Domain;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.Time;
using Mawi.Web.Auth;
using Mawi.Web.Http;
using Mawi.Web.Modules;

namespace Mawi.Modules.Payments.Infrastructure;

public sealed class PaymentsDbContext(DbContextOptions<PaymentsDbContext> options, IServiceProvider services) : ModuleDbContext(options, services)
{
    public override string Schema => PaymentsModuleInfo.Schema;

    public DbSet<Charge> Charges => Set<Charge>();

    public DbSet<PaymentWebhookInbox> WebhookInboxes => Set<PaymentWebhookInbox>();

    public DbSet<PaymentLink> PaymentLinks => Set<PaymentLink>();

    /// <summary>Índice global slug → empresa (sem RLS — ADR-008).</summary>
    public DbSet<PaymentLinkSlug> LinkSlugs => Set<PaymentLinkSlug>();

    public DbSet<PaymentChannelConfig> ChannelConfigs => Set<PaymentChannelConfig>();

    public DbSet<PaymentAccount> Accounts => Set<PaymentAccount>();

    public DbSet<PaymentOAuthState> OAuthStates => Set<PaymentOAuthState>();

    /// <summary>Índice global cobrança → empresa (sem RLS — ADR-008).</summary>
    public DbSet<ChargeIndex> ChargeIndex => Set<ChargeIndex>();
}

internal sealed class ChargeConfiguration : IEntityTypeConfiguration<Charge>
{
    public void Configure(EntityTypeBuilder<Charge> b)
    {
        b.ToTable("charges");
        b.HasKey(x => x.Id);
        b.Property(x => x.Method).HasMaxLength(20);
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Provider).HasMaxLength(30);
        b.Property(x => x.ProviderChargeId).HasMaxLength(80);
        b.Property(x => x.TxId).HasMaxLength(35);
        b.Property(x => x.PixCode).HasMaxLength(512);
        b.HasIndex(x => new { x.TenantId, x.OrderId });

        // RN-PAY-11: no máximo uma cobrança em aberto por pedido, mesmo com dois cliques simultâneos.
        b.HasIndex(x => x.OrderId).IsUnique().HasFilter("status = 'Pending'");
        b.HasIndex(x => new { x.Provider, x.ProviderChargeId });
    }
}

internal sealed class PaymentAccountConfiguration : IEntityTypeConfiguration<PaymentAccount>
{
    public void Configure(EntityTypeBuilder<PaymentAccount> b)
    {
        b.ToTable("payment_accounts");
        b.HasKey(x => x.Id);
        b.Property(x => x.Provider).HasMaxLength(30);
        b.Property(x => x.ExternalUserId).HasMaxLength(60);
        b.Property(x => x.PublicKey).HasMaxLength(200);
        b.Property(x => x.AccessTokenCipher).HasMaxLength(2000);
        b.Property(x => x.RefreshTokenCipher).HasMaxLength(2000);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(x => new { x.TenantId, x.Provider }).IsUnique();
    }
}

internal sealed class PaymentOAuthStateConfiguration : IEntityTypeConfiguration<PaymentOAuthState>
{
    public void Configure(EntityTypeBuilder<PaymentOAuthState> b)
    {
        b.ToTable("oauth_states");
        b.HasKey(x => x.Id);
        b.Property(x => x.StateHash).HasMaxLength(64);
        b.Property(x => x.VerifierCipher).HasMaxLength(500);
        b.HasIndex(x => x.StateHash).IsUnique();
    }
}

internal sealed class ChargeIndexConfiguration : IEntityTypeConfiguration<ChargeIndex>
{
    public void Configure(EntityTypeBuilder<ChargeIndex> b)
    {
        b.ToTable("charge_index");
        b.HasKey(x => x.ChargeId);
    }
}

internal sealed class PaymentWebhookInboxConfiguration : IEntityTypeConfiguration<PaymentWebhookInbox>
{
    public void Configure(EntityTypeBuilder<PaymentWebhookInbox> b)
    {
        b.ToTable("webhook_inbox");
        b.HasKey(x => x.Id);
        b.Property(x => x.Provider).HasMaxLength(30);
        b.Property(x => x.ProviderEventId).HasMaxLength(100);
        b.Property(x => x.EventType).HasMaxLength(80);
        b.Property(x => x.Payload).HasColumnType("text");
        b.HasIndex(x => new { x.Provider, x.ProviderEventId }).IsUnique();
    }
}

internal sealed class PaymentLinkConfiguration : IEntityTypeConfiguration<PaymentLink>
{
    public void Configure(EntityTypeBuilder<PaymentLink> b)
    {
        b.ToTable("payment_links");
        b.HasKey(x => x.Id);
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.Property(x => x.Title).HasMaxLength(150);
        b.Property(x => x.Description).HasMaxLength(500);
        b.Property(x => x.Slug).HasMaxLength(50);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.HasIndex(x => x.Slug).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.OrderId });
    }
}

internal sealed class PaymentChannelConfigConfiguration : IEntityTypeConfiguration<PaymentChannelConfig>
{
    public void Configure(EntityTypeBuilder<PaymentChannelConfig> b)
    {
        b.ToTable("channel_configs");
        b.HasKey(x => x.Id);
        b.Property(x => x.Channel).HasMaxLength(40).IsRequired();
        b.Property(x => x.PixDiscountPercent).HasPrecision(5, 2);
        b.Property(x => x.MonthlyInterestRate).HasPrecision(5, 2);
        b.Property(x => x.MinInstallmentAmount).HasPrecision(18, 2);
        b.Property(x => x.BoletoDiscountPercent).HasPrecision(5, 2);
        b.HasIndex(x => new { x.TenantId, x.Channel }).IsUnique();
    }
}

internal sealed class PaymentsDbContextDesignFactory : IDesignTimeDbContextFactory<PaymentsDbContext>
{
    public PaymentsDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<PaymentsDbContext>()
            .UseNpgsql("Host=localhost;Database=mawi", o => o.MigrationsHistoryTable("__ef_migrations_history", PaymentsModuleInfo.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        return new PaymentsDbContext(options, new ServiceCollection().AddMawiInfrastructure().BuildServiceProvider());
    }
}

internal sealed class ChargeRepository(PaymentsDbContext db) : IChargeRepository
{
    public Task<Charge?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Charges.SingleOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Charge>> ListPendingByOrderAsync(Guid orderId, CancellationToken cancellationToken) =>
        await db.Charges.Where(c => c.OrderId == orderId && c.Status == ChargeStatus.Pending)
            .OrderByDescending(c => c.CreatedOn).ToListAsync(cancellationToken);

    public async Task<Result<T>> WithLockAsync<T>(Guid id, Func<Charge, Task<Result<T>>> work, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, cancellationToken);
        var charge = await db.Charges
            .FromSqlInterpolated($"SELECT c.*, c.xmin FROM payments.charges c WHERE c.id = {id} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken);
        if (charge is null)
        {
            return PaymentErrors.NotFound;
        }

        // Já lida neste escopo: recarrega, porque outro processo pode ter confirmado enquanto esperávamos a trava.
        await db.Entry(charge).ReloadAsync(cancellationToken);
        var result = await work(charge);
        if (result.IsSuccess)
        {
            await transaction.CommitAsync(cancellationToken);
            return result;
        }

        await transaction.RollbackAsync(cancellationToken);
        await db.Entry(charge).ReloadAsync(cancellationToken);
        return result;
    }

    public async Task<IReadOnlyList<Charge>> FindPendingOlderThanAsync(DateTimeOffset threshold, CancellationToken cancellationToken) =>
        await db.Charges.Where(c => c.Status == ChargeStatus.Pending && c.CreatedOn <= threshold)
            .OrderBy(c => c.CreatedOn)
            .Take(50)
            .ToListAsync(cancellationToken);

    public async Task<Guid?> FindTenantAsync(Guid chargeId, CancellationToken cancellationToken) =>
        await db.ChargeIndex.AsNoTracking().Where(x => x.ChargeId == chargeId).Select(x => (Guid?)x.TenantId).FirstOrDefaultAsync(cancellationToken);

    public async Task<bool> TryAddAsync(Charge charge, CancellationToken cancellationToken)
    {
        var index = new ChargeIndex(charge.Id, charge.TenantId);
        db.Charges.Add(charge);
        db.ChargeIndex.Add(index);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
        {
            db.Entry(charge).State = EntityState.Detached;
            db.Entry(index).State = EntityState.Detached;
            return false;
        }
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

internal sealed class PaymentWebhookInboxRepository(PaymentsDbContext db) : IPaymentWebhookInboxRepository
{
    public Task<bool> ExistsAsync(string provider, string providerEventId, CancellationToken cancellationToken) =>
        db.WebhookInboxes.AnyAsync(x => x.Provider == provider && x.ProviderEventId == providerEventId, cancellationToken);

    public void Add(PaymentWebhookInbox inbox) => db.WebhookInboxes.Add(inbox);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

internal sealed class PaymentLinkRepository(PaymentsDbContext db) : IPaymentLinkRepository
{
    public Task<PaymentLink?> GetByIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.PaymentLinks.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

    // Tenant já definido pelo índice de slugs: a consulta respeita o filtro e o RLS normalmente.
    public Task<PaymentLink?> GetBySlugAsync(string slug, CancellationToken cancellationToken) =>
        db.PaymentLinks.SingleOrDefaultAsync(x => x.Slug == slug, cancellationToken);

    public async Task<Guid?> FindTenantBySlugAsync(string slug, CancellationToken cancellationToken) =>
        await db.LinkSlugs.AsNoTracking().Where(x => x.Slug == slug).Select(x => (Guid?)x.TenantId).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<PaymentLink>> ListByOrderAsync(Guid orderId, CancellationToken cancellationToken) =>
        await db.PaymentLinks.Where(x => x.OrderId == orderId).OrderByDescending(x => x.CreatedAt).ToListAsync(cancellationToken);

    public void Add(PaymentLink link)
    {
        db.PaymentLinks.Add(link);
        db.LinkSlugs.Add(new PaymentLinkSlug(link.Slug, link.TenantId));
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

internal sealed class PaymentLinkSlugConfiguration : IEntityTypeConfiguration<PaymentLinkSlug>
{
    public void Configure(EntityTypeBuilder<PaymentLinkSlug> b)
    {
        b.ToTable("payment_link_slugs");
        b.HasKey(x => x.Slug);
        b.Property(x => x.Slug).HasMaxLength(40);
    }
}

internal sealed class PaymentChannelConfigRepository(PaymentsDbContext db) : IPaymentChannelConfigRepository
{
    public Task<PaymentChannelConfig?> GetByChannelAsync(string channel, CancellationToken cancellationToken) =>
        db.ChannelConfigs.SingleOrDefaultAsync(x => x.Channel == channel, cancellationToken);

    public async Task<IReadOnlyList<PaymentChannelConfig>> ListAsync(CancellationToken cancellationToken) =>
        await db.ChannelConfigs.OrderBy(x => x.Channel).ToListAsync(cancellationToken);

    public void Add(PaymentChannelConfig config) => db.ChannelConfigs.Add(config);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

public sealed class SimulatedGatewayOptions
{
    /// <summary>Vazio = ligado fora de produção. Ligar em produção impede a aplicação de iniciar (RN-PAY-07).</summary>
    public bool? Enabled { get; set; }

    public string PixKey { get; set; } = "pagamentos@mawi.test";

    public string MerchantName { get; set; } = "MAWI TESTE";

    public string MerchantCity { get; set; } = "SAO PAULO";
}

internal sealed class SimulatedPaymentGateway(IOptions<SimulatedGatewayOptions> options) : IPaymentGateway
{
    public string Name => "simulated";

    public bool SupportsSimulation => true;

    public Task<Result<GatewayPix>> CreatePixAsync(Charge charge, GatewayPayer payer, CancellationToken cancellationToken)
    {
        var o = options.Value;
        var code = PixBrCode.Build(o.PixKey, o.MerchantName, o.MerchantCity, charge.Amount, charge.TxId);
        return Task.FromResult(Result.Success(new GatewayPix($"sim_{charge.TxId}", code)));
    }

    // Sem confirmação pelo botão "simular", a cobrança continua como está.
    public Task<Result<GatewayChargeState>> QueryAsync(Charge charge, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Success(new GatewayChargeState(charge.Status, charge.Amount)));

    public Task<Result> CancelAsync(Charge charge, CancellationToken cancellationToken) => Task.FromResult(Result.Success());
}

internal sealed class PaymentGatewayResolver(
    IEnumerable<IPaymentGateway> gateways, IPaymentAccountRepository accounts, IOptions<SimulatedGatewayOptions> simulated, IHostEnvironment environment, IClock clock) : IPaymentGatewayResolver
{
    private bool SimulationEnabled => simulated.Value.Enabled ?? !environment.IsProduction();

    public async Task<IPaymentGateway?> ForTenantAsync(CancellationToken cancellationToken)
    {
        var account = await accounts.GetAsync(PaymentProviders.MercadoPago, cancellationToken);
        return account is not null && account.CanCharge(clock.UtcNow)
            ? ForProvider(account.Provider)
            : Available().FirstOrDefault(g => g.SupportsSimulation);
    }

    public IPaymentGateway? ForProvider(string provider) => Available().FirstOrDefault(g => g.Name == provider);

    private IEnumerable<IPaymentGateway> Available() => gateways.Where(g => !g.SupportsSimulation || SimulationEnabled);
}

public sealed class PaymentsModule : IModule, IModuleMigrator
{
    public string Code => PaymentsModuleInfo.Code;

    public bool IsCore => true;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<PaymentsDbContext>(PaymentsModuleInfo.Schema, sp => sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString);
        services.AddScoped<IChargeRepository, ChargeRepository>();
        services.AddScoped<IPaymentWebhookInboxRepository, PaymentWebhookInboxRepository>();
        services.AddScoped<IPaymentLinkRepository, PaymentLinkRepository>();
        services.AddScoped<IPaymentChannelConfigRepository, PaymentChannelConfigRepository>();
        services.AddScoped<IPaymentsStorefrontService, PaymentsStorefrontService>();
        services.AddScoped<ChargeSettlement>();
        services.AddScoped<PixIssuer>();
        services.AddScoped<ITenantRoutine, ReconcileChargesRoutine>();
        services.AddOptions<SimulatedGatewayOptions>()
            .Bind(configuration.GetSection("Payments:Simulated"))
            .Validate<IHostEnvironment>((o, env) => !(env.IsProduction() && o.Enabled == true), "Payments:Simulated:Enabled não pode ser ligado em produção: o Pix simulado não recebe dinheiro.")
            .ValidateOnStart();
        services.AddSingleton<IPaymentGateway, SimulatedPaymentGateway>();
        services.Configure<MercadoPagoOptions>(configuration.GetSection("Payments:MercadoPago"));
        services.AddHttpClient<MercadoPagoClient>((sp, c) =>
        {
            c.BaseAddress = new Uri(sp.GetRequiredService<IOptions<MercadoPagoOptions>>().Value.ApiUrl);
            c.Timeout = TimeSpan.FromSeconds(15);
        });
        services.AddScoped<IPaymentGateway, MercadoPagoGateway>();
        services.AddScoped<IPaymentAccountAuthorizer, MercadoPagoAuthorizer>();
        services.AddScoped<IPaymentAccountRepository, PaymentAccountRepository>();
        services.AddScoped<PaymentSecrets>();
        services.AddScoped<ITenantRoutine, MaintainPaymentAccountRoutine>();
        services.AddScoped<IPaymentGatewayResolver, PaymentGatewayResolver>();
        services.AddHandlersFromAssembly(typeof(IChargeRepository).Assembly);

        if (configuration.GetValue("Outbox:Enabled", true))
        {
            services.AddSingleton<IHostedService, OutboxProcessor<PaymentsDbContext>>();
        }
    }

    public async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        await services.GetRequiredService<PaymentsDbContext>().Database.MigrateAsync(cancellationToken);

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        var g = api.MapGroup("/payments/charges").WithTags("Payments");

        g.MapPost("/pix", async (CreatePixRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new CreatePixChargeCommand(body.OrderId, body.PayerEmail), ct)).ToHttp())
            .RequirePermission(PaymentsPermissions.ChargesWrite)
            .Produces<ChargeDto>()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("CreatePixCharge");

        g.MapGet("/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new GetChargeQuery(id), ct)).ToHttp())
            .RequirePermission(PaymentsPermissions.ChargesRead)
            .Produces<ChargeDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("GetCharge");

        g.MapPost("/{id:guid}/simulate-paid", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new ConfirmChargeCommand(id), ct)).ToHttp())
            .RequirePermission(PaymentsPermissions.ChargesWrite)
            .Produces<ChargeDto>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithName("SimulateChargePaid");

        // Webhook verificado e idempotente (RN-PAY-01, RN-PAY-02)
        var w = api.MapGroup("/payments/webhooks").WithTags("Payments");
        w.MapPost("/simulated", async (SimulatedWebhookRequest body, IDispatcher d, CancellationToken ct) =>
            (await d.Send(new ProcessSimulatedWebhookCommand("simulated", body.EventId, body.EventType, body.ChargeId, body.Signature), ct)).ToHttp())
            // PSP de testes: exige login com permissão (sem assinatura real, não pode ficar aberto).
            // O webhook do PSP real virá com HMAC e índice global cobrança → empresa.
            .RequirePermission(PaymentsPermissions.ChargesWrite)
            .Produces<ProcessWebhookResult>()
            .WithName("ProcessSimulatedWebhook");

        // Mercado Pago (SPEC-PAY-001): o aviso assinado só dispara a consulta; quem confirma é a resposta do PSP (RN-PAY-09).
        w.MapPost("/mercadopago", async (HttpRequest request, IOptions<MercadoPagoOptions> options, IChargeRepository charges, ITenantContextSetter tenantSetter, ChargeSettlement settlement, CancellationToken ct) =>
            {
                if (!MercadoPagoSignature.IsValid(options.Value.WebhookSecret, request.Headers["x-signature"], request.Headers["x-request-id"], request.Query["data.id"]))
                {
                    return Results.Unauthorized();
                }

                Guid chargeId;
                try
                {
                    using var body = await System.Text.Json.JsonDocument.ParseAsync(request.Body, cancellationToken: ct);
                    var reference = body.RootElement.TryGetProperty("data", out var data) ? data.Text("external_reference") : null;
                    if (body.RootElement.Text("type") != "order" || !Guid.TryParseExact(reference, "N", out chargeId))
                    {
                        return Results.Ok(); // teste do painel ou assunto que não tratamos
                    }
                }
                catch (System.Text.Json.JsonException)
                {
                    return Results.BadRequest();
                }

                if (await charges.FindTenantAsync(chargeId, ct) is not { } tenantId)
                {
                    return Results.Ok();
                }

                tenantSetter.SetTenant(tenantId);
                var synced = await settlement.SyncAsync(chargeId, forceClose: false, ct);

                // Erro devolve 503: o Mercado Pago reenvia a cada 15 minutos (CA-PAY-12).
                return synced.IsSuccess ? Results.Ok() : Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            })
            .AllowAnonymous()
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(256 * 1024))
            .ExcludeFromDescription()
            .WithName("MercadoPagoWebhook");

        var acc = api.MapGroup("/payments/account").WithTags("Payments").RequirePermission(PaymentsPermissions.AccountsManage);
        acc.MapGet("", async (IDispatcher d, CancellationToken ct) => (await d.Send(new GetPaymentAccountQuery(), ct)).ToHttp())
            .Produces<PaymentAccountDto>()
            .WithName("GetPaymentAccount");
        acc.MapPost("/mercadopago/authorize", async (IDispatcher d, CancellationToken ct) => (await d.Send(new StartPaymentAuthorizationCommand(), ct)).ToHttp())
            .Produces<PaymentAuthorizationDto>()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("StartPaymentAuthorization");
        acc.MapPost("/mercadopago/connect", async (ConnectPaymentAccountRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new ConnectPaymentAccountCommand(body.Code, body.State), ct)).ToHttp())
            .Produces<PaymentAccountDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithName("ConnectPaymentAccount");
        acc.MapDelete("", async (IDispatcher d, CancellationToken ct) => (await d.Send(new DisconnectPaymentAccountCommand(), ct)).ToHttp())
            .Produces<PaymentAccountDto>()
            .WithName("DisconnectPaymentAccount");

        // Reconciliação sob demanda
        g.MapPost("/reconcile", async (IDispatcher d, CancellationToken ct) =>
            (await d.Send(new ReconcilePendingChargesCommand(TimeSpan.FromMinutes(5)), ct)).ToHttp())
            .RequirePermission(PaymentsPermissions.ChargesWrite)
            .Produces<ReconcilePendingChargesResult>()
            .WithName("ReconcileCharges");

        // Links de Pagamento (F3-BE-08)
        var l = api.MapGroup("/payments/links").WithTags("Payments");
        l.MapPost("", async (CreatePaymentLinkApiRequest body, IDispatcher d, CancellationToken ct) =>
            (await d.Send(new CreatePaymentLinkCommand(body.OrderId, body.Title, body.Description, body.ValidityMinutes), ct)).ToHttp())
            .RequirePermission(PaymentsPermissions.LinksWrite)
            .Produces<PaymentLinkDto>()
            .WithName("CreatePaymentLink");

        // Público (cliente sem login): o tenant vem só do índice de slugs; depois o RLS estrito vale.
        l.MapGet("/by-slug/{slug}", async (string slug, IPaymentLinkRepository links, Mawi.Application.Abstractions.ITenantContextSetter tenantSetter, IDispatcher d, CancellationToken ct) =>
            {
                if (await links.FindTenantBySlugAsync(slug, ct) is not { } tenantId)
                {
                    return ResultExtensions.Problem(Mawi.SharedKernel.Results.Error.NotFound("payments.link_not_found", "Link de pagamento não encontrado."));
                }

                tenantSetter.SetTenant(tenantId);
                return (await d.Send(new GetPaymentLinkBySlugQuery(slug), ct)).ToHttp();
            })
            .AllowAnonymous()
            .Produces<PaymentLinkDto>()
            .WithName("GetPaymentLinkBySlug");

        // Configuração de formas de pagamento por canal (F3-BE-09)
        var c = api.MapGroup("/payments/channels").WithTags("Payments");
        c.MapGet("", async (IDispatcher d, CancellationToken ct) =>
            (await d.Send(new ListPaymentChannelConfigsQuery(), ct)).ToHttp())
            .RequirePermission(PaymentsPermissions.ConfigsRead)
            .Produces<IReadOnlyList<PaymentChannelConfigDto>>()
            .WithName("ListPaymentChannelConfigs");

        c.MapGet("/{channel}", async (string channel, IDispatcher d, CancellationToken ct) =>
            (await d.Send(new GetPaymentChannelConfigQuery(channel), ct)).ToHttp())
            .RequirePermission(PaymentsPermissions.ConfigsRead)
            .Produces<PaymentChannelConfigDto>()
            .WithName("GetPaymentChannelConfig");

        c.MapPut("/{channel}", async (string channel, SavePaymentChannelConfigRequest body, IDispatcher d, CancellationToken ct) =>
            (await d.Send(new SavePaymentChannelConfigCommand(
                channel,
                body.AllowPix,
                body.PixDiscountPercent,
                body.AllowCreditCard,
                body.MaxInstallments,
                body.MaxInstallmentsWithoutInterest,
                body.MonthlyInterestRate,
                body.MinInstallmentAmount,
                body.AllowBoleto,
                body.BoletoDiscountPercent,
                body.BoletoDueDays,
                body.AllowCash,
                body.AllowStoreCredit,
                body.AllowCustomerCredit,
                body.MaxCreditInstallments,
                body.IsActive), ct)).ToHttp())
            .RequirePermission(PaymentsPermissions.ConfigsWrite)
            .Produces<PaymentChannelConfigDto>()
            .WithName("SavePaymentChannelConfig");

        c.MapPost("/{channel}/simulate", async (string channel, SimulatePaymentRequest body, IDispatcher d, CancellationToken ct) =>
            (await d.Send(new SimulatePaymentOptionsQuery(channel, body.Amount), ct)).ToHttp())
            .AllowAnonymous()
            .Produces<PaymentSimulationDto>()
            .WithName("SimulatePaymentOptions");
    }
}

public sealed record CreatePixRequest(Guid OrderId, string? PayerEmail = null);

public sealed record ConnectPaymentAccountRequest(string Code, string State);

public sealed record SimulatedWebhookRequest(string EventId, string EventType, Guid ChargeId, string Signature);

public sealed record CreatePaymentLinkApiRequest(Guid OrderId, string Title, string? Description, int? ValidityMinutes);

public sealed record SavePaymentChannelConfigRequest(
    bool AllowPix,
    decimal PixDiscountPercent,
    bool AllowCreditCard,
    int MaxInstallments,
    int MaxInstallmentsWithoutInterest,
    decimal MonthlyInterestRate,
    decimal MinInstallmentAmount,
    bool AllowBoleto,
    decimal BoletoDiscountPercent,
    int BoletoDueDays,
    bool AllowCash,
    bool AllowStoreCredit,
    bool AllowCustomerCredit,
    int MaxCreditInstallments,
    bool IsActive);

public sealed record SimulatePaymentRequest(decimal Amount);
