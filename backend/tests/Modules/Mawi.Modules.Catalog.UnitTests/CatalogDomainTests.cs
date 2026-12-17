using Mawi.Modules.Catalog.Domain;

namespace Mawi.Modules.Catalog.UnitTests;

public sealed class CatalogItemTests
{
    private static readonly Guid Tenant = Guid.CreateVersion7();
    private static readonly DateTimeOffset Now = new(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);

    private static CatalogItem Shirt() => CatalogItem.Create(Tenant, ItemType.Product, "Camiseta Básica", "base", 59.9m).Value;

    [Fact]
    public void CA_CAT_01_gera_grade_tamanho_x_cor_com_sku()
    {
        var item = Shirt();

        var created = item.GenerateGrid([("Tamanho", ["P", "M", "G"]), ("Cor", ["Azul", "Preto"])]).Value;

        created.Count.ShouldBe(6);
        item.Variants.Select(v => v.Sku).ShouldContain("BASE-P-AZU");
        item.Variants.Select(v => v.Sku).ShouldContain("BASE-G-PRE");
        item.Variants.First().Label.ShouldBe("P / Azul");
    }

    [Fact]
    public void Gerar_grade_de_novo_nao_duplica_e_acrescenta_novas_combinacoes()
    {
        var item = Shirt();
        item.GenerateGrid([("Tamanho", ["P", "M"])]);
        var again = item.GenerateGrid([("Tamanho", ["P", "M", "GG"])]).Value;
        again.Count.ShouldBe(1);
        item.Variants.Count.ShouldBe(3);
    }

    [Fact]
    public void F2_BE_21_alteracao_gera_um_unico_evento_de_item_alterado()
    {
        var item = Shirt();
        item.MarkUpdated();
        item.DomainEvents.OfType<CatalogItemUpdated>().ShouldBeEmpty(); // recém-criado: só o evento de criação

        item.ClearDomainEvents();
        item.MarkUpdated();
        item.Deactivate();
        var updated = item.DomainEvents.OfType<CatalogItemUpdated>().ShouldHaveSingleItem();
        updated.ItemId.ShouldBe(item.Id);
    }

    [Fact]
    public void Servico_tem_grade_por_porte_e_agenda_kit_nao_tem_grade()
    {
        // RN-SCH-06: banho do pet por porte (decisão registrada em docs/32, histórico de 29/11/2026).
        var service = CatalogItem.Create(Tenant, ItemType.Service, "Banho pet", null, 45m, "UN").Value;
        service.GenerateGrid([("Porte", ["P", "G"])]).Value.Count.ShouldBe(2);
        CatalogItem.Create(Tenant, ItemType.Kit, "Kit presente", null, 99m, "UN").Value.GenerateGrid([("Tamanho", ["P"])]).IsFailure.ShouldBeTrue();
        service.TrackStock.ShouldBeFalse();
        service.Channels.ShouldContain("scheduling");
        service.SetService(new ServiceSettings(30, 0, 10, false, 20)).IsSuccess.ShouldBeTrue();
        service.SetService(new ServiceSettings(2, 0, 0, false, null)).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void RN_CAT_04_historico_de_preco_do_item_e_da_variacao()
    {
        var item = Shirt();
        var user = Guid.CreateVersion7();
        item.ChangePrice(64.9m, 30m, 79.9m, Now, user).IsSuccess.ShouldBeTrue();
        item.ChangePrice(64.9m, 31m, null, Now, user); // mesmo preço: não registra

        var variant = item.GenerateGrid([("Tamanho", ["GG"])]).Value[0];
        item.UpdateVariant(variant.Id, null, "7891234567890", 69.9m, true, Now, user).IsSuccess.ShouldBeTrue();

        item.PriceHistory.Count.ShouldBe(2);
        item.PriceHistory[0].ShouldBe(new PriceChange(Now, null, 59.9m, 64.9m, user));
        item.PriceOf(variant.Id).ShouldBe(69.9m);
        item.PriceOf(null).ShouldBe(64.9m);
        item.ChangePrice(-1, null, null, Now, user).IsFailure.ShouldBeTrue();
        item.ChangePrice(1.23456m, null, null, Now, user).Error.Code.ShouldBe("catalog.price_precision");
    }

    [Fact]
    public void Unidade_por_peso_e_fracionada_por_padrao()
    {
        CatalogItem.Create(Tenant, ItemType.Product, "Muçarela", null, 49m, "kg").Value.Fractional.ShouldBeTrue();
        CatalogItem.Create(Tenant, ItemType.Product, "X", null, 1m, "LITROS").IsFailure.ShouldBeTrue();
    }

    [Theory]
    [InlineData("12345678", null, null, 0, true)]
    [InlineData("1234567", null, null, 0, false)]
    [InlineData("12345678", "1234567", "5102", 0, true)]
    [InlineData("12345678", null, "9999", 0, false)]
    [InlineData("12345678", null, null, 9, false)]
    public void Validacao_fiscal(string ncm, string? cest, string? cfop, int origin, bool ok) =>
        Shirt().SetFiscal(new FiscalData(ncm, cest, cfop, origin, "102", null, null)).IsSuccess.ShouldBe(ok);

    [Fact]
    public void Codigos_de_equivalencia_normalizados_para_busca()
    {
        var item = CatalogItem.Create(Tenant, ItemType.Product, "Pastilha de freio", "PF-01", 89m).Value;
        item.SetCrossReferences(["bosch 0 986 bb0 123", "BOSCH0986BB0123", "  "]);
        item.CrossReferences.ShouldBe(["BOSCH0986BB0123"]);
    }

    [Fact]
    public void Kit_nao_pode_conter_ele_mesmo()
    {
        var kit = CatalogItem.Create(Tenant, ItemType.Kit, "Combo", null, 30m).Value;
        kit.SetKitComponents([new KitComponent(kit.Id, 1, false)]).IsFailure.ShouldBeTrue();
        kit.SetKitComponents([new KitComponent(Guid.CreateVersion7(), 1, false), new KitComponent(Guid.CreateVersion7(), 1, true)]).IsSuccess.ShouldBeTrue();
    }
}

public sealed class ModifierGroupTests
{
    private static readonly Guid Tenant = Guid.CreateVersion7();

