using System.Net;
using System.Net.Http.Json;
using Mawi.Api.IntegrationTests.Infrastructure;
using Mawi.Modules.Finance.Application;

namespace Mawi.Api.IntegrationTests.Modules;

[Collection(ApiCollection.Name)]
public sealed class FinanceEndpointTests(ApiFixture fixture)
{
    private HttpClient Owner(Guid tenant) => fixture.Factory.ClientFor(tenant, "*");

    [Fact]
    public async Task Finance_contas_criacao_deposito_saque_e_extrato()
    {
        var tenant = Guid.CreateVersion7();
        var c = Owner(tenant);

        // 1. Criar conta
        var createAcc = await c.PostAsJsonAsync("/api/v1/finance/accounts", new
        {
            name = "Caixa da Loja",
            type = "CashBox",
            initialBalance = 100m,
            isDefault = true,
        });
        createAcc.StatusCode.ShouldBe(HttpStatusCode.OK);
        var acc = (await createAcc.Content.ReadFromJsonAsync<FinancialAccountDto>())!;
        acc.Name.ShouldBe("Caixa da Loja");
        acc.Balance.ShouldBe(100m);

        // 2. Listar contas
        var list = await c.GetFromJsonAsync<List<FinancialAccountDto>>("/api/v1/finance/accounts");
        list.ShouldNotBeNull();
        list.Count.ShouldBe(1);

        // 3. Depósito
        var depRes = await c.PostAsJsonAsync($"/api/v1/finance/accounts/{acc.Id}/deposit", new
        {
            amount = 50m,
            description = "Aporte de troco",
        });
        depRes.StatusCode.ShouldBe(HttpStatusCode.OK);

        // 4. Saque
        var withRes = await c.PostAsJsonAsync($"/api/v1/finance/accounts/{acc.Id}/withdraw", new
        {
            amount = 20m,
            description = "Compra de café",
        });
        withRes.StatusCode.ShouldBe(HttpStatusCode.OK);

        // 5. Extrato
        var statement = await c.GetFromJsonAsync<List<FinancialTransactionDto>>($"/api/v1/finance/accounts/{acc.Id}/statement");
        statement.ShouldNotBeNull();
        statement.Count.ShouldBe(2);

        // 6. Consultar conta atualizada
        var updated = await c.GetFromJsonAsync<FinancialAccountDto>($"/api/v1/finance/accounts/{acc.Id}");
        updated.ShouldNotBeNull();
        updated.Balance.ShouldBe(130m); // 100 + 50 - 20
    }

    [Fact]
    public async Task Finance_contas_a_receber_criacao_recebimento_e_visao_geral()
    {
        var tenant = Guid.CreateVersion7();
        var c = Owner(tenant);

        // Criar conta para receber
        var accRes = await c.PostAsJsonAsync("/api/v1/finance/accounts", new
        {
            name = "Banco Digital",
            type = "BankAccount",
            initialBalance = 0m,
            isDefault = true,
        });
        var account = (await accRes.Content.ReadFromJsonAsync<FinancialAccountDto>())!;

        // Criar conta a receber
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var createRec = await c.PostAsJsonAsync("/api/v1/finance/receivables", new
        {
            description = "Mensalidade Consultoria",
            amount = 250m,
            dueDate = today.AddDays(10),
            customerName = "Empresa Alpha",
        });
        createRec.StatusCode.ShouldBe(HttpStatusCode.OK);
        var rec = (await createRec.Content.ReadFromJsonAsync<ReceivableDto>())!;
        rec.Status.ShouldBe("Pending");
        rec.Amount.ShouldBe(250m);

        // Visão geral
        var overview = await c.GetFromJsonAsync<FinanceOverviewDto>("/api/v1/finance/overview");
        overview.ShouldNotBeNull();
        overview.PendingReceivables.ShouldBe(250m);

        // Liquidar conta a receber
        var payRec = await c.PostAsJsonAsync($"/api/v1/finance/receivables/{rec.Id}/receive", new
        {
            amount = 250m,
            accountId = account.Id,
            note = "Pago via Pix",
        });
        payRec.StatusCode.ShouldBe(HttpStatusCode.OK);
        var paidRec = (await payRec.Content.ReadFromJsonAsync<ReceivableDto>())!;
        paidRec.Status.ShouldBe("Paid");
        paidRec.PaidAmount.ShouldBe(250m);

        // Saldo da conta aumentou
        var updatedAcc = await c.GetFromJsonAsync<FinancialAccountDto>($"/api/v1/finance/accounts/{account.Id}");
        updatedAcc.ShouldNotBeNull();
        updatedAcc.Balance.ShouldBe(250m);
    }

