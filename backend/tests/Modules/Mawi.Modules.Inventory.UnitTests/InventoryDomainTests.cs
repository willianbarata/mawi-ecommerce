using Mawi.Modules.Inventory.Application;
using Mawi.Modules.Inventory.Domain;

namespace Mawi.Modules.Inventory.UnitTests;

public sealed class InventoryDomainTests
{
    private static readonly Guid Tenant = Guid.CreateVersion7();
    private static readonly Guid Item = Guid.CreateVersion7();
    private static readonly Guid Location = Guid.CreateVersion7();
    private static readonly DateTimeOffset Now = new(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);

    private static StockItem NewStock() => StockItem.Create(Tenant, Item, null, Location);

    [Fact]
    public void RN_INV_02_custo_medio_ponderado_recalculado_na_entrada()
    {
        var s = NewStock();
        s.Apply(MovementKind.PurchaseIn, 10, 5m, true, new MovementSource(), Now).IsSuccess.ShouldBeTrue();
        s.Apply(MovementKind.PurchaseIn, 10, 7m, true, new MovementSource(), Now).IsSuccess.ShouldBeTrue();
        s.AverageCost.ShouldBe(6m);
        s.OnHand.ShouldBe(20m);

        // Venda não muda o custo médio e o movimento sai pelo custo médio.
        var sale = s.Apply(MovementKind.Sale, -5, null, true, new MovementSource(), Now).Value;
        s.AverageCost.ShouldBe(6m);
        sale.UnitCost.ShouldBe(6m);
        sale.BalanceAfter.ShouldBe(15m);
    }

    [Fact]
    public void RN_INV_02_saldo_negativo_nao_contamina_o_custo()
    {
        var s = NewStock();
        s.Apply(MovementKind.Sale, -3, null, true, new MovementSource(), Now);
        s.Apply(MovementKind.PurchaseIn, 10, 8m, true, new MovementSource(), Now);
        s.AverageCost.ShouldBe(8m);
        s.OnHand.ShouldBe(7m);
    }

