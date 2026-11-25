using Orbe.Modules.Catalog.Domain;

namespace Orbe.Modules.Catalog.UnitTests;

public sealed class PricingTests
{
    private static readonly Guid Tenant = Guid.CreateVersion7();
    private static readonly Guid Beer = Guid.CreateVersion7();
    private static readonly Guid Wine = Guid.CreateVersion7();
    private static readonly Guid Beers = Guid.CreateVersion7();
    private static readonly TimeZoneInfo Sp = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    // Quarta-feira, 25/11/2026 15:00 em São Paulo (18:00 UTC).
    private static readonly DateTimeOffset Wednesday3pm = new(2026, 11, 25, 18, 0, 0, TimeSpan.Zero);

    private static PricingContext Ctx(DateTimeOffset? at = null, string? channel = "pos", Guid? customer = null, params string[] tags) =>
        new(at ?? Wednesday3pm, channel, null, customer, tags.ToHashSet(), Sp);

    private static PricedLine Line(int i, Guid item, decimal qty, decimal price, Guid? category = null) => new(i, item, null, category, qty, price);

    private static Promotion Promo(PromotionDefinition d) => Promotion.Create(Tenant, d).Value;

    [Fact]
    public void CA_CAT_02_leve_3_pague_2_na_categoria_cervejas()
    {
        var promo = Promo(new PromotionDefinition("Leve 3 pague 2", PromotionKind.BuyXPayY, 0, 3, 2, CategoryIds: [Beers]));
        var quote = PriceEngine.Quote(Ctx(), [Line(0, Beer, 3, 10m, Beers)], [], [promo]);
        quote.Discount.ShouldBe(10m);
        quote.Total.ShouldBe(20m);
        quote.Lines[0].PromotionName.ShouldBe("Leve 3 pague 2");
    }

    [Fact]
    public void Leve_x_pague_y_soma_itens_diferentes_da_categoria_e_da_gratis_o_mais_barato()
    {
        var other = Guid.CreateVersion7();
        var promo = Promo(new PromotionDefinition("Leve 3 pague 2", PromotionKind.BuyXPayY, 0, 3, 2, CategoryIds: [Beers]));
        var quote = PriceEngine.Quote(Ctx(), [Line(0, Beer, 2, 10m, Beers), Line(1, other, 1, 8m, Beers), Line(2, Wine, 1, 50m)], [], [promo]);
        quote.Discount.ShouldBe(8m);
        quote.Lines.Single(l => l.Index == 1).Discount.ShouldBe(8m);
        quote.Lines.Single(l => l.Index == 2).Discount.ShouldBe(0m);
    }

    [Fact]
    public void RN_CAT_02_tabela_do_cliente_vence_a_do_canal_e_a_faixa_de_quantidade()
    {
        var customer = Guid.CreateVersion7();
        var channel = PriceList.Create(Tenant, "Loja online", null, null, "ecommerce", null, null, null, [new PriceListEntry(Wine, null, 1, 45m)]).Value;
        var wholesale = PriceList.Create(Tenant, "Atacado", null, "revenda", null, null, null, null, [new PriceListEntry(Wine, null, 1, 42m), new PriceListEntry(Wine, null, 12, 38m)]).Value;
        var vip = PriceList.Create(Tenant, "Cliente VIP", customer, null, null, null, null, null, [new PriceListEntry(Wine, null, 1, 40m)]).Value;
        var lists = new[] { channel, wholesale, vip };

        PriceEngine.Quote(Ctx(channel: "pos"), [Line(0, Wine, 1, 50m)], lists, []).Lines[0].UnitPrice.ShouldBe(50m);
        PriceEngine.Quote(Ctx(channel: "ecommerce"), [Line(0, Wine, 1, 50m)], lists, []).Lines[0].UnitPrice.ShouldBe(45m);
        PriceEngine.Quote(Ctx(channel: "ecommerce", tags: "revenda"), [Line(0, Wine, 6, 50m)], lists, []).Lines[0].UnitPrice.ShouldBe(42m);
        PriceEngine.Quote(Ctx(channel: "ecommerce", tags: "revenda"), [Line(0, Wine, 12, 50m)], lists, []).Lines[0].UnitPrice.ShouldBe(38m);
        var q = PriceEngine.Quote(Ctx(channel: "ecommerce", customer: customer, tags: "revenda"), [Line(0, Wine, 1, 50m)], lists, []);
        q.Lines[0].UnitPrice.ShouldBe(40m);
        q.Lines[0].PriceListId.ShouldBe(vip.Id);
    }

