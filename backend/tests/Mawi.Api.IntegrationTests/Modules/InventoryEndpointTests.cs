using System.Net;
using System.Net.Http.Json;
using Mawi.Api.IntegrationTests.Infrastructure;

namespace Mawi.Api.IntegrationTests.Modules;

[Collection(ApiCollection.Name)]
public sealed class InventoryEndpointTests(ApiFixture fixture)
{
    private const string Base = "/api/v1/inventory";

    private sealed record Location(Guid Id, string Name, bool IsDefault, bool AllowNegative);

    private sealed record Stock(Guid ItemId, Guid LocationId, string ItemName, decimal OnHand, decimal Available, decimal AverageCost, decimal? Minimum, string? Bin, bool BelowMinimum);

    private sealed record Paged<T>(List<T> Items, long TotalCount);

    private sealed record Movement(string Kind, decimal Quantity, decimal UnitCost, decimal BalanceAfter, string? Reason, string? LotNumber, string? Serial, string? DocumentType);

    private sealed record LotRow(string Number, DateOnly? ExpiresOn, decimal Quantity, Guid LocationId);

    private sealed record Alert(string Kind, Guid ItemId, decimal? SuggestedPurchase, string? LotNumber);

    private sealed record EntryLine(Guid Id, string? SupplierCode, decimal Quantity, Guid? ItemId, bool AutoLinked, string? LotNumber, decimal LandedUnitCost);

    private sealed record Entry(Guid Id, string Status, Guid? SupplierId, string? SupplierName, string? AccessKey, int UnlinkedLines, List<EntryLine> Lines);

    private sealed record CountLine(Guid ItemId, decimal? Expected, decimal? Counted, decimal? Difference);

    private sealed record Count(Guid Id, string Status, int Divergences, List<CountLine> Items);

    private sealed record SerialRow(string Serial, string Status, Guid? LocationId);

    private HttpClient Owner(Guid tenant) => fixture.Factory.ClientFor(tenant, "*");

