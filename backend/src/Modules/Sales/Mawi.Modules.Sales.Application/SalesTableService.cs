using Mawi.Application.Abstractions;
using Mawi.Application.Messaging;
using Mawi.Modules.Catalog.Contracts;
using Mawi.Modules.Sales.Contracts;
using Mawi.Modules.Sales.Domain;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.Time;

namespace Mawi.Modules.Sales.Application;

/// <summary>
/// Conta da mesa/comanda (F8-BE-03): os itens são precificados aqui (canal do cardápio, promoções, complementos);
/// o fechamento cria o pedido no canal Mesa, confere que os pagamentos fecham o total (RN-FOOD-06), lança os
/// pagamentos e conclui — o que dispara financeiro e NFC-e automática como em qualquer venda.
/// </summary>
internal sealed class SalesTableService(
    ITenantContext tenant,
    IClock clock,
    ICurrentUser user,
    IDispatcher dispatcher,
    IOrderRepository repository,
    OrderLinePricer pricer) : ISalesTableService
{
    public async Task<Result<IReadOnlyList<TableLinePrice>>> PriceAsync(IReadOnlyList<StorefrontOrderLineDraft> lines, CancellationToken cancellationToken, string? priceChannel = null)
    {
        if (lines.Count == 0)
        {
            return Result.Success<IReadOnlyList<TableLinePrice>>([]);
        }

        var drafts = await pricer.PriceAsync(lines, priceChannel ?? SalesChannels.Menu, null, cancellationToken);
        if (drafts.IsFailure)
        {
            return drafts.Error;
        }

        IReadOnlyList<TableLinePrice> priced = drafts.Value
            .Select(d => new TableLinePrice(d.ItemId, d.VariantId, d.Name, d.UnitPrice, decimal.Round(d.Quantity * d.UnitPrice, 2, MidpointRounding.AwayFromZero) - d.PromotionDiscount,
                (d.Modifiers ?? []).Select(m => m.Quantity > 1 ? $"{m.Quantity}x {m.Name}" : m.Name).ToList()))
            .ToList();
        return Result.Success(priced);
    }

    public async Task<Result<TableCloseResult>> CloseAsync(TableCloseRequest r, CancellationToken cancellationToken)
    {
        // Agendamento (F9-BE-07) usa o mesmo fechamento: canal Agendamento, preço do canal "scheduling", balcão.
        var appointment = string.Equals(r.Channel, nameof(SalesChannel.Appointment), StringComparison.OrdinalIgnoreCase);
        // OS (F10-BE-08): canal Ordem de Serviço com os preços do orçamento aprovado; peças já baixadas pela OS.
        var serviceOrder = string.Equals(r.Channel, nameof(SalesChannel.ServiceOrder), StringComparison.OrdinalIgnoreCase);
        var drafts = await pricer.PriceAsync(r.Lines, serviceOrder ? SalesChannels.ServiceOrders : appointment ? SalesChannels.Scheduling : SalesChannels.Menu, r.CustomerId, cancellationToken);
        if (drafts.IsFailure)
        {
            return drafts.Error;
        }

        var serviceType = appointment || serviceOrder ? ServiceType.Counter : ServiceType.DineIn;
        var channel = serviceOrder ? SalesChannel.ServiceOrder : appointment ? SalesChannel.Appointment : SalesChannel.Table;
        var order = Order.Create(tenant.RequireTenantId(), channel, serviceType, tenant.EstablishmentId, user.UserId, clock.UtcNow);
        var fees = new List<OrderFee>();
        if (r.ServiceFee > 0)
        {
            fees.Add(new OrderFee(FeeKind.Service, decimal.Round(r.ServiceFee, 2), "Taxa de serviço"));
        }

        if (r.Couvert > 0)
        {
            fees.Add(new OrderFee(FeeKind.Other, decimal.Round(r.Couvert, 2), "Couvert"));
        }

        // Taxa avulsa do módulo de origem (ex.: armazenagem da OS — F10-BE-07).
        if (r.OtherFee > 0)
        {
            fees.Add(new OrderFee(FeeKind.Other, decimal.Round(r.OtherFee, 2), string.IsNullOrWhiteSpace(r.OtherFeeLabel) ? "Outras despesas" : r.OtherFeeLabel.Trim()[..Math.Min(r.OtherFeeLabel.Trim().Length, 60)]));
        }

        var steps = new[]
        {
            order.SetCustomer(r.CustomerId, r.CustomerName, null),
            order.SetDetails(serviceType, string.IsNullOrWhiteSpace(r.Notes) ? r.Label : $"{r.Label} · {r.Notes}", null, null),
            order.ReplaceLines(drafts.Value),
            order.SetFees(fees),
        };
        if (steps.FirstOrDefault(s => s.IsFailure) is { } failure)
        {
            return failure.Error;
        }

        // RN-FOOD-06: a mesa só fecha quando os pagamentos cobrem o total calculado aqui.
        var paid = (r.Payments ?? []).Sum(p => p.Amount);
        if (paid != order.Total)
        {
            return Error.Validation(SalesPosService.PaymentMismatch.Code, $"{SalesPosService.PaymentMismatch.Message} Total: {order.Total:0.00}; pagamentos: {paid:0.00}.");
        }

        repository.Add(order);
        await repository.SaveChangesAsync(cancellationToken);
        var placed = await dispatcher.Send(new PlaceOrderCommand(order.Id), cancellationToken);
        if (placed.IsFailure)
        {
            return placed.Error;
        }

        foreach (var p in r.Payments ?? [])
        {
            var added = await dispatcher.Send(new AddOrderPaymentCommand(order.Id, p.Method, p.Amount, p.Received, p.Reference), cancellationToken);
            if (added.IsFailure)
            {
                return added.Error;
            }
        }

        var completed = await dispatcher.Send(new ChangeOrderStatusCommand(order.Id, nameof(OrderStatus.Completed), r.Label), cancellationToken);
        return completed.IsFailure ? completed.Error : new TableCloseResult(order.Id, completed.Value.Number ?? 0, completed.Value.Total);
    }
}
