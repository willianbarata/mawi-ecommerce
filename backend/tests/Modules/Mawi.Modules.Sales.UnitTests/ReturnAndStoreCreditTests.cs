using Mawi.Modules.Inventory.Contracts;
using Mawi.Modules.Sales.Application;
using Mawi.Modules.Sales.Domain;

namespace Mawi.Modules.Sales.UnitTests;

public sealed class ReturnAndStoreCreditTests
{
    private static readonly Guid Tenant = Guid.CreateVersion7();
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void StoreCredit_credita_e_debita_corretamente_e_rejeita_debito_sem_saldo()
    {
        var customerId = Guid.CreateVersion7();
        var credit = new CustomerStoreCredit(Tenant, customerId);

        credit.Balance.ShouldBe(0m);
        credit.Transactions.Count.ShouldBe(0);

        // Credita R$ 100
        credit.Credit(100m, Guid.CreateVersion7(), "Devolução #1", Now);
        credit.Balance.ShouldBe(100m);
        credit.Transactions.Count.ShouldBe(1);
        credit.Transactions[0].Amount.ShouldBe(100m);
        credit.Transactions[0].BalanceAfter.ShouldBe(100m);

        // Tenta debitar R$ 120 (saldo insuficiente)
        var failResult = credit.Debit(120m, Guid.CreateVersion7(), "Pedido #10", Now);
        failResult.IsFailure.ShouldBeTrue();
        failResult.Error.Code.ShouldBe("sales.insufficient_store_credit");
        credit.Balance.ShouldBe(100m);

        // Debita R$ 40
        var okResult = credit.Debit(40m, Guid.CreateVersion7(), "Pedido #10", Now);
        okResult.IsSuccess.ShouldBeTrue();
        credit.Balance.ShouldBe(60m);
        credit.Transactions.Count.ShouldBe(2);
        credit.Transactions[1].Amount.ShouldBe(-40m);
        credit.Transactions[1].BalanceAfter.ShouldBe(60m);
    }

    [Fact]
    public void Return_calcula_total_e_valida_linhas()
    {
        var orderId = Guid.CreateVersion7();
        var customerId = Guid.CreateVersion7();

        var emptyResult = Return.Create(Tenant, 1, orderId, null, customerId, "Cliente A", RefundMethod.StoreCredit, "Motivo", [], Now, null);
        emptyResult.IsFailure.ShouldBeTrue();
        emptyResult.Error.Code.ShouldBe("sales.return_empty");

        var lines = new List<ReturnLine>
        {
            new(Guid.CreateVersion7(), Guid.CreateVersion7(), null, "Camisa M", "SKU-M", 2m, 80m, ReturnDestination.Restock, true),
            new(Guid.CreateVersion7(), Guid.CreateVersion7(), null, "Meia", "SKU-MEIA", 1m, 20m, ReturnDestination.Loss, true),
        };

        var validReturn = Return.Create(Tenant, 1, orderId, null, customerId, "Cliente A", RefundMethod.StoreCredit, "Tamanho errado", lines, Now, null);
        validReturn.IsSuccess.ShouldBeTrue();
        var ret = validReturn.Value;
        ret.Total.ShouldBe(180m);
        ret.Status.ShouldBe(ReturnStatus.Completed);
        ret.RefundMethod.ShouldBe(RefundMethod.StoreCredit);
        ret.Lines.Count.ShouldBe(2);
    }

    [Fact]
    public void CA_SAL_03_troca_de_camisa_M_por_G_mesmo_valor_vincula_devolucao_e_nova_venda_sem_nova_cobranca()
    {
        var customerId = Guid.CreateVersion7();
        var camisaMId = Guid.CreateVersion7();
        var camisaGId = Guid.CreateVersion7();
        var variantM = Guid.CreateVersion7();
        var variantG = Guid.CreateVersion7();

        // 1. Pedido original: Camisa M (R$ 80,00) pago
        var originalOrder = Order.Create(Tenant, SalesChannel.Pos, ServiceType.Counter, null, null, Now);
        originalOrder.SetCustomer(customerId, "João Silva", "11988887777");
        originalOrder.ReplaceLines([new OrderLineDraft(camisaMId, variantM, "Camisa M", "CAM-M", "UN", null, true, 1m, 80m, 0m, null)]);
        originalOrder.Place(101, Now, null);
        originalOrder.AddPayment(PaymentMethod.CreditCard, 80m, null, null, Now, null);
        originalOrder.PaymentStatus.ShouldBe(PaymentStatus.Paid);

        // 2. Cliente deseja trocar por Camisa G (R$ 80,00).
        // Cria devolução da Camisa M
        var returnLines = new List<ReturnLine>
        {
            new(originalOrder.Lines[0].Id, camisaMId, variantM, "Camisa M", "CAM-M", 1m, 80m, ReturnDestination.Restock, true)
        };
        var retResult = Return.Create(Tenant, 1, originalOrder.Id, null, customerId, "João Silva", RefundMethod.StoreCredit, "Troca por tamanho G", returnLines, Now, null);
        retResult.IsSuccess.ShouldBeTrue();
        var ret = retResult.Value;
        ret.Total.ShouldBe(80m);

        // 3. Crédito na conta do cliente
        var credit = new CustomerStoreCredit(Tenant, customerId);
        credit.Credit(ret.Total, ret.Id, "Crédito troca #1", Now);
        credit.Balance.ShouldBe(80m);

        // 4. Nova venda (Camisa G, R$ 80,00)
        var newOrder = Order.Create(Tenant, SalesChannel.Pos, ServiceType.Counter, null, null, Now);
        newOrder.SetCustomer(customerId, "João Silva", "11988887777");
        newOrder.ReplaceLines([new OrderLineDraft(camisaGId, variantG, "Camisa G", "CAM-G", "UN", null, true, 1m, 80m, 0m, null)]);
        newOrder.Place(102, Now, null);
        newOrder.Total.ShouldBe(80m);

        // Vinculação
        ret.LinkExchangeOrder(newOrder.Id);
        ret.ExchangeOrderId.ShouldBe(newOrder.Id);

        // 5. Pagamento da nova venda usando o vale-troca (StoreCredit)
        credit.Debit(newOrder.Total, newOrder.Id, "Pagamento troca", Now).IsSuccess.ShouldBeTrue();
        newOrder.AddPayment(PaymentMethod.StoreCredit, 80m, null, "Troca #1", Now, null).IsSuccess.ShouldBeTrue();

        // 6. Verificações do critério de aceitação:
        // - Devolução + nova venda vinculadas
        ret.ExchangeOrderId.ShouldBe(newOrder.Id);
        ret.OrderId.ShouldBe(originalOrder.Id);
        // - Sem nova cobrança (saldo restante = 0, status pago)
        newOrder.Total.ShouldBe(80m);
        newOrder.Paid.ShouldBe(80m);
        newOrder.Balance.ShouldBe(0m);
        newOrder.PaymentStatus.ShouldBe(PaymentStatus.Paid);
        credit.Balance.ShouldBe(0m);
    }