    [Fact]
    public async Task Finance_contas_a_pagar_criacao_e_pagamento()
    {
        var tenant = Guid.CreateVersion7();
        var c = Owner(tenant);

        // Criar conta com saldo inicial
        var accRes = await c.PostAsJsonAsync("/api/v1/finance/accounts", new
        {
            name = "Caixa Geral",
            type = "CashBox",
            initialBalance = 500m,
            isDefault = true,
        });
        var account = (await accRes.Content.ReadFromJsonAsync<FinancialAccountDto>())!;

        // Criar conta a pagar
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var createPay = await c.PostAsJsonAsync("/api/v1/finance/payables", new
        {
            description = "Energia Elétrica",
            amount = 120m,
            dueDate = today.AddDays(5),
            supplierName = "Enel",
        });
        createPay.StatusCode.ShouldBe(HttpStatusCode.OK);
        var payable = (await createPay.Content.ReadFromJsonAsync<PayableDto>())!;
        payable.Status.ShouldBe("Pending");

        // Pagar conta
        var payRes = await c.PostAsJsonAsync($"/api/v1/finance/payables/{payable.Id}/pay", new
        {
            amount = 120m,
            accountId = account.Id,
            note = "Debitado do caixa",
        });
        payRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var paidPayable = (await payRes.Content.ReadFromJsonAsync<PayableDto>())!;
        paidPayable.Status.ShouldBe("Paid");

        // Saldo da conta reduziu
        var updatedAcc = await c.GetFromJsonAsync<FinancialAccountDto>($"/api/v1/finance/accounts/{account.Id}");
        updatedAcc.ShouldNotBeNull();
        updatedAcc.Balance.ShouldBe(380m); // 500 - 120
    }

    [Fact]
    public async Task RN_FIN_01_venda_paga_em_dinheiro_lanca_recebimento_automatico_no_caixa()
    {
        var tenant = Guid.CreateVersion7();
        var c = Owner(tenant);

        // 1. Cadastrar item
        var itemRes = await c.PostAsJsonAsync("/api/v1/catalog/items", new
        {
            type = "Product",
            name = "Livro Clean Architecture",
            sku = $"SKU{Guid.NewGuid():N}"[..10],
            price = 85m,
            unit = "UN",
            trackStock = false,
        });
        var itemId = await itemRes.Content.ReadFromJsonAsync<Guid>();

        // 2. Criar e finalizar pedido
        var orderRes = await c.PostAsJsonAsync("/api/v1/sales/orders", new
        {
            channel = "Pos",
            serviceType = "Counter",
            lines = new[] { new { itemId, quantity = 1m } },
        });
        var order = (await orderRes.Content.ReadFromJsonAsync<Mawi.Modules.Sales.Application.OrderDto>())!;

        await c.PostAsync($"/api/v1/sales/orders/{order.Id}/place", null);

        // 3. Pagar em dinheiro (Cash)
        var payRes = await c.PostAsJsonAsync($"/api/v1/sales/orders/{order.Id}/payments", new
        {
            method = "Cash",
            amount = 85m,
        });
        payRes.StatusCode.ShouldBe(HttpStatusCode.OK);

        // 4. Verificar lançamento automático no módulo Finance
        var accounts = await c.GetFromJsonAsync<List<FinancialAccountDto>>("/api/v1/finance/accounts");
        accounts.ShouldNotBeNull();
        accounts.ShouldNotBeEmpty();

        var cashBox = accounts.First(a => a.Type == "CashBox");
        cashBox.Balance.ShouldBe(85m);

        var statement = await c.GetFromJsonAsync<List<FinancialTransactionDto>>($"/api/v1/finance/accounts/{cashBox.Id}/statement");
        statement.ShouldNotBeNull();
        statement.ShouldContain(t => t.Amount == 85m && t.Kind == "Credit");
    }

    [Fact]
    public async Task RN_FIN_02_venda_no_fiado_gera_conta_a_receber_automaticamente()
    {
        var tenant = Guid.CreateVersion7();
        var c = Owner(tenant);

        // 1. Cadastrar cliente e item
        var custRes = await c.PostAsJsonAsync("/api/v1/customers", new
        {
            name = "João da Silva",
            phone = "11988887777",
        });
        var custId = await custRes.Content.ReadFromJsonAsync<Guid>();

        var itemRes = await c.PostAsJsonAsync("/api/v1/catalog/items", new
        {
            type = "Product",
            name = "Ferramenta Multiuso",
            sku = $"SKU{Guid.NewGuid():N}"[..10],
            price = 140m,
            unit = "UN",
            trackStock = false,
        });
        var itemId = await itemRes.Content.ReadFromJsonAsync<Guid>();

        // 2. Criar pedido com cliente e finalizar
        var orderRes = await c.PostAsJsonAsync("/api/v1/sales/orders", new
        {
            channel = "Pos",
            serviceType = "Counter",
            customerId = custId,
            lines = new[] { new { itemId, quantity = 1m } },
        });
        var order = (await orderRes.Content.ReadFromJsonAsync<Mawi.Modules.Sales.Application.OrderDto>())!;

        await c.PostAsync($"/api/v1/sales/orders/{order.Id}/place", null);

        // 3. Registrar pagamento no fiado (OnAccount)
        var payRes = await c.PostAsJsonAsync($"/api/v1/sales/orders/{order.Id}/payments", new
        {
            method = "OnAccount",
            amount = 140m,
        });
        payRes.StatusCode.ShouldBe(HttpStatusCode.OK);

        // 4. Verificar se gerou conta a receber (RN-FIN-02)
        var paged = await c.GetFromJsonAsync<Mawi.Application.Pagination.PagedResult<ReceivableSummaryDto>>("/api/v1/finance/receivables");
        paged.ShouldNotBeNull();
        paged.Items.ShouldContain(r => r.Amount == 140m && r.CustomerName == "João da Silva" && r.Status == "Pending");
    }
}
