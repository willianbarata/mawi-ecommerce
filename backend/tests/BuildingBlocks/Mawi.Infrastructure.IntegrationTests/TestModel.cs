using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Mawi.Application.Events;
using Mawi.Infrastructure.Persistence;
using Mawi.SharedKernel.Domain;
using Mawi.SharedKernel.Events;

namespace Mawi.Infrastructure.IntegrationTests;

public sealed record WidgetRenamed(Guid WidgetId, string Name) : DomainEvent;

public sealed record WidgetCreatedIntegrationEvent(Guid TenantId, Guid WidgetId, string Name) : IntegrationEvent(TenantId);

public sealed class Widget : AggregateRoot<Guid>
{
    private readonly List<WidgetPart> _parts = [];

    private Widget()
    {
    }

    public Widget(Guid tenantId, string name)
        : base(Ids.New(), tenantId) => Name = name;

    public string Name { get; private set; } = string.Empty;

    public IReadOnlyList<WidgetPart> Parts => _parts;

    public void AddPart(string description) => _parts.Add(new WidgetPart(description));

    public void Rename(string name)
    {
        Name = name;
        Raise(new WidgetRenamed(Id, name));
    }
}

public sealed class WidgetPart : Entity<Guid>
{
    private WidgetPart()
    {
    }

    public WidgetPart(string description)
        : base(Ids.New()) => Description = description;

    public string Description { get; private set; } = string.Empty;
}

internal sealed class WidgetConfiguration : IEntityTypeConfiguration<Widget>
{
    public void Configure(EntityTypeBuilder<Widget> builder)
    {
        builder.ToTable("widgets");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).HasMaxLength(200);
        builder.HasMany(x => x.Parts).WithOne().HasForeignKey("WidgetId");
        builder.Navigation(x => x.Parts).HasField("_parts");
    }
}

internal sealed class WidgetPartConfiguration : IEntityTypeConfiguration<WidgetPart>
{
    public void Configure(EntityTypeBuilder<WidgetPart> builder)
    {
        builder.ToTable("widget_parts");
        builder.HasKey(x => x.Id);
    }
}

public sealed class TestDbContext(DbContextOptions<TestDbContext> options, IServiceProvider services)
    : ModuleDbContext(options, services)
{
    public const string SchemaName = "testmod";

    public override string Schema => SchemaName;

    public DbSet<Widget> Widgets => Set<Widget>();
}

/// <summary>Registra o nome recebido para verificar o handler de evento de domínio.</summary>
public sealed class WidgetRenamedHandler(RenameLog log) : IDomainEventHandler<WidgetRenamed>
{
    public Task Handle(WidgetRenamed domainEvent, CancellationToken cancellationToken)
    {
        log.Names.Add(domainEvent.Name);
        return Task.CompletedTask;
    }
}

public sealed class RenameLog
{
    public List<string> Names { get; } = [];
}

public sealed class WidgetCreatedHandler(DeliveryLog log, Mawi.Application.Abstractions.ITenantContext tenant, TestDbContext db)
    : IIntegrationEventHandler<WidgetCreatedIntegrationEvent>
{
    public async Task Handle(WidgetCreatedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        log.Deliveries.Add((integrationEvent.WidgetId, tenant.TenantId));
        if (log.PoisonNext > 0)
        {
            // Handler que deixa uma alteração inválida no contexto e falha ao salvar.
            log.PoisonNext--;
            db.Widgets.Add(new Widget(tenant.TenantId!.Value, new string('x', 300)));
            await db.SaveChangesAsync(cancellationToken);
        }

        if (log.FailNext > 0)
        {
            log.FailNext--;
            throw new InvalidOperationException("Falha simulada");
        }
    }
}

public sealed class DeliveryLog
{
    public List<(Guid WidgetId, Guid? TenantInScope)> Deliveries { get; } = [];

    public int FailNext { get; set; }

    public int PoisonNext { get; set; }
}