    [Fact]
    public void RN_INV_04_bloqueia_saldo_negativo_quando_o_local_nao_permite()
    {
        var s = NewStock();
        s.Apply(MovementKind.PurchaseIn, 2, 1m, false, new MovementSource(), Now);
        s.Apply(MovementKind.Sale, -3, null, false, new MovementSource(), Now).Error.Code.ShouldBe("inventory.insufficient_stock");
        s.OnHand.ShouldBe(2m);
        s.Apply(MovementKind.Sale, -3, null, true, new MovementSource(), Now).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void RN_INV_07_evento_de_minimo_so_ao_cruzar_o_limite()
    {
        var s = NewStock();
        s.SetLimits(5, 20, "Rua 3 / Prateleira B").IsSuccess.ShouldBeTrue();
        s.Apply(MovementKind.PurchaseIn, 10, 1m, true, new MovementSource(), Now);
        s.ClearDomainEvents();

        s.Apply(MovementKind.Sale, -6, null, true, new MovementSource(), Now);
        s.DomainEvents.OfType<StockBelowMinimumDomainEvent>().Count().ShouldBe(1);
        s.ClearDomainEvents();

        s.Apply(MovementKind.Sale, -1, null, true, new MovementSource(), Now);
        s.DomainEvents.OfType<StockBelowMinimumDomainEvent>().ShouldBeEmpty();
        s.IsBelowMinimum.ShouldBeTrue();
        s.SetLimits(10, 5, null).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void RN_INV_03_reserva_respeita_disponivel()
    {
        var s = NewStock();
        s.Apply(MovementKind.PurchaseIn, 3, 1m, true, new MovementSource(), Now);
        s.Reserve(2, false).IsSuccess.ShouldBeTrue();
        s.Available.ShouldBe(1m);
        s.Reserve(2, false).Error.Code.ShouldBe("inventory.insufficient_stock");
        s.Release(5);
        s.Reserved.ShouldBe(0m);
    }

    [Fact]
    public void RN_INV_06_fefo_consome_primeiro_o_que_vence_antes()
    {
        var late = Lot.Create(Tenant, Item, null, Location, "L-TARDE", null, new DateOnly(2027, 6, 1)).Value;
        var early = Lot.Create(Tenant, Item, null, Location, "L-CEDO", null, new DateOnly(2026, 12, 10)).Value;
        var none = Lot.Create(Tenant, Item, null, Location, "L-SEM", null, null).Value;
        late.Change(5);
        early.Change(3);
        none.Change(10);

        var parts = Lot.AllocateFefo([late, none, early], 6);
        parts.Select(p => (p.Lot.Number, p.Quantity)).ShouldBe([("L-CEDO", 3m), ("L-TARDE", 3m)]);
        early.Change(-4).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Serie_normalizada_e_nao_vende_duas_vezes()
    {
        var serial = SerialNumber.Receive(Tenant, Item, null, Location, "35-209900-176148-1").Value;
        serial.Serial.ShouldBe("352099001761481");
        serial.MarkSold(Guid.CreateVersion7()).IsSuccess.ShouldBeTrue();
        serial.MarkSold(null).Error.Code.ShouldBe("inventory.serial_unavailable");
        serial.ReturnToStock(Location).IsSuccess.ShouldBeTrue();
        serial.Status.ShouldBe(SerialStatus.InStock);
    }

    [Fact]
    public void CA_INV_03_contagem_so_gera_divergencia_e_aprova_uma_vez()
    {
        var other = Guid.CreateVersion7();
        var count = InventoryCount.Open(Tenant, Location, null, true, [(Item, null, 10m), (other, null, 4m)]).Value;
        count.Record(Item, null, 3, add: true).IsSuccess.ShouldBeTrue();
        count.Record(Item, null, 5, add: true).IsSuccess.ShouldBeTrue();
        count.Lines.Single(l => l.ItemId == Item).Counted.ShouldBe(8m);

        // Item não contado não entra como divergência (não zera o saldo).
        count.Divergences.Select(d => (d.ItemId, d.Difference)).ShouldBe([(Item, -2m)]);

        count.Approve(null, Now).IsSuccess.ShouldBeTrue();
        count.Approve(null, Now).Error.Code.ShouldBe("inventory.count_closed");
        count.Record(Item, null, 1, false).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Entrada_rateia_frete_e_aplica_fator_de_conversao()
    {
        var entry = PurchaseEntry.Create(Tenant, Location, null);
        entry.SetInvoice("123", "1", null, Now, freight: 10m, otherCosts: 0m, null).IsSuccess.ShouldBeTrue();
        var box = entry.AddLine("CX12", "Refrigerante cx 12", null, null, "CX", 2, 60m).Value;
        var unit = entry.AddLine("UN1", "Avulso", null, null, "UN", 10, 4m).Value;
        entry.Link(box.Id, Item, null, 12).IsSuccess.ShouldBeTrue();

        entry.MarkPosted(Now).Error.Code.ShouldBe("inventory.entry_unlinked");
        entry.Link(unit.Id, Guid.CreateVersion7(), null, 1);

        // Produtos 160: caixa leva 120/160 do frete = 7,50 → (120 + 7,50) / 24 unidades.
        entry.LandedUnitCost(box).ShouldBe(5.3125m);
        entry.LandedUnitCost(unit).ShouldBe(4.25m);
        entry.MarkPosted(Now).IsSuccess.ShouldBeTrue();
        entry.AddLine(null, "x", null, null, null, 1, 1).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Chave_de_acesso_precisa_ter_44_digitos()
    {
        var entry = PurchaseEntry.Create(Tenant, Location, null);
        entry.SetInvoice("1", "1", "123", null, 0, 0, null).Error.Code.ShouldBe("inventory.invalid_access_key");
    }
}

public sealed class NfeXmlParserTests
{
    public const string Sample = """
        <?xml version="1.0" encoding="UTF-8"?>
        <nfeProc xmlns="http://www.portalfiscal.inf.br/nfe" versao="4.00">
          <NFe>
            <infNFe Id="NFe35261111222333000181550010000012341000012345" versao="4.00">
              <ide><serie>1</serie><nNF>1234</nNF><dhEmi>2026-11-20T10:00:00-03:00</dhEmi></ide>
              <emit><CNPJ>11222333000181</CNPJ><xNome>Distribuidora Exemplo Ltda</xNome><xFant>Dist Exemplo</xFant></emit>
              <det nItem="1">
                <prod><cProd>A-100</cProd><cEAN>7891234567895</cEAN><xProd>Muçarela 1kg</xProd><NCM>04061010</NCM><uCom>KG</uCom><qCom>10.0000</qCom><vUnCom>30.0000000000</vUnCom><vProd>300.00</vProd><vDesc>20.00</vDesc>
                  <rastro><nLote>LT1</nLote><qLote>6.000</qLote><dFab>2026-11-01</dFab><dVal>2027-01-10</dVal></rastro>
                  <rastro><nLote>LT2</nLote><qLote>4.000</qLote><dFab>2026-11-05</dFab><dVal>2027-01-20</dVal></rastro>
                </prod>
              </det>
              <det nItem="2">
                <prod><cProd>B-200</cProd><cEAN>SEM GTIN</cEAN><xProd>Caixa de pizza</xProd><NCM>48191000</NCM><uCom>UN</uCom><qCom>100</qCom><vUnCom>1.50</vUnCom><vProd>150.00</vProd></prod>
              </det>
              <total><ICMSTot><vFrete>15.00</vFrete><vSeg>0.00</vSeg><vOutro>2.00</vOutro><vIPI>3.00</vIPI><vST>0.00</vST></ICMSTot></total>
            </infNFe>
          </NFe>
        </nfeProc>
        """;

    [Fact]
    public void CA_INV_01_le_cabecalho_itens_lotes_e_despesas()
    {
        var doc = NfeXmlParser.Parse(Sample).Value;
        doc.AccessKey.ShouldBe("35261111222333000181550010000012341000012345");
        doc.Number.ShouldBe("1234");
        doc.SupplierDocument.ShouldBe("11222333000181");
        doc.Freight.ShouldBe(15m);
        doc.OtherCosts.ShouldBe(5m);
        doc.Items.Count.ShouldBe(2);
        doc.Items[0].UnitCost.ShouldBe(28m);
        doc.Items[0].Lots.Select(l => (l.Number, l.Quantity, l.ExpiresOn)).ShouldBe([("LT1", 6m, new DateOnly(2027, 1, 10)), ("LT2", 4m, new DateOnly(2027, 1, 20))]);
        doc.Items[1].Quantity.ShouldBe(100m);
    }

    [Fact]
    public void Rejeita_xml_invalido_e_dtd()
    {
        NfeXmlParser.Parse("não é xml").Error.Code.ShouldBe("inventory.invalid_xml");
        NfeXmlParser.Parse("<?xml version=\"1.0\"?><!DOCTYPE x [<!ENTITY e SYSTEM \"file:///c:/windows/win.ini\">]><x>&e;</x>").Error.Code.ShouldBe("inventory.invalid_xml");
        NfeXmlParser.Parse("<a/>").IsFailure.ShouldBeTrue();
    }
}