    [Fact]
    public void CA_FOOD_01_meio_a_meio_pelo_sabor_mais_caro()
    {
        var calabresa = new Modifier(Guid.CreateVersion7(), "Calabresa", 50m, null, true);
        var camarao = new Modifier(Guid.CreateVersion7(), "Camarão", 70m, null, true);
        var flavors = ModifierGroup.Create(Tenant, "Sabores", 1, 2, false, ModifierPricing.Highest, [calabresa, camarao]).Value;

        flavors.Price([(calabresa.Id, 1), (camarao.Id, 1)]).Value.ShouldBe(70m);
        flavors.Price([(calabresa.Id, 1)]).Value.ShouldBe(50m);
    }

    [Fact]
    public void F5_BE_03_CA_FOOD_01_sabor_com_preco_e_limite_por_tamanho()
    {
        var broto = Guid.CreateVersion7();
        var grande = Guid.CreateVersion7();
        var calabresa = new Modifier(Guid.CreateVersion7(), "Calabresa", 35m, null, true, [new(grande, 50m)]);
        var camarao = new Modifier(Guid.CreateVersion7(), "Camarão", 45m, null, true, [new(grande, 70m)]);
        var portuguesa = new Modifier(Guid.CreateVersion7(), "Portuguesa", 40m, null, true, [new(grande, 60m)]);
        var flavors = ModifierGroup.Create(Tenant, "Sabores", 1, 4, false, ModifierPricing.Highest, [calabresa, camarao, portuguesa]).Value;
        flavors.Configure(ModifierGroupKind.PizzaFlavors, [new(broto, 1), new(grande, 3)]).IsSuccess.ShouldBeTrue();

        // Grande meio Calabresa (R$ 50) / meio Camarão (R$ 70) pelo maior = R$ 70.
        flavors.Price([(calabresa.Id, 1), (camarao.Id, 1)], grande).Value.ShouldBe(70m);
        // Broto aceita só 1 sabor e usa o preço base do sabor.
        flavors.Price([(calabresa.Id, 1), (camarao.Id, 1)], broto).IsFailure.ShouldBeTrue();
        flavors.Price([(camarao.Id, 1)], broto).Value.ShouldBe(45m);
        // Grande até 3 sabores; sem tamanho vale o máximo do grupo (4).
        flavors.Price([(calabresa.Id, 1), (camarao.Id, 1), (portuguesa.Id, 1)], grande).Value.ShouldBe(70m);
        // Pizza nunca passa de 4 sabores.
        flavors.Configure(ModifierGroupKind.PizzaFlavors, [new(grande, 5)]).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Media_dos_sabores()
    {
        var a = new Modifier(Guid.CreateVersion7(), "A", 50m, null, true);
        var b = new Modifier(Guid.CreateVersion7(), "B", 65m, null, true);
        var group = ModifierGroup.Create(Tenant, "Sabores", 2, 2, false, ModifierPricing.Average, [a, b]).Value;
        group.Price([(a.Id, 1), (b.Id, 1)]).Value.ShouldBe(57.5m);
    }

    [Fact]
    public void CA_FOOD_02_respeita_minimo_e_maximo()
    {
        var options = Enumerable.Range(1, 4).Select(i => new Modifier(Guid.CreateVersion7(), $"Molho {i}", 0m, null, true)).ToList();
        var sauces = ModifierGroup.Create(Tenant, "Escolha 2 molhos", 1, 2, false, ModifierPricing.Sum, options).Value;

        sauces.Price([]).Error.Message.ShouldBe("Escolha 2 molhos: escolha de 1 a 2.");
        sauces.Price([(options[0].Id, 1), (options[1].Id, 1), (options[2].Id, 1)]).IsFailure.ShouldBeTrue();
        sauces.Price([(options[0].Id, 2)]).IsFailure.ShouldBeTrue(); // não permite repetir
        sauces.Price([(options[0].Id, 1), (options[1].Id, 1)]).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Adicionais_somam_e_podem_repetir()
    {
        var bacon = new Modifier(Guid.CreateVersion7(), "Bacon", 4m, null, true);
        var cheddar = new Modifier(Guid.CreateVersion7(), "Cheddar", 3m, null, false);
        var extras = ModifierGroup.Create(Tenant, "Adicionais", 0, 5, true, ModifierPricing.Sum, [bacon, cheddar]).Value;

        extras.Price([(bacon.Id, 2)]).Value.ShouldBe(8m);
        extras.Price([]).Value.ShouldBe(0m);
        extras.Price([(cheddar.Id, 1)]).Error.Code.ShouldBe("catalog.option_unavailable");
    }

    [Fact]
    public void Grupo_invalido_e_rejeitado()
    {
        ModifierGroup.Create(Tenant, "X", 3, 2, false, ModifierPricing.Sum, [new Modifier(Guid.Empty, "a", 0, null, true)]).IsFailure.ShouldBeTrue();
        ModifierGroup.Create(Tenant, "X", 0, 1, false, ModifierPricing.Sum, []).IsFailure.ShouldBeTrue();
    }
}