    [Fact]
    public async Task RN_CAT_06_kit_baixa_estoque_dos_componentes_e_nao_do_kit()
    {
        var kitId = Guid.CreateVersion7();
        var comp1Id = Guid.CreateVersion7();
        var comp2Id = Guid.CreateVersion7();

        var kitComponents = new List<OrderKitComponent>
        {
            new(comp1Id, 2m), // Cada kit tem 2x comp1
            new(comp2Id, 1m), // Cada kit tem 1x comp2
        };

        var order = Order.Create(Tenant, SalesChannel.Pos, ServiceType.Counter, null, null, Now);
        order.ReplaceLines([new OrderLineDraft(kitId, null, "Kit Ferramentas", "KIT-01", "UN", null, false, 3m, 150m, 0m, null, kitComponents)]);
        order.Place(201, Now, null);

        var lines = order.Lines;
        lines.Count.ShouldBe(1);
        lines[0].KitComponents.Count.ShouldBe(2);

        // Mock/spy de IInventoryService para inspecionar linhas enviadas
        var fakeInventory = new FakeInventoryService();
        var orderStock = new OrderStock(fakeInventory);

        await orderStock.ReserveAsync(order, CancellationToken.None);

        // Verificação: deve ter reservado 6 unidades de comp1 (2 * 3) e 3 unidades de comp2 (1 * 3), NENHUMA do kit!
        fakeInventory.ReservedLines.Count.ShouldBe(2);
        fakeInventory.ReservedLines.Any(l => l.ItemId == kitId).ShouldBeFalse();

        var resComp1 = fakeInventory.ReservedLines.First(l => l.ItemId == comp1Id);
        resComp1.Quantity.ShouldBe(6m);

        var resComp2 = fakeInventory.ReservedLines.First(l => l.ItemId == comp2Id);
        resComp2.Quantity.ShouldBe(3m);
    }

    private sealed class FakeInventoryService : IInventoryService
    {
        public List<StockRequestLine> ReservedLines { get; } = [];
        public List<StockRequestLine> IssuedLines { get; } = [];
        public List<StockRequestLine> ReturnedLines { get; } = [];

        public Task<IReadOnlyList<StockLevel>> GetLevelsAsync(IEnumerable<(Guid ItemId, Guid? VariantId)> items, Guid? locationId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<StockLevel>>([]);

        public Task<IReadOnlySet<(Guid ItemId, Guid? VariantId)>> WithMovementsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<(Guid ItemId, Guid? VariantId)>>(new HashSet<(Guid ItemId, Guid? VariantId)>());

        public Task<Mawi.SharedKernel.Results.Result<decimal>> SetInitialBalancesAsync(IReadOnlyList<InitialBalanceLine> lines, CancellationToken cancellationToken) =>
            Task.FromResult<Mawi.SharedKernel.Results.Result<decimal>>(0m);

        public Task<Mawi.SharedKernel.Results.Result> IssueAsync(Guid? locationId, IReadOnlyList<StockRequestLine> lines, string documentType, Guid documentId, CancellationToken cancellationToken)
        {
            IssuedLines.AddRange(lines);
            return Task.FromResult(Mawi.SharedKernel.Results.Result.Success());
        }

        public Task<Mawi.SharedKernel.Results.Result> ReturnAsync(Guid? locationId, IReadOnlyList<StockRequestLine> lines, string documentType, Guid documentId, CancellationToken cancellationToken)
        {
            ReturnedLines.AddRange(lines);
            return Task.FromResult(Mawi.SharedKernel.Results.Result.Success());
        }

        public Task<Mawi.SharedKernel.Results.Result> ReserveAsync(Guid? locationId, IReadOnlyList<StockRequestLine> lines, CancellationToken cancellationToken)
        {
            ReservedLines.AddRange(lines);
            return Task.FromResult(Mawi.SharedKernel.Results.Result.Success());
        }

        public Task ReleaseAsync(Guid? locationId, IReadOnlyList<StockRequestLine> lines, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }
}
