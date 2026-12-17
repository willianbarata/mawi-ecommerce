using Mawi.Modules.Sales.Domain;

namespace Mawi.Modules.Sales.UnitTests;

public sealed class OrderTests
{
    private static readonly Guid Tenant = Guid.CreateVersion7();
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 20, 0, 0, TimeSpan.Zero);

    private static Order Draft(params (string Name, decimal Qty, decimal Price)[] lines)
    {
        var order = Order.Create(Tenant, SalesChannel.Phone, ServiceType.Takeout, null, null, Now);
        order.ReplaceLines(lines.Select(l => new OrderLineDraft(Guid.CreateVersion7(), (Guid?)null, l.Name, (string?)null, "UN", (string?)null, true, l.Qty, l.Price, 0m, (string?)null))).IsSuccess.ShouldBeTrue();
        return order;
    }

    private static readonly DeliveryInfo Address = new("01001-000", "Praça da Sé", "1", null, "Sé", "São Paulo", "SP", null);

    [Fact]
    public void CA_SAL_01_pedido_de_100_com_10_por_cento_de_desconto_e_entrega_de_8_totaliza_98()
    {
        var order = Draft(("Pizza", 2, 50m));
        order.SetDetails(ServiceType.Delivery, null, Address, null).IsSuccess.ShouldBeTrue();
        order.ApplyDiscount(null, 10m, "Cliente fiel", canExceedLimit: false).IsSuccess.ShouldBeTrue();
        order.SetFees([new OrderFee(FeeKind.Delivery, 8m, "Taxa de entrega")]).IsSuccess.ShouldBeTrue();

        order.Subtotal.ShouldBe(100m);
        order.DiscountAmount.ShouldBe(10m);
        order.Total.ShouldBe(98m);
    }

    [Fact]
    public void RN_SAL_04_rateio_do_desconto_poe_os_centavos_no_item_de_maior_valor()
    {
        var order = Draft(("A", 1, 10m), ("B", 1, 10m), ("C", 1, 30m));
        order.ApplyDiscount(10m, null, "Arredondamento", canExceedLimit: true).IsSuccess.ShouldBeTrue();

        order.Lines.Sum(l => l.AllocatedDiscount).ShouldBe(10m);
        order.Lines.Select(l => l.AllocatedDiscount).ShouldBe([2m, 2m, 6m]);

        var odd = Draft(("A", 1, 10m), ("B", 1, 10m), ("C", 1, 10m));
        odd.ApplyDiscount(1m, null, "Centavos", canExceedLimit: true);
        odd.Lines.Sum(l => l.AllocatedDiscount).ShouldBe(1m);
        odd.Lines.Max(l => l.AllocatedDiscount).ShouldBe(0.34m);
    }

    [Fact]
    public void RN_SAL_02_desconto_acima_de_10_por_cento_exige_supervisor_e_motivo()
    {
        var order = Draft(("Camiseta", 1, 100m));
        order.ApplyDiscount(15m, null, "Pedido do cliente", canExceedLimit: false).Error.Code.ShouldBe("sales.discount_needs_supervisor");
        order.ApplyDiscount(15m, null, "Pedido do cliente", canExceedLimit: true).IsSuccess.ShouldBeTrue();
        order.ApplyDiscount(5m, null, null, canExceedLimit: true).Error.Code.ShouldBe("sales.discount_reason_required");
        order.ApplyDiscount(150m, null, "x", canExceedLimit: true).Error.Code.ShouldBe("sales.invalid_discount");
    }

    [Fact]
    public void Trocar_itens_recalcula_o_rateio_e_nunca_deixa_o_desconto_maior_que_o_pedido()
    {
        var order = Draft(("A", 1, 100m));
        order.ApplyDiscount(50m, null, "Promoção", canExceedLimit: true);
        order.ReplaceLines([new OrderLineDraft(Guid.CreateVersion7(), null, "B", null, "UN", null, true, 1m, 20m, 0m, null)]);

        order.DiscountAmount.ShouldBe(20m);
        order.Total.ShouldBe(0m);
    }

    [Fact]
    public void RN_SAL_05_so_recebe_numero_ao_sair_do_rascunho_e_rascunho_vazio_nao_sai()
    {
        var empty = Order.Create(Tenant, SalesChannel.Pos, ServiceType.Counter, null, null, Now);
        empty.Place(1, Now, null).Error.Code.ShouldBe("sales.order_empty");
        empty.Number.ShouldBeNull();

        var order = Draft(("Pizza", 1, 50m));
        order.Place(42, Now, null).IsSuccess.ShouldBeTrue();
        order.Number.ShouldBe(42);
        order.Status.ShouldBe(OrderStatus.Placed);
        order.ReplaceLines([]).Error.Code.ShouldBe("sales.order_not_editable");
    }

    [Fact]
    public void Fluxo_so_anda_para_frente_e_pode_pular_etapas_que_o_canal_nao_usa()
    {
        var order = Draft(("Pizza", 1, 50m));
        order.Place(1, Now, null);
        order.Advance(OrderStatus.InPreparation, Now, null, null).IsSuccess.ShouldBeTrue();
        order.Advance(OrderStatus.Confirmed, Now, null, null).Error.Code.ShouldBe("sales.invalid_transition");
        order.Advance(OrderStatus.Completed, Now, null, null).IsSuccess.ShouldBeTrue();
        order.CompletedAt.ShouldBe(Now);
        order.History.Select(h => h.Status).ShouldBe([OrderStatus.Draft, OrderStatus.Placed, OrderStatus.InPreparation, OrderStatus.Completed]);
        order.Cancel("desistiu", Now, null, isSupervisor: true).Error.Code.ShouldBe("sales.invalid_transition");
    }

    [Fact]
    public void RN_SAL_03_pedido_pago_so_e_cancelado_por_supervisor()
    {
        var order = Draft(("Pizza", 1, 50m));
        order.Place(1, Now, null);
        order.AddPayment(PaymentMethod.Pix, 50m, null, null, Now, null).IsSuccess.ShouldBeTrue();

        order.Cancel("Cliente desistiu", Now, null, isSupervisor: false).Error.Code.ShouldBe("sales.cancel_paid_needs_supervisor");
        order.Cancel(" ", Now, null, isSupervisor: true).Error.Code.ShouldBe("sales.cancel_reason_required");
        order.Cancel("Cliente desistiu", Now, null, isSupervisor: true).IsSuccess.ShouldBeTrue();
        order.DomainEvents.OfType<OrderCanceled>().Single().WasPaid.ShouldBeTrue();
    }

    [Fact]
    public void Pagamento_em_dinheiro_calcula_troco_e_divide_formas()
    {
        var order = Draft(("Pizza", 1, 56.9m));
        order.Place(1, Now, null);

        var cash = order.AddPayment(PaymentMethod.Cash, 40m, 50m, null, Now, null).Value;
        cash.Change.ShouldBe(10m);
        order.PaymentStatus.ShouldBe(PaymentStatus.PartiallyPaid);
        order.Balance.ShouldBe(16.9m);

        order.AddPayment(PaymentMethod.CreditCard, 20m, null, null, Now, null).IsFailure.ShouldBeTrue(); // maior que o saldo
        order.AddPayment(PaymentMethod.CreditCard, 16.9m, 20m, null, Now, null).Error.Code.ShouldBe("sales.invalid_change"); // troco só no dinheiro
        order.AddPayment(PaymentMethod.CreditCard, 16.9m, null, "NSU 123", Now, null).IsSuccess.ShouldBeTrue();

        order.PaymentStatus.ShouldBe(PaymentStatus.Paid);
        order.DomainEvents.OfType<OrderPaid>().ShouldHaveSingleItem();
    }

    [Fact]
    public void Entrega_exige_endereco()
    {
        var order = Draft(("Pizza", 1, 50m));
        order.SetDetails(ServiceType.Delivery, null, null, null).Error.Code.ShouldBe("sales.delivery_address_required");
        order.SetDetails(ServiceType.Delivery, "Interfone 12", Address, null).IsSuccess.ShouldBeTrue();
        order.SetDetails(ServiceType.Takeout, null, Address, null).IsSuccess.ShouldBeTrue();
        order.Delivery.ShouldBeNull(); // retirada não guarda endereço
    }
}
