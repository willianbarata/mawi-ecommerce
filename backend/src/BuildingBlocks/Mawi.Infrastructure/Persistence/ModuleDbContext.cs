using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Mawi.Application.Abstractions;
using Mawi.Application.Events;
using Mawi.Infrastructure.Outbox;
using Mawi.SharedKernel.Domain;
using Mawi.SharedKernel.Time;

namespace Mawi.Infrastructure.Persistence;

/// <summary>
/// DbContext base de cada módulo (um schema por módulo — decisão A7).
/// Aplica: filtro global por tenant, validação de tenant ao salvar, colunas de auditoria,
/// concorrência otimista (xmin), eventos de domínio e Outbox de eventos de integração.
/// </summary>
public abstract class ModuleDbContext : DbContext
{
    public const string CreatedAt = "created_at";
    public const string CreatedBy = "created_by";
    public const string UpdatedAt = "updated_at";
    public const string UpdatedBy = "updated_by";
    public const string TenantIdShadow = "TenantId";

    private readonly IServiceProvider _services;
    private readonly ITenantContext _tenantContext;

    protected ModuleDbContext(DbContextOptions options, IServiceProvider services)
        : base(options)
    {
        _services = services;
        _tenantContext = services.GetRequiredService<ITenantContext>();
    }

    /// <summary>Schema PostgreSQL do módulo (ex.: "catalog").</summary>
    public abstract string Schema { get; }

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<OutboxConsumer> OutboxConsumers => Set<OutboxConsumer>();

    // Avaliado por consulta (EF parametriza membros do contexto no filtro global).
    internal Guid? CurrentTenantId => _tenantContext.TenantId;

    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        SaveChangesAsync(acceptAllChangesOnSuccess).GetAwaiter().GetResult();

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        await DispatchDomainEventsAsync(cancellationToken);
        ApplyTenantAndAuditRules();
        WriteOutbox();
        return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        BeforeConfigurations(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(GetType().Assembly, t => IsConfigurationForThisContext(t));
        ConfigureOutbox(modelBuilder);
        ConfigureConventions(modelBuilder);
    }

    /// <summary>Gancho para ignorar tipos de valor guardados em jsonb antes que as convenções os tratem como entidades.</summary>
    protected virtual void BeforeConfigurations(ModelBuilder modelBuilder)
    {
    }

    /// <summary>Permite que um assembly com vários contextos filtre suas configurações.</summary>
    protected virtual bool IsConfigurationForThisContext(Type configurationType) => true;

    private static void ConfigureOutbox(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<OutboxMessage>(b =>
        {
            b.ToTable("outbox_messages");
            b.HasKey(x => x.Id);
            b.Property(x => x.Type).HasMaxLength(500);
            b.Property(x => x.Payload).HasColumnType("jsonb");
            b.HasIndex(x => new { x.ProcessedAt, x.NextAttemptAt });
        });

        modelBuilder.Entity<OutboxConsumer>(b =>
        {
            b.ToTable("outbox_consumers");
            b.HasKey(x => new { x.MessageId, x.Handler });
            b.Property(x => x.Handler).HasMaxLength(300);
        });
    }

    private void ConfigureConventions(ModelBuilder modelBuilder)
    {
        // IDs são gerados pela aplicação (UUID v7 — decisão A8): o EF nunca deve tratar uma chave
        // preenchida como "registro existente" ao descobrir entidades novas por navegação.
        foreach (var key in modelBuilder.Model.GetEntityTypes().Select(e => e.FindPrimaryKey()).Where(k => k is not null))
        {
            foreach (var property in key!.Properties.Where(p => p.ClrType == typeof(Guid)))
            {
                property.ValueGenerated = Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never;
            }
        }

        var infrastructureTypes = new[] { typeof(OutboxMessage), typeof(OutboxConsumer) };

        // Tipos owned com tabela própria (ex.: aplicações veiculares) também recebem tenant_id,
        // para que a RLS proteja a tabela. O EF não aceita filtro global em owned: o isolamento
        // vem do dono (filtrado) e da RLS no banco.
        foreach (var owned in modelBuilder.Model.GetEntityTypes().Where(e => e.IsOwned()).ToList())
        {
            var ownerTable = owned.FindOwnership()?.PrincipalEntityType.GetTableName();
            if (owned.GetTableName() is { } table && table != ownerTable && owned.FindProperty(TenantIdShadow) is null)
            {
                owned.AddProperty(TenantIdShadow, typeof(Guid)).SetColumnName("tenant_id");
            }
        }
        foreach (var entityType in modelBuilder.Model.GetEntityTypes().Where(e => !e.IsOwned() && e.BaseType is null).ToList())
        {
            var clrType = entityType.ClrType;
            if (infrastructureTypes.Contains(clrType) || IsTenantExempt(clrType))
            {
                continue;
            }

            var builder = modelBuilder.Entity(clrType);
            var parameter = Expression.Parameter(clrType, "e");
            Expression tenantProperty;

            if (typeof(IMultiTenant).IsAssignableFrom(clrType))
            {
                tenantProperty = Expression.Convert(Expression.Property(parameter, nameof(IMultiTenant.TenantId)), typeof(Guid?));
            }
            else
            {
                // Entidades filhas de agregados também carregam tenant_id (coluna sombra),
                // para que toda tabela de negócio tenha RLS (docs/10-arquitetura.md §6.1).
                builder.Property<Guid>(TenantIdShadow).HasColumnName("tenant_id");
                var efProperty = typeof(EF).GetMethod(nameof(EF.Property))!.MakeGenericMethod(typeof(Guid));
                tenantProperty = Expression.Convert(
                    Expression.Call(efProperty, parameter, Expression.Constant(TenantIdShadow)),
                    typeof(Guid?));
            }

            // Filtro global: e => (Guid?)e.TenantId == this.CurrentTenantId (sem tenant → nenhuma linha).
            var current = Expression.Property(Expression.Constant(this), nameof(CurrentTenantId));
            builder.HasQueryFilter(Expression.Lambda(Expression.Equal(tenantProperty, current), parameter));

            if (!typeof(IMultiTenant).IsAssignableFrom(clrType))
            {
                continue;
            }

            builder.HasIndex(nameof(IMultiTenant.TenantId));

            // Auditoria como shadow properties.
            builder.Property<DateTimeOffset>(CreatedAt);
            builder.Property<Guid?>(CreatedBy);
            builder.Property<DateTimeOffset?>(UpdatedAt);
            builder.Property<Guid?>(UpdatedBy);

            // Concorrência otimista pela coluna de sistema xmin do PostgreSQL.
            if (entityType.BaseType is null && IsAggregateRoot(clrType))
            {
                builder.Property<uint>("xmin").HasColumnName("xmin").HasColumnType("xid").ValueGeneratedOnAddOrUpdate().IsConcurrencyToken();
            }
        }
    }

