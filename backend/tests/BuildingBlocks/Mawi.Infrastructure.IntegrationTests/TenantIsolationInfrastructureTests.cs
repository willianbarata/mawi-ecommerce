using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Mawi.Application;
using Mawi.Application.Abstractions;
using Mawi.Application.Events;
using Mawi.Infrastructure.Outbox;
using Mawi.Infrastructure.Persistence;
using Mawi.Testing;

namespace Mawi.Infrastructure.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class TenantIsolationInfrastructureTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly Guid TenantA = Guid.CreateVersion7();
    private static readonly Guid TenantB = Guid.CreateVersion7();

    private TestDatabase _db = null!;
    private ServiceProvider _app = null!;

    public async Task InitializeAsync()
    {
        _db = await postgres.CreateDatabaseAsync("infra");

        // Cria o schema como "migrador" (dono das tabelas) e aplica RLS + grants pelos helpers.
        await using (var admin = BuildServices(_db.AdminConnectionString))
        await using (var scope = admin.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<TestDbContext>();
            await context.Database.EnsureCreatedAsync();

            var migration = new MigrationBuilder("Npgsql.EntityFrameworkCore.PostgreSQL");
            migration.EnableTenantRls(TestDbContext.SchemaName, "widgets");
            migration.EnableTenantRls(TestDbContext.SchemaName, "widget_parts");
            migration.GrantAppAccess(TestDbContext.SchemaName);
            foreach (var sql in migration.Operations.OfType<SqlOperation>())
            {
                await context.Database.ExecuteSqlRawAsync(sql.Sql);
            }
        }

        _app = BuildServices(_db.AppConnectionString);
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    private static ServiceProvider BuildServices(string connectionString)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMawiApplication();
        services.AddMawiInfrastructure();
        services.AddHandlersFromAssembly(typeof(TenantIsolationInfrastructureTests).Assembly);
        services.AddSingleton<RenameLog>();
        services.AddSingleton<DeliveryLog>();
        services.AddModuleDbContext<TestDbContext>(TestDbContext.SchemaName, _ => connectionString);
        return services.BuildServiceProvider(validateScopes: true);
    }

    private AsyncServiceScope ScopeFor(Guid? tenant)
    {
        var scope = _app.CreateAsyncScope();
        if (tenant.HasValue)
        {
            scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenant.Value);
        }

        return scope;
    }

    private async Task<Guid> CreateWidgetAsync(Guid tenant, string name)
    {
        await using var scope = ScopeFor(tenant);
        var context = scope.ServiceProvider.GetRequiredService<TestDbContext>();
        var widget = new Widget(tenant, name);
        widget.AddPart("parafuso");
        context.Widgets.Add(widget);
        await context.SaveChangesAsync();
        return widget.Id;
    }

    [Fact]
    public async Task Filtro_global_isola_tenants()
    {
        var id = await CreateWidgetAsync(TenantA, "Do A");

        await using var scopeB = ScopeFor(TenantB);
        var contextB = scopeB.ServiceProvider.GetRequiredService<TestDbContext>();
        (await contextB.Widgets.AnyAsync(w => w.Id == id)).ShouldBeFalse();

        await using var scopeA = ScopeFor(TenantA);
        var contextA = scopeA.ServiceProvider.GetRequiredService<TestDbContext>();
        var widget = await contextA.Widgets.Include(w => w.Parts).SingleAsync(w => w.Id == id);
        widget.Parts.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Rls_bloqueia_mesmo_ignorando_o_filtro_da_aplicacao()
    {
        var id = await CreateWidgetAsync(TenantA, "Segredo do A");

        await using var scopeB = ScopeFor(TenantB);
        var contextB = scopeB.ServiceProvider.GetRequiredService<TestDbContext>();

        (await contextB.Widgets.IgnoreQueryFilters().CountAsync(w => w.Id == id)).ShouldBe(0);
        (await contextB.Database.SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM testmod.widget_parts").SingleAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task Sem_tenant_nenhuma_linha_e_visivel()
    {
        await CreateWidgetAsync(TenantA, "Qualquer");

        await using var scope = ScopeFor(null);
        var context = scope.ServiceProvider.GetRequiredService<TestDbContext>();
        (await context.Database.SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM testmod.widgets").SingleAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task Rls_impede_inserir_linha_de_outro_tenant_por_sql()
    {
        await using var scope = ScopeFor(TenantA);
        var context = scope.ServiceProvider.GetRequiredService<TestDbContext>();

        var act = () => context.Database.ExecuteSqlRawAsync(
            "INSERT INTO testmod.widgets (id, tenant_id, name, created_at) VALUES ({0}, {1}, 'x', now())",
            Guid.CreateVersion7(),
            TenantB);

        var ex = await Should.ThrowAsync<Npgsql.PostgresException>(act);
        ex.SqlState.ShouldBe("42501"); // insufficient_privilege: violação de política RLS
    }

    [Fact]
    public async Task Salvar_agregado_de_outro_tenant_e_bloqueado()
    {
        await using var scope = ScopeFor(TenantA);
        var context = scope.ServiceProvider.GetRequiredService<TestDbContext>();
        context.Widgets.Add(new Widget(TenantB, "Intruso"));

        var ex = await Should.ThrowAsync<InvalidOperationException>(() => context.SaveChangesAsync());
        ex.Message.ShouldContain("outro tenant");
    }

    [Fact]
    public async Task Salvar_sem_tenant_e_bloqueado()
    {
        await using var scope = ScopeFor(null);
        var context = scope.ServiceProvider.GetRequiredService<TestDbContext>();
        context.Widgets.Add(new Widget(TenantA, "Sem contexto"));

        await Should.ThrowAsync<InvalidOperationException>(() => context.SaveChangesAsync());
    }

    [Fact]
    public async Task Auditoria_e_tenant_das_filhas_sao_preenchidos()
    {
        var id = await CreateWidgetAsync(TenantA, "Auditado");

        await using var scope = ScopeFor(TenantA);
        var context = scope.ServiceProvider.GetRequiredService<TestDbContext>();
        var widget = await context.Widgets.Include(w => w.Parts).SingleAsync(w => w.Id == id);

        context.Entry(widget).Property<DateTimeOffset>(ModuleDbContext.CreatedAt).CurrentValue.ShouldBeGreaterThan(DateTimeOffset.UtcNow.AddMinutes(-1));
        context.Entry(widget.Parts[0]).Property<Guid>(ModuleDbContext.TenantIdShadow).CurrentValue.ShouldBe(TenantA);
    }

    [Fact]
    public async Task Concorrencia_otimista_por_xmin()
    {
        var id = await CreateWidgetAsync(TenantA, "Original");

        await using var scope1 = ScopeFor(TenantA);
        await using var scope2 = ScopeFor(TenantA);
        var c1 = scope1.ServiceProvider.GetRequiredService<TestDbContext>();
        var c2 = scope2.ServiceProvider.GetRequiredService<TestDbContext>();
        var w1 = await c1.Widgets.SingleAsync(w => w.Id == id);
        var w2 = await c2.Widgets.SingleAsync(w => w.Id == id);

        w1.Rename("Primeiro");
        await c1.SaveChangesAsync();

        w2.Rename("Segundo");
        await Should.ThrowAsync<DbUpdateConcurrencyException>(() => c2.SaveChangesAsync());
    }

    [Fact]
    public async Task Eventos_de_dominio_sao_tratados_ao_salvar()
    {
        var id = await CreateWidgetAsync(TenantA, "Antes");

        await using var scope = ScopeFor(TenantA);
        var context = scope.ServiceProvider.GetRequiredService<TestDbContext>();
        var widget = await context.Widgets.SingleAsync(w => w.Id == id);
        widget.Rename("Depois");
        await context.SaveChangesAsync();

        _app.GetRequiredService<RenameLog>().Names.ShouldContain("Depois");
    }

    [Fact]
    public async Task Outbox_entrega_evento_com_o_tenant_correto_e_repete_em_falha()
    {
        var log = _app.GetRequiredService<DeliveryLog>();
        log.FailNext = 1;
        var widgetId = Guid.CreateVersion7();

        await using (var scope = ScopeFor(TenantA))
        {
            var context = scope.ServiceProvider.GetRequiredService<TestDbContext>();
            scope.ServiceProvider.GetRequiredService<IEventBus>().Publish(new WidgetCreatedIntegrationEvent(TenantA, widgetId, "W"));
            context.Widgets.Add(new Widget(TenantA, "W"));
            await context.SaveChangesAsync();
        }

        var factory = _app.GetRequiredService<IServiceScopeFactory>();
        await OutboxProcessor<TestDbContext>.ProcessBatchAsync(factory, NullLogger.Instance, CancellationToken.None);

        // 1ª tentativa falhou: mensagem continua pendente com próxima tentativa agendada.
        await using (var scope = ScopeFor(null))
        {
            var context = scope.ServiceProvider.GetRequiredService<TestDbContext>();
            // Cada teste usa um banco novo: só existe esta mensagem.
            var message = await context.OutboxMessages.SingleAsync();
            message.ProcessedAt.ShouldBeNull();
            message.Attempts.ShouldBe(1);
            message.LastError.ShouldBe("Falha simulada");

            message.NextAttemptAt = DateTimeOffset.UtcNow.AddSeconds(-1);
            await context.SaveChangesAsync();
        }

        await OutboxProcessor<TestDbContext>.ProcessBatchAsync(factory, NullLogger.Instance, CancellationToken.None);
        await OutboxProcessor<TestDbContext>.ProcessBatchAsync(factory, NullLogger.Instance, CancellationToken.None);

        var deliveries = log.Deliveries.Where(d => d.WidgetId == widgetId).ToList();
        deliveries.Count.ShouldBe(2); // falha + sucesso; a 3ª rodada não reentrega
        deliveries.ShouldAllBe(d => d.TenantInScope == TenantA);
    }

    [Fact]
    public async Task Outbox_registra_a_falha_mesmo_quando_o_handler_deixa_alteracoes_invalidas()
    {
        var log = _app.GetRequiredService<DeliveryLog>();
        log.PoisonNext = 1;
        var widgetId = Guid.CreateVersion7();
        await using (var scope = ScopeFor(TenantA))
        {
            scope.ServiceProvider.GetRequiredService<IEventBus>().Publish(new WidgetCreatedIntegrationEvent(TenantA, widgetId, "W"));
            var context = scope.ServiceProvider.GetRequiredService<TestDbContext>();
            context.Widgets.Add(new Widget(TenantA, "W"));
            await context.SaveChangesAsync();
        }

        var factory = _app.GetRequiredService<IServiceScopeFactory>();
        await OutboxProcessor<TestDbContext>.ProcessBatchAsync(factory, NullLogger.Instance, CancellationToken.None);

        await using (var scope = ScopeFor(null))
        {
            var message = await scope.ServiceProvider.GetRequiredService<TestDbContext>().OutboxMessages.SingleAsync();
            message.Attempts.ShouldBe(1);
            message.ProcessedAt.ShouldBeNull();
            message.LastError.ShouldNotBeNull();
        }
    }
}