    private static async Task<Guid> Created(HttpResponseMessage r)
    {
        r.StatusCode.ShouldBe(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return await r.Content.ReadFromJsonAsync<Guid>();
    }

    private static async Task Ok(HttpResponseMessage r) => r.IsSuccessStatusCode.ShouldBeTrue(await r.Content.ReadAsStringAsync());

    public static async Task<Guid> CreateProduct(HttpClient c, string name, bool fractional = false, string unit = "UN") =>
        await Created(await c.PostAsJsonAsync("/api/v1/catalog/items", new { type = "Product", name, sku = $"S{Guid.NewGuid():N}"[..12], price = 10m, unit, fractional, trackStock = true }));

    private static Task<HttpResponseMessage> Move(HttpClient c, object body) => c.PostAsJsonAsync($"{Base}/movements", body);

    private static async Task<Stock> StockOf(HttpClient c, Guid itemId, Guid? locationId = null) =>
        (await c.GetFromJsonAsync<Paged<Stock>>($"{Base}/stock?itemId={itemId}" + (locationId is null ? string.Empty : $"&locationId={locationId}")))!.Items.Single();

    [Fact]
    public async Task RN_INV_01_02_movimentos_custo_medio_e_kardex()
    {
        var c = Owner(Guid.CreateVersion7());
        var locations = await c.GetFromJsonAsync<List<Location>>($"{Base}/locations");
        locations!.ShouldHaveSingleItem().IsDefault.ShouldBeTrue();

        var item = await CreateProduct(c, "Óleo 5W30");
        await Ok(await Move(c, new { itemId = item, kind = "InitialBalance", quantity = 10, unitCost = 20m }));
        await Ok(await Move(c, new { itemId = item, kind = "PurchaseIn", quantity = 10, unitCost = 30m }));
        await Ok(await Move(c, new { itemId = item, kind = "Loss", quantity = 2, reason = "Embalagem furada" }));

        var stock = await StockOf(c, item);
        stock.OnHand.ShouldBe(18m);
        stock.AverageCost.ShouldBe(25m);
        stock.ItemName.ShouldBe("Óleo 5W30");

        (await Move(c, new { itemId = item, kind = "Adjustment", quantity = -1 })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Move(c, new { itemId = item, kind = "Sale", quantity = 1 })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Move(c, new { itemId = item, kind = "PurchaseIn", quantity = 1.5 })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var kardex = await c.GetFromJsonAsync<Paged<Movement>>($"{Base}/kardex/{item}");
        kardex!.Items.Select(m => (m.Kind, m.Quantity, m.BalanceAfter)).ShouldBe([("Loss", -2m, 18m), ("PurchaseIn", 10m, 20m), ("InitialBalance", 10m, 10m)]);
        kardex.Items[0].Reason.ShouldBe("Embalagem furada");
        kardex.Items[0].UnitCost.ShouldBe(25m);
    }

    [Fact]
    public async Task RN_INV_04_local_sem_negativo_e_transferencia_com_lote()
    {
        var c = Owner(Guid.CreateVersion7());
        var main = (await c.GetFromJsonAsync<List<Location>>($"{Base}/locations"))!.Single();
        var van = await Created(await c.PostAsJsonAsync($"{Base}/locations", new { name = "Carro do técnico", kind = "Vehicle", allowNegative = false }));

        var item = await CreateProduct(c, "Leite integral");
        await Ok(await Move(c, new { itemId = item, kind = "PurchaseIn", quantity = 5, unitCost = 4m, lotNumber = "l-a", lotExpiresOn = "2026-12-01" }));
        await Ok(await Move(c, new { itemId = item, kind = "PurchaseIn", quantity = 5, unitCost = 4m, lotNumber = "L-B", lotExpiresOn = "2027-02-01" }));

        // Transfere 7: FEFO leva 5 do L-A e 2 do L-B, e os lotes acompanham para o destino.
        await Ok(await c.PostAsJsonAsync($"{Base}/transfers", new { itemId = item, fromLocationId = main.Id, toLocationId = van, quantity = 7 }));
        (await StockOf(c, item, main.Id)).OnHand.ShouldBe(3m);
        (await StockOf(c, item, van)).OnHand.ShouldBe(7m);
        (await StockOf(c, item, van)).AverageCost.ShouldBe(4m);

        var lots = await c.GetFromJsonAsync<List<LotRow>>($"{Base}/lots?itemId={item}&locationId={van}");
        lots!.Select(l => (l.Number, l.Quantity)).ShouldBe([("L-A", 5m), ("L-B", 2m)]);

        var tooMuch = await c.PostAsJsonAsync($"{Base}/transfers", new { itemId = item, fromLocationId = van, toLocationId = main.Id, quantity = 8 });
        (await tooMuch.Content.ReadAsStringAsync()).ShouldContain("inventory.insufficient_stock");
        (await c.PostAsJsonAsync($"{Base}/transfers", new { itemId = item, fromLocationId = van, toLocationId = van, quantity = 1 })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task RN_INV_07_alertas_de_minimo_e_validade()
    {
        var c = Owner(Guid.CreateVersion7());
        var item = await CreateProduct(c, "Fermento");
        await Ok(await c.PutAsJsonAsync($"{Base}/stock/limits", new { itemId = item, minimum = 10, maximum = 30, bin = "Rua 1 / P2" }));
        await Ok(await Move(c, new { itemId = item, kind = "PurchaseIn", quantity = 4, unitCost = 2m, lotNumber = "F1", lotExpiresOn = DateTime.UtcNow.AddDays(5).ToString("yyyy-MM-dd") }));

        var stock = await StockOf(c, item);
        stock.BelowMinimum.ShouldBeTrue();
        stock.Bin.ShouldBe("Rua 1 / P2");

        var alerts = (await c.GetFromJsonAsync<List<Alert>>($"{Base}/alerts?expiringInDays=30"))!;
        alerts.ShouldContain(a => a.Kind == "below_minimum" && a.ItemId == item && a.SuggestedPurchase == 26m);
        alerts.ShouldContain(a => a.Kind == "expiring_lot" && a.LotNumber == "F1");
        (await c.GetFromJsonAsync<Paged<Stock>>($"{Base}/stock?belowMinimum=true"))!.Items.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Numero_de_serie_entra_e_sai_por_unidade()
    {
        var c = Owner(Guid.CreateVersion7());
        var item = await CreateProduct(c, "Celular X");
        (await Move(c, new { itemId = item, kind = "PurchaseIn", quantity = 2, unitCost = 900m, serials = new[] { "111111111111111" } })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        await Ok(await Move(c, new { itemId = item, kind = "PurchaseIn", quantity = 2, unitCost = 900m, serials = new[] { "35-111111-111111-1", "352222222222222" } }));
        (await Move(c, new { itemId = item, kind = "PurchaseIn", quantity = 1, unitCost = 900m, serials = new[] { "351111111111111" } })).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        await Ok(await Move(c, new { itemId = item, kind = "Loss", quantity = 1, reason = "Tela quebrada", serials = new[] { "351111111111111" } }));
        var serials = await c.GetFromJsonAsync<List<SerialRow>>($"{Base}/serials?q=3511");
        serials!.ShouldHaveSingleItem().Status.ShouldBe("Defective");
        (await StockOf(c, item)).OnHand.ShouldBe(1m);
    }

    [Fact]
    public async Task CA_INV_01_xml_da_nfe_vincula_automaticamente_os_itens_ja_conhecidos()
    {
        var c = Owner(Guid.CreateVersion7());
        var cheese = await CreateProduct(c, "Muçarela", fractional: true, unit: "KG");
        var boxes = await CreateProduct(c, "Caixa de pizza");

        var first = await Created(await c.PostAsJsonAsync($"{Base}/purchase-entries/import-xml", new { xml = Xml("35261111222333000181550010000012341000012345") }));
        var entry = await c.GetFromJsonAsync<Entry>($"{Base}/purchase-entries/{first}");
        entry!.SupplierName.ShouldBe("Distribuidora Exemplo Ltda");
        entry.Lines.Count.ShouldBe(3); // muçarela em 2 lotes + caixas
        entry.UnlinkedLines.ShouldBe(3);

        (await c.PostAsync($"{Base}/purchase-entries/{first}/post", null)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // Vincular uma linha da muçarela memoriza e já vincula a outra linha do mesmo código.
        await Ok(await c.PutAsJsonAsync($"{Base}/purchase-entries/{first}/lines/{entry.Lines.First(l => l.SupplierCode == "A-100").Id}/link", new { itemId = cheese }));
        var boxLine = entry.Lines.Single(l => l.SupplierCode == "B-200");
        await Ok(await c.PutAsJsonAsync($"{Base}/purchase-entries/{first}/lines/{boxLine.Id}/link", new { itemId = boxes, factor = 1 }));
        (await c.GetFromJsonAsync<Entry>($"{Base}/purchase-entries/{first}"))!.UnlinkedLines.ShouldBe(0);

        await Ok(await c.PostAsync($"{Base}/purchase-entries/{first}/post", null));
        (await StockOf(c, cheese)).OnHand.ShouldBe(10m);
        (await StockOf(c, boxes)).OnHand.ShouldBe(100m);
        (await c.GetFromJsonAsync<List<LotRow>>($"{Base}/lots?itemId={cheese}"))!.Select(l => l.Number).ShouldBe(["LT1", "LT2"]);

        // A mesma nota não entra duas vezes.
        (await c.PostAsJsonAsync($"{Base}/purchase-entries/import-xml", new { xml = Xml("35261111222333000181550010000012341000012345") })).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        // Próxima nota do fornecedor: tudo já sai vinculado e o fornecedor não é duplicado.
        var second = await Created(await c.PostAsJsonAsync($"{Base}/purchase-entries/import-xml", new { xml = Xml("35261111222333000181550010000012351000012346") }));
        var next = await c.GetFromJsonAsync<Entry>($"{Base}/purchase-entries/{second}");
        next!.UnlinkedLines.ShouldBe(0);
        next.Lines.ShouldAllBe(l => l.AutoLinked);
        next.SupplierId.ShouldBe(entry.SupplierId);
    }

    [Fact]
    public async Task CA_INV_03_contagem_cega_so_ajusta_depois_da_aprovacao()
    {
        var tenant = Guid.CreateVersion7();
        var c = Owner(tenant);
        var a = await CreateProduct(c, "Parafuso");
        var b = await CreateProduct(c, "Porca");
        await Ok(await Move(c, new { itemId = a, kind = "InitialBalance", quantity = 50, unitCost = 0.1m }));
        await Ok(await Move(c, new { itemId = b, kind = "InitialBalance", quantity = 20, unitCost = 0.05m }));

        var count = await Created(await c.PostAsJsonAsync($"{Base}/counts", new { name = "Balanço", blind = true }));

        // Quem só conta não vê o esperado.
        var counter = fixture.Factory.ClientFor(tenant, "inventory.counts.write", "inventory.stock.read");
        await Ok(await counter.PutAsJsonAsync($"{Base}/counts/{count}/items", new { itemId = a, quantity = 30, add = true }));
        await Ok(await counter.PutAsJsonAsync($"{Base}/counts/{count}/items", new { itemId = a, quantity = 15, add = true }));
        var blind = await counter.GetFromJsonAsync<Count>($"{Base}/counts/{count}");
        blind!.Items.ShouldAllBe(l => l.Expected == null && l.Difference == null);
        (await counter.PostAsync($"{Base}/counts/{count}/approve", null)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // Antes da aprovação o saldo não muda.
        (await StockOf(c, a)).OnHand.ShouldBe(50m);
        var full = await c.GetFromJsonAsync<Count>($"{Base}/counts/{count}");
        full!.Divergences.ShouldBe(1);
        full.Items.Single(l => l.ItemId == a).Difference.ShouldBe(-5m);

        await Ok(await c.PostAsync($"{Base}/counts/{count}/approve", null));
        (await StockOf(c, a)).OnHand.ShouldBe(45m);
        (await StockOf(c, b)).OnHand.ShouldBe(20m); // não contado: não zera
        (await c.GetFromJsonAsync<Paged<Movement>>($"{Base}/kardex/{a}"))!.Items[0].ShouldSatisfyAllConditions(
            m => m.Kind.ShouldBe("Count"),
            m => m.DocumentType.ShouldBe("inventory_count"));
        (await c.PostAsync($"{Base}/counts/{count}/approve", null)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Fornecedor_com_documento_unico()
    {
        var c = Owner(Guid.CreateVersion7());
        await Created(await c.PostAsJsonAsync($"{Base}/suppliers", new { name = "Atacado Bom Preço", document = "11.222.333/0001-81", paymentTermDays = 28 }));
        (await c.PostAsJsonAsync($"{Base}/suppliers", new { name = "Outro", document = "11222333000181" })).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await c.PostAsJsonAsync($"{Base}/suppliers", new { name = "Doc ruim", document = "123" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var found = await c.GetFromJsonAsync<Paged<Dictionary<string, object>>>($"{Base}/suppliers?q=bom pre");
        found!.TotalCount.ShouldBe(1);
    }

    [Fact]
    public async Task Entrada_manual_e_cancelamento()
    {
        var c = Owner(Guid.CreateVersion7());
        var item = await CreateProduct(c, "Arroz 5kg");
        var id = await Created(await c.PostAsJsonAsync($"{Base}/purchase-entries", new { invoiceNumber = "55", freight = 6m, otherCosts = 0m, lines = new[] { new { itemId = item, quantity = 6m, unitCost = 20m } } }));
        var entry = await c.GetFromJsonAsync<Entry>($"{Base}/purchase-entries/{id}");
        entry!.Lines.Single().LandedUnitCost.ShouldBe(21m);
        await Ok(await c.PostAsync($"{Base}/purchase-entries/{id}/post", null));
        (await StockOf(c, item)).AverageCost.ShouldBe(21m);
        (await c.PostAsync($"{Base}/purchase-entries/{id}/cancel", null)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    public static string Xml(string accessKey) => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <nfeProc xmlns="http://www.portalfiscal.inf.br/nfe" versao="4.00">
          <NFe>
            <infNFe Id="NFe{accessKey}" versao="4.00">
              <ide><serie>1</serie><nNF>{accessKey[25..34].TrimStart('0')}</nNF><dhEmi>2026-11-20T10:00:00-03:00</dhEmi></ide>
              <emit><CNPJ>11222333000181</CNPJ><xNome>Distribuidora Exemplo Ltda</xNome></emit>
              <det nItem="1">
                <prod><cProd>A-100</cProd><cEAN>7891234567895</cEAN><xProd>Muçarela 1kg</xProd><NCM>04061010</NCM><uCom>KG</uCom><qCom>10.0000</qCom><vUnCom>30.00</vUnCom><vProd>300.00</vProd>
                  <rastro><nLote>LT1</nLote><qLote>6.000</qLote><dFab>2026-11-01</dFab><dVal>2027-01-10</dVal></rastro>
                  <rastro><nLote>LT2</nLote><qLote>4.000</qLote><dFab>2026-11-05</dFab><dVal>2027-01-20</dVal></rastro>
                </prod>
              </det>
              <det nItem="2">
                <prod><cProd>B-200</cProd><cEAN>SEM GTIN</cEAN><xProd>Caixa de pizza</xProd><NCM>48191000</NCM><uCom>UN</uCom><qCom>100</qCom><vUnCom>1.50</vUnCom><vProd>150.00</vProd></prod>
              </det>
              <total><ICMSTot><vFrete>0.00</vFrete></ICMSTot></total>
            </infNFe>
          </NFe>
        </nfeProc>
        """;
}