    /// <summary>
    /// Tabelas globais da plataforma (ex.: planos, perfis) marcadas com <see cref="TenantExemptAttribute"/>.
    /// Devem ser poucas e revisadas no PR.
    /// </summary>
    private static bool IsTenantExempt(Type type) => type.IsDefined(typeof(TenantExemptAttribute), inherit: true);

    private static bool IsAggregateRoot(Type type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (current.IsGenericType && current.GetGenericTypeDefinition() == typeof(AggregateRoot<>))
            {
                return true;
            }
        }

        return false;
    }

    private void ApplyTenantAndAuditRules()
    {
        var clock = _services.GetService<IClock>() ?? new SystemClock();
        var userId = _services.GetService<ICurrentUser>()?.UserId;
        var now = clock.UtcNow;

        // Entidades filhas (sem IMultiTenant): preenche a coluna sombra com o tenant atual.
        foreach (var entry in ChangeTracker.Entries().Where(e => e.Entity is not IMultiTenant && e.Metadata.FindProperty(TenantIdShadow)?.IsShadowProperty() == true))
        {
            var current = _tenantContext.TenantId
                ?? throw new InvalidOperationException("Não é permitido salvar dados de negócio sem tenant no contexto.");
            var property = entry.Property(TenantIdShadow);
            if (entry.State == EntityState.Added)
            {
                property.CurrentValue = current;
            }
            else if (entry.State is EntityState.Modified or EntityState.Deleted && (Guid)property.CurrentValue! != current)
            {
                throw new InvalidOperationException($"Tentativa de alterar {entry.Metadata.ClrType.Name} de outro tenant. Operação bloqueada.");
            }
        }

        foreach (var entry in ChangeTracker.Entries<IMultiTenant>())
        {
            if (entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            {
                var current = _tenantContext.TenantId
                    ?? throw new InvalidOperationException("Não é permitido salvar dados de negócio sem tenant no contexto.");

                if (entry.Entity.TenantId != current)
                {
                    throw new InvalidOperationException(
                        $"Tentativa de salvar {entry.Metadata.ClrType.Name} de outro tenant. Operação bloqueada.");
                }
            }

            if (entry.State == EntityState.Added)
            {
                entry.Property(CreatedAt).CurrentValue = now;
                entry.Property(CreatedBy).CurrentValue = userId;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Property(UpdatedAt).CurrentValue = now;
                entry.Property(UpdatedBy).CurrentValue = userId;
            }
        }
    }

    private async Task DispatchDomainEventsAsync(CancellationToken cancellationToken)
    {
        // Handlers podem gerar novos eventos; processa até estabilizar (limite contra loops).
        for (var round = 0; round < 10; round++)
        {
            var aggregates = ChangeTracker.Entries<IHasDomainEvents>()
                .Select(e => e.Entity)
                .Where(e => e.DomainEvents.Count > 0)
                .ToList();

            if (aggregates.Count == 0)
            {
                return;
            }

            var events = aggregates.SelectMany(a => a.DomainEvents).ToList();
            aggregates.ForEach(a => a.ClearDomainEvents());

            foreach (var domainEvent in events)
            {
                var handlerType = typeof(IDomainEventHandler<>).MakeGenericType(domainEvent.GetType());
                foreach (var handler in _services.GetServices(handlerType))
                {
                    var method = handlerType.GetMethod(nameof(IDomainEventHandler<IDomainEvent>.Handle))!;
                    await (Task)method.Invoke(handler, [domainEvent, cancellationToken])!;
                }
            }
        }

        throw new InvalidOperationException("Eventos de domínio em ciclo (mais de 10 rodadas).");
    }

    private void WriteOutbox()
    {
        if (_services.GetService<IEventBus>() is not EventBus bus)
        {
            return;
        }

        foreach (var integrationEvent in bus.Drain())
        {
            OutboxMessages.Add(new OutboxMessage
            {
                Id = integrationEvent.EventId,
                TenantId = integrationEvent.TenantId,
                Type = EventSerializer.TypeName(integrationEvent.GetType()),
                Payload = EventSerializer.Serialize(integrationEvent),
                OccurredAt = integrationEvent.OccurredAt,
            });
        }
    }
}
