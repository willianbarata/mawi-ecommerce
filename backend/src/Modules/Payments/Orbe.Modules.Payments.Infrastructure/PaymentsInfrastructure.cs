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
using Orbe.Application.Messaging;
using Orbe.Infrastructure;
using Orbe.Infrastructure.Outbox;
using Orbe.Infrastructure.Persistence;
using Orbe.Modules.Payments.Application;
using Orbe.Modules.Payments.Contracts;
using Orbe.Modules.Payments.Domain;
using Orbe.Web.Auth;
using Orbe.Web.Http;
using Orbe.Web.Modules;

namespace Orbe.Modules.Payments.Infrastructure;

public sealed class PaymentsDbContext(DbContextOptions<PaymentsDbContext> options, IServiceProvider services) : ModuleDbContext(options, services)
{
    public override string Schema => PaymentsModuleInfo.Schema;

    public DbSet<Charge> Charges => Set<Charge>();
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
        b.HasIndex(x => new { x.Provider, x.ProviderChargeId });
    }
}

internal sealed class PaymentsDbContextDesignFactory : IDesignTimeDbContextFactory<PaymentsDbContext>
{
    public PaymentsDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<PaymentsDbContext>()
            .UseNpgsql("Host=localhost;Database=orbe", o => o.MigrationsHistoryTable("__ef_migrations_history", PaymentsModuleInfo.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        return new PaymentsDbContext(options, new ServiceCollection().AddOrbeInfrastructure().BuildServiceProvider());
    }
}

internal sealed class ChargeRepository(PaymentsDbContext db) : IChargeRepository
{
    public Task<Charge?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Charges.SingleOrDefaultAsync(c => c.Id == id, cancellationToken);

    public Task<Charge?> FindPendingAsync(Guid orderId, decimal amount, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.Charges.Where(c => c.OrderId == orderId && c.Amount == amount && c.Status == ChargeStatus.Pending && c.ExpiresAt > now.AddMinutes(2))
            .OrderByDescending(c => c.CreatedOn).FirstOrDefaultAsync(cancellationToken);

    public void Add(Charge charge) => db.Charges.Add(charge);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

public sealed class SimulatedGatewayOptions
{
    /// <summary>Chave Pix exibida no BR Code de teste (não recebe dinheiro).</summary>
    public string PixKey { get; set; } = "pagamentos@orbe.test";

    public string MerchantName { get; set; } = "ORBE TESTE";

    public string MerchantCity { get; set; } = "SAO PAULO";
}

/// <summary>
/// PSP de testes (F0-PR-02 ainda sem escolha): gera um BR Code válido em formato, não move dinheiro,
/// e deixa confirmar pelo botão "simular pagamento". Troque pelo adaptador do PSP escolhido.
/// </summary>
internal sealed class SimulatedPaymentGateway(IOptions<SimulatedGatewayOptions> options) : IPaymentGateway
{
    public string Name => "simulated";

    public bool SupportsSimulation => true;

    public Task<GatewayPix> CreatePixAsync(Charge charge, string? payerName, CancellationToken cancellationToken)
    {
        var o = options.Value;
        var code = PixBrCode.Build(o.PixKey, o.MerchantName, o.MerchantCity, charge.Amount, charge.TxId);
        return Task.FromResult(new GatewayPix($"sim_{charge.TxId}", code));
    }
}

public sealed class PaymentsModule : IModule, IModuleMigrator
{
    public string Code => PaymentsModuleInfo.Code;

    public bool IsCore => true;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<PaymentsDbContext>(PaymentsModuleInfo.Schema, sp => sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString);
        services.AddScoped<IChargeRepository, ChargeRepository>();
        services.Configure<SimulatedGatewayOptions>(configuration.GetSection("Payments:Simulated"));
        services.AddSingleton<IPaymentGateway, SimulatedPaymentGateway>();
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

        g.MapPost("/pix", async (CreatePixRequest body, IDispatcher d, CancellationToken ct) => (await d.Send(new CreatePixChargeCommand(body.OrderId), ct)).ToHttp())
            .RequirePermission(PaymentsPermissions.ChargesWrite)
            .Produces<ChargeDto>()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("CreatePixCharge");

        g.MapGet("/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new GetChargeQuery(id), ct)).ToHttp())
            .RequirePermission(PaymentsPermissions.ChargesRead)
            .Produces<ChargeDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("GetCharge");

        g.MapPost("/{id:guid}/simulate-paid", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new ConfirmChargeCommand(id, Simulated: true), ct)).ToHttp())
            .RequirePermission(PaymentsPermissions.ChargesWrite)
            .Produces<ChargeDto>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithName("SimulateChargePaid");
    }
}

public sealed record CreatePixRequest(Guid OrderId);