    [Fact]
    public void Tabela_fora_da_vigencia_nao_vale()
    {
        var list = PriceList.Create(Tenant, "Black Friday", null, null, null, null, Wednesday3pm.AddDays(1), Wednesday3pm.AddDays(3), [new PriceListEntry(Wine, null, 1, 30m)]).Value;
        PriceEngine.Quote(Ctx(), [Line(0, Wine, 1, 50m)], [list], []).Lines[0].UnitPrice.ShouldBe(50m);
        PriceEngine.Quote(Ctx(Wednesday3pm.AddDays(2)), [Line(0, Wine, 1, 50m)], [list], []).Lines[0].UnitPrice.ShouldBe(30m);
    }

    [Fact]
    public void Happy_hour_vale_so_no_dia_e_horario_inclusive_virando_a_meia_noite()
    {
        var happy = Promo(new PromotionDefinition("Happy hour", PromotionKind.Percent, 20, ItemIds: [Beer], DaysOfWeek: [3], StartTime: new TimeOnly(17, 0), EndTime: new TimeOnly(1, 0)));
        decimal Discount(DateTimeOffset at) => PriceEngine.Quote(Ctx(at), [Line(0, Beer, 1, 10m)], [], [happy]).Discount;

        Discount(Wednesday3pm).ShouldBe(0m);
        Discount(Wednesday3pm.AddHours(3)).ShouldBe(2m); // 18h quarta
        Discount(Wednesday3pm.AddHours(9.5)).ShouldBe(2m); // 00h30 de quinta ainda é a noite de quarta
        Discount(Wednesday3pm.AddHours(10.5)).ShouldBe(0m); // 01h30
        Discount(Wednesday3pm.AddDays(1).AddHours(3)).ShouldBe(0m); // quinta 18h
    }

    [Fact]
    public void Promocoes_nao_acumulam_na_mesma_linha_vence_a_de_maior_desconto()
    {
        var ten = Promo(new PromotionDefinition("10%", PromotionKind.Percent, 10));
        var fixedPrice = Promo(new PromotionDefinition("Vinho a 35", PromotionKind.FixedPrice, 35, ItemIds: [Wine]));
        var quote = PriceEngine.Quote(Ctx(), [Line(0, Wine, 2, 50m), Line(1, Beer, 1, 10m)], [], [ten, fixedPrice]);
        quote.Lines[0].PromotionName.ShouldBe("Vinho a 35");
        quote.Lines[0].Discount.ShouldBe(30m);
        quote.Lines[1].PromotionName.ShouldBe("10%");
        quote.Lines[1].Discount.ShouldBe(1m);
        quote.Total.ShouldBe(79m);
    }

    [Fact]
    public void Limite_por_pedido_canal_e_frete_gratis()
    {
        var limited = Promo(new PromotionDefinition("R$ 5 off", PromotionKind.Amount, 5, ItemIds: [Wine], MaxUnitsPerOrder: 2, Channels: ["ecommerce"]));
        var shipping = Promo(new PromotionDefinition("Frete grátis vinhos", PromotionKind.FreeShipping, 0, ItemIds: [Wine]));
        PriceEngine.Quote(Ctx(channel: "pos"), [Line(0, Wine, 4, 50m)], [], [limited]).Discount.ShouldBe(0m);
        var q = PriceEngine.Quote(Ctx(channel: "ecommerce"), [Line(0, Wine, 4, 50m)], [], [limited, shipping]);
        q.Discount.ShouldBe(10m);
        q.FreeShipping.ShouldBeTrue();
    }

    [Fact]
    public void Validacoes_da_promocao_e_da_tabela()
    {
        Promotion.Create(Tenant, new PromotionDefinition("x", PromotionKind.Percent, 120)).IsFailure.ShouldBeTrue();
        Promotion.Create(Tenant, new PromotionDefinition("x", PromotionKind.BuyXPayY, 0, 2, 2)).IsFailure.ShouldBeTrue();
        Promotion.Create(Tenant, new PromotionDefinition("x", PromotionKind.Percent, 10, StartTime: new TimeOnly(10, 0))).Error.Code.ShouldBe("catalog.pricing.invalid_hours");
        PriceList.Create(Tenant, "x", null, null, null, null, null, null, [new PriceListEntry(Wine, null, 1, 10m), new PriceListEntry(Wine, null, 1, 9m)]).Error.Code.ShouldBe("catalog.pricing.duplicated_entry");
    }
}
