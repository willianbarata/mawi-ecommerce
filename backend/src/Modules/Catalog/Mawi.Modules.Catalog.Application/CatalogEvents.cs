using Mawi.Application.Abstractions;
using Mawi.Application.Events;
using Mawi.Modules.Catalog.Contracts;
using Mawi.Modules.Catalog.Domain;

namespace Mawi.Modules.Catalog.Application;

// F2-BE-21: eventos de domínio do catálogo viram eventos de integração (gravados no outbox na mesma transação).

internal sealed class PublishCatalogItemCreated(IEventBus bus, ITenantContext tenant) : IDomainEventHandler<CatalogItemCreated>
{
    public Task Handle(CatalogItemCreated e, CancellationToken cancellationToken)
    {
        bus.Publish(new CatalogItemCreatedIntegrationEvent(tenant.RequireTenantId(), e.ItemId, e.Name, e.Type.ToString()));
        return Task.CompletedTask;
    }
}

internal sealed class PublishCatalogItemUpdated(IEventBus bus, ITenantContext tenant) : IDomainEventHandler<CatalogItemUpdated>
{
    public Task Handle(CatalogItemUpdated e, CancellationToken cancellationToken)
    {
        bus.Publish(new CatalogItemUpdatedIntegrationEvent(tenant.RequireTenantId(), e.ItemId, e.Name, e.Status.ToString()));
        return Task.CompletedTask;
    }
}

internal sealed class PublishCatalogItemPriceChanged(IEventBus bus, ITenantContext tenant) : IDomainEventHandler<CatalogItemPriceChanged>
{
    public Task Handle(CatalogItemPriceChanged e, CancellationToken cancellationToken)
    {
        bus.Publish(new CatalogItemPriceChangedIntegrationEvent(tenant.RequireTenantId(), e.ItemId, e.VariantId, e.OldPrice, e.NewPrice));
        return Task.CompletedTask;
    }
}
