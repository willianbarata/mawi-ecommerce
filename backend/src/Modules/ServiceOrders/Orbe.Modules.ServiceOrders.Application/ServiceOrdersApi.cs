using Orbe.Application.Messaging;
using Orbe.Modules.ServiceOrders.Contracts;
using Orbe.Modules.ServiceOrders.Domain;
using Orbe.SharedKernel.Results;

namespace Orbe.Modules.ServiceOrders.Application;

/// <summary>Abre OS pelas mesmas regras do painel (preço do catálogo no servidor) e lista as OS do cliente.</summary>
internal sealed class ServiceOrdersApi(IServiceOrderRepository repository, IDispatcher dispatcher) : IServiceOrdersApi
{
    private static ServiceOrderBrief ToBrief(ServiceOrder o) => new(o.Id, o.Number, o.Status.ToString(), o.OpenedAt, o.Total, o.AssetLabel, o.Report);

    public async Task<Result<ServiceOrderBrief>> OpenAsync(Guid customerId, string report, IReadOnlyList<ServiceOrderLineRequest> items, CancellationToken cancellationToken)
    {
        var opened = await dispatcher.Send(new OpenServiceOrderCommand(null, customerId, null, null, null, report, null, null, null), cancellationToken);
        if (opened.IsFailure)
        {
            return opened.Error;
        }

        foreach (var item in items)
        {
            var added = await dispatcher.Send(new AddServiceOrderItemCommand(opened.Value.Id, item.ItemId, null, item.Quantity, null), cancellationToken);
            if (added.IsFailure)
            {
                return added.Error;
            }
        }

        var order = await repository.GetAsync(opened.Value.Id, cancellationToken);
        return ToBrief(order!);
    }

    public async Task<IReadOnlyList<ServiceOrderBrief>> ListByCustomerAsync(Guid customerId, CancellationToken cancellationToken) =>
        (await repository.SearchAsync(null, null, customerId, null, null, 100, cancellationToken)).Select(ToBrief).ToList();
}
