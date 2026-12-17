using Mawi.Modules.Sales.Domain;

namespace Mawi.Modules.Sales.UnitTests;

public sealed class CouponTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 20, 0, 0, TimeSpan.Zero);

    private static Coupon New(CouponKind kind, decimal value, decimal? min = null, decimal? cap = null, int? maxUses = null, int? perCustomer = null, bool first = false, string[]? channels = null)
    {
        var c = Coupon.Create(Guid.CreateVersion7(), " bem-vindo 10 ").Value;
        c.Update(null, kind, value, min, cap, maxUses, perCustomer, first, Now.AddDays(-1), Now.AddDays(30), channels ?? [], true).IsSuccess.ShouldBeTrue();
        return c;
    }

    [Fact]
    public void Codigo_normalizado_sem_espaco_e_em_maiusculas()
    {
        New(CouponKind.Percent, 10).Code.ShouldBe("BEMVINDO10");
        Coupon.Create(Guid.CreateVersion7(), "ab").IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Percentual_com_teto_valor_fixo_e_frete_gratis()
    {
        New(CouponKind.Percent, 10).Evaluate(200m, null, Now, null, null).Value.Discount.ShouldBe(20m);
        New(CouponKind.Percent, 10, cap: 15).Evaluate(200m, null, Now, null, null).Value.Discount.ShouldBe(15m);
        New(CouponKind.Amount, 50).Evaluate(30m, null, Now, null, null).Value.Discount.ShouldBe(30m); // nunca maior que o pedido
        var shipping = New(CouponKind.FreeShipping, 0).Evaluate(80m, null, Now, null, null).Value;
        shipping.FreeShipping.ShouldBeTrue();
        shipping.Discount.ShouldBe(0m);
    }

    [Fact]
    public void Regras_de_minimo_canal_validade_e_limite()
    {
        New(CouponKind.Amount, 10, min: 100).Evaluate(99.9m, null, Now, null, null).Error.Code.ShouldBe("sales.coupon_minimum");
        New(CouponKind.Amount, 10, channels: ["ecommerce"]).Evaluate(100m, "pos", Now, null, null).Error.Code.ShouldBe("sales.coupon_channel");
        New(CouponKind.Amount, 10).Evaluate(100m, null, Now.AddDays(31), null, null).Error.Code.ShouldBe("sales.coupon_expired");

        var limited = New(CouponKind.Amount, 10, maxUses: 1);
        limited.RegisterUse();
        limited.Evaluate(100m, null, Now, null, null).Error.Code.ShouldBe("sales.coupon_exhausted");
    }

    [Fact]
    public void Primeira_compra_e_limite_por_cliente_exigem_cliente_identificado()
    {
        var first = New(CouponKind.Percent, 15, first: true);
        first.Evaluate(100m, null, Now, null, null).Error.Code.ShouldBe("sales.coupon_needs_customer");
        first.Evaluate(100m, null, Now, 0, 2).Error.Code.ShouldBe("sales.coupon_first_purchase");
        first.Evaluate(100m, null, Now, 0, 0).Value.Discount.ShouldBe(15m);

        New(CouponKind.Amount, 5, perCustomer: 1).Evaluate(100m, null, Now, 1, 3).Error.Code.ShouldBe("sales.coupon_customer_limit");
    }

    [Fact]
    public void No_pedido_o_cupom_soma_ao_desconto_manual_no_rateio_e_frete_gratis_zera_a_entrega()
    {
        var order = Order.Create(Guid.CreateVersion7(), SalesChannel.Phone, ServiceType.Delivery, null, null, Now);
        order.ReplaceLines([(Guid.CreateVersion7(), null, "A", null, "UN", null, false, 1m, 60m, 0m, null), (Guid.CreateVersion7(), null, "B", null, "UN", null, false, 1m, 40m, 0m, null)]);
        order.SetDetails(ServiceType.Delivery, null, new DeliveryInfo("01001-000", "Praça da Sé", "1", null, "Sé", "São Paulo", "SP", null), null);
        order.SetFees([new OrderFee(FeeKind.Delivery, 8m, null)]);
        order.ApplyDiscount(10m, null, "Fidelidade", canExceedLimit: false);

        order.ApplyCoupon(new CouponApplication("BEMVINDO10", 9m, false, "10%")).IsSuccess.ShouldBeTrue();
        order.Total.ShouldBe(100m - 10m - 9m + 8m);
        order.Lines.Sum(l => l.AllocatedDiscount).ShouldBe(19m);

        order.ApplyCoupon(new CouponApplication("FRETEGRATIS", 0m, true, "Frete grátis"));
        order.FeesTotal.ShouldBe(0m);
        order.Total.ShouldBe(90m);
    }
}
