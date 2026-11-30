using Orbe.Application.Abstractions;
using Orbe.Application.Events;
using Orbe.Modules.Inventory.Contracts;
using Orbe.Modules.Sales.Contracts;
using Orbe.Modules.Sales.Domain;
using Orbe.SharedKernel.Results;

namespace Orbe.Modules.Sales.Application;

/// <summary>
/// F3-BE-05: o estoque acompanha o pedido.
/// Recebido → reserva · Concluído → baixa (e libera a reserva) · Cancelado → libera a reserva.
/// Só itens que controlam estoque. A reserva é um aviso (não impede o pedido); a baixa respeita
/// a regra do local (permitir ou não saldo negativo) e, se falhar, o pedido não é concluído.
/// </summary>
internal sealed class OrderStock(IInventoryService inventory)
{
    public Task ReserveAsync(Order order, CancellationToken cancellationToken) =>
        Lines(order) is { Count: > 0 } lines ? inventory.ReserveAsync(null, lines, cancellationToken) : Task.CompletedTask;

    public async Task ReleaseAsync(Order order, CancellationToken cancellationToken)
    {
        if (Lines(order) is { Count: > 0 } lines)
        {
            await inventory.ReleaseAsync(null, lines, cancellationToken);
        }
    }

    public async Task<Result> IssueAsync(Order order, CancellationToken cancellationToken)
    {
        var lines = Lines(order);
        if (lines.Count == 0)
        {
            return Result.Success();
        }

        var issued = await inventory.IssueAsync(null, lines, StockDocumentTypes.Sale, order.Id, cancellationToken);
        if (issued.IsSuccess)
        {
            await inventory.ReleaseAsync(null, lines, cancellationToken);
        }

        return issued;
    }

    private static List<StockRequestLine> Lines(Order order)
    {
        var list = new List<StockRequestLine>();
        if (order.Channel == SalesChannel.ServiceOrder)
        {
            return list; // F10: as peças da OS já saíram do estoque ao serem aplicadas (CA-SO-03).
        }

        foreach (var l in order.Lines)
        {
            if (l.KitComponents is { Count: > 0 } components)
            {
                // RN-CAT-06: Kit baixa estoque dos componentes, não do kit.
                foreach (var comp in components)
                {
                    list.Add(new StockRequestLine(comp.ItemId, null, comp.Quantity * l.Quantity));
                }
            }
            else if (l.TrackStock)
            {
                list.Add(new StockRequestLine(l.ItemId, l.VariantId, l.Quantity));
            }
        }

        return list.GroupBy(l => (l.ItemId, l.VariantId))
            .Select(g => new StockRequestLine(g.Key.ItemId, g.Key.VariantId, g.Sum(l => l.Quantity)))
            .ToList();
    }
}

// ---------- Eventos de integração (gravados no outbox na mesma transação) ----------

internal sealed class PublishOrderPlaced(IEventBus bus, ITenantContext tenant, IOrderRepository orders) : IDomainEventHandler<OrderPlaced>
{
    public async Task Handle(OrderPlaced e, CancellationToken cancellationToken)
    {
        if (await orders.GetAsync(e.OrderId, cancellationToken) is { Number: { } number } o)
        {
            bus.Publish(new OrderPlacedIntegrationEvent(tenant.RequireTenantId(), o.Id, number, o.Channel.ToString(), o.CustomerId, o.Total,
                o.Lines.Select(l => new OrderLineSnapshot(l.ItemId, l.VariantId, l.Quantity, l.Total)).ToList()));
        }
    }
}

internal sealed class PublishOrderPaid(IEventBus bus, ITenantContext tenant, IOrderRepository orders) : IDomainEventHandler<OrderPaid>
{
    public async Task Handle(OrderPaid e, CancellationToken cancellationToken)
    {
        if (await orders.GetAsync(e.OrderId, cancellationToken) is { } o)
        {
            bus.Publish(new OrderPaidIntegrationEvent(tenant.RequireTenantId(), o.Id, o.Number ?? 0, o.Total));
        }
    }
}

internal sealed class PublishOrderCompleted(IEventBus bus, ITenantContext tenant, IOrderRepository orders) : IDomainEventHandler<OrderCompleted>
{
    public async Task Handle(OrderCompleted e, CancellationToken cancellationToken)
    {
        if (await orders.GetAsync(e.OrderId, cancellationToken) is { } o)
        {
            bus.Publish(new OrderCompletedIntegrationEvent(tenant.RequireTenantId(), o.Id, o.Number ?? 0, o.CustomerId, o.Total));
        }
    }
}

internal sealed class PublishOrderCanceled(IEventBus bus, ITenantContext tenant, IOrderRepository orders) : IDomainEventHandler<OrderCanceled>
{
    public async Task Handle(OrderCanceled e, CancellationToken cancellationToken)
    {
        if (await orders.GetAsync(e.OrderId, cancellationToken) is { } o)
        {
            bus.Publish(new OrderCanceledIntegrationEvent(tenant.RequireTenantId(), o.Id, o.Number, o.CancelReason ?? string.Empty, e.WasPaid));
        }
    }
}
