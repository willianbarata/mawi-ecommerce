using Mawi.SharedKernel.Events;

namespace Mawi.Modules.Sales.Contracts;

public static class SalesModuleInfo
{
    public const string Code = "sales";
    public const string Schema = "sales";
}

public static class SalesPermissions
{
    public const string OrdersRead = "sales.orders.read";
    public const string OrdersWrite = "sales.orders.write";

    /// <summary>RN-SAL-02: desconto acima do limite padrão (10%) ou cancelamento de pedido pago.</summary>
    public const string OrdersSupervise = "sales.orders.supervise";
}

public sealed record OrderLineSnapshot(Guid ItemId, Guid? VariantId, decimal Quantity, decimal Total);

/// <summary>Pedido saiu do rascunho (número atribuído). Estoque reserva; notificações avisam o cliente.</summary>
public sealed record OrderPlacedIntegrationEvent(Guid TenantId, Guid OrderId, long Number, string Channel, Guid? CustomerId, decimal Total, IReadOnlyList<OrderLineSnapshot> Lines) : IntegrationEvent(TenantId);

/// <summary>Pedido pago por completo (financeiro lança a receita; fiscal pode emitir).</summary>
public sealed record OrderPaidIntegrationEvent(Guid TenantId, Guid OrderId, long Number, decimal Total) : IntegrationEvent(TenantId);

public sealed record OrderCompletedIntegrationEvent(Guid TenantId, Guid OrderId, long Number, Guid? CustomerId, decimal Total) : IntegrationEvent(TenantId);

public sealed record OrderCanceledIntegrationEvent(Guid TenantId, Guid OrderId, long? Number, string Reason, bool WasPaid) : IntegrationEvent(TenantId);

/// <summary>Devolução registrada (total ou parcial): o CRM estorna o cashback proporcional (RN-CRM-04).</summary>
public sealed record OrderReturnedIntegrationEvent(Guid TenantId, Guid OrderId, Guid ReturnId, Guid? CustomerId, decimal Amount, decimal OrderTotal) : IntegrationEvent(TenantId);

public sealed record CustomerPurchaseStats(Guid CustomerId, int Orders, decimal Total, DateTimeOffset FirstAt, DateTimeOffset LastAt);

public sealed record CustomerPurchaseLine(Guid ItemId, string Name, decimal Quantity, decimal Total);

/// <summary>Compra paga (não cancelada) do cliente, para indicadores, linha do tempo e atribuição de campanhas.</summary>
public sealed record CustomerPurchase(Guid OrderId, long? Number, Guid CustomerId, string Channel, DateTimeOffset At, decimal Total, string? CouponCode, IReadOnlyList<CustomerPurchaseLine> Lines);

public sealed record CrmQuoteLine(Guid ItemId, decimal Quantity);

public sealed record CrmCreatedQuote(Guid Id, long Number, decimal Total);

/// <summary>Consultas e ações de vendas usadas pelo CRM (F11): histórico pago, crédito na loja e orçamento a partir do negócio.</summary>
public interface ISalesCrmService
{
    /// <summary>Indicadores por cliente (pedidos pagos e não cancelados); sem filtro, todos os clientes com compra.</summary>
    Task<IReadOnlyList<CustomerPurchaseStats>> GetCustomerStatsAsync(IReadOnlyCollection<Guid>? customerIds, CancellationToken cancellationToken);

    /// <summary>Compras pagas dos clientes informados (null = todos) desde a data, mais recentes primeiro.</summary>
    Task<IReadOnlyList<CustomerPurchase>> GetPurchasesAsync(IReadOnlyCollection<Guid>? customerIds, DateTimeOffset? since, int take, CancellationToken cancellationToken);

    /// <summary>A compra, se o pedido estiver pago, não cancelado e tiver cliente.</summary>
    Task<CustomerPurchase?> GetPaidPurchaseAsync(Guid orderId, CancellationToken cancellationToken);

    /// <summary>Crédito na loja (resgate de cashback/pontos); idempotente pela referência.</summary>
    Task<SharedKernel.Results.Result> GrantStoreCreditAsync(Guid customerId, decimal amount, Guid reference, string description, CancellationToken cancellationToken);

    Task<SharedKernel.Results.Result<CrmCreatedQuote>> CreateQuoteAsync(Guid customerId, IReadOnlyList<CrmQuoteLine> lines, string? notes, CancellationToken cancellationToken);
}

public sealed record OrderBalance(Guid OrderId, long? Number, string Status, decimal Total, decimal Balance, string? CustomerName);

/// <summary>Usado pelo módulo de pagamentos: saldo a cobrar e registro do pagamento confirmado pelo PSP.</summary>
public interface IOrderPayments
{
    Task<OrderBalance?> GetBalanceAsync(Guid orderId, CancellationToken cancellationToken);

    /// <summary>Idempotente pela referência (id da cobrança): repetir não duplica o pagamento (RN-PAY-02).</summary>
    Task<SharedKernel.Results.Result> RegisterAsync(Guid orderId, string method, decimal amount, string reference, CancellationToken cancellationToken);
}

/// <summary>Linha pedida pela loja virtual: só item, variação e quantidade — preço, promoção e cupom são recalculados em Vendas.</summary>
/// <param name="AgreedUnitPrice">
/// Preço já combinado no servidor por outro módulo (orçamento aprovado da OS). Só vale no canal de preço
/// "serviceorders", usado apenas pelo módulo de OS; em qualquer outro canal é ignorado (o preço vem do catálogo).
/// </param>
public sealed record StorefrontOrderLineDraft(Guid ItemId, Guid? VariantId, decimal Quantity, string? Notes = null, IReadOnlyList<StorefrontModifierChoice>? Modifiers = null, decimal? AgreedUnitPrice = null);

/// <summary>Complemento escolhido na loja (grupo, opção e quantidade); o preço é do catálogo.</summary>
public sealed record StorefrontModifierChoice(Guid GroupId, Guid OptionId, int Quantity);

/// <summary>Cupom validado pelas regras de Vendas (mínimo, vigência, canal, limite, primeira compra).</summary>
public sealed record StorefrontCouponResult(string Code, decimal Discount, bool FreeShipping, string Description);

public sealed record CreateOrderFromStorefrontRequest(
    string Channel,
    Guid? CustomerId,
    string? CustomerName,
    string? CustomerPhone,
    string? CustomerEmail,
    IReadOnlyList<StorefrontOrderLineDraft> Lines,
    decimal ShippingAmount,
    string? ShippingMethod,
    string? DeliveryAddressZipCode,
    string? DeliveryAddressStreet,
    string? DeliveryAddressNumber,
    string? DeliveryAddressComplement,
    string? DeliveryAddressDistrict,
    string? DeliveryAddressCity,
    string? DeliveryAddressState,
    string? CouponCode,
    string? Notes,
    string? ServiceType = null,
    DateTimeOffset? ScheduledFor = null,
    StorefrontPaymentDiscount? PaymentDiscount = null);

/// <summary>Desconto da forma de pagamento, sobre os produtos já com promoção e cupom (RN-PAY-15).</summary>
public sealed record StorefrontPaymentDiscount(decimal Percent, string Reason)
{
    /// <summary>Única conta do desconto: o resumo do checkout e o pedido usam esta.</summary>
    public static decimal Amount(decimal productsNet, decimal percent) =>
        decimal.Round(Math.Max(0m, productsNet) * percent / 100m, 2, MidpointRounding.AwayFromZero);
}

public sealed record StorefrontOrderSummary(
    Guid OrderId,
    long Number,
    decimal Total,
    string Status,
    DateTimeOffset CreatedAt);

/// <summary>O que aconteceu com o pedido cujo prazo de pagamento acabou.</summary>
public enum UnpaidOrderOutcome
{
    /// <summary>Cancelado (agora ou antes): estoque liberado.</summary>
    Canceled,

    /// <summary>Tem pagamento registrado: a compra vale.</summary>
    Paid,

    /// <summary>Sem pagamento, mas a loja já aceitou: quem decide é o lojista.</summary>
    AcceptedByStore,
}

public interface ISalesStorefrontService
{
    Task<SharedKernel.Results.Result<StorefrontOrderSummary>> CreateOrderAsync(CreateOrderFromStorefrontRequest request, CancellationToken cancellationToken);

    /// <summary>Valida o cupom no canal da loja virtual sobre o valor dos itens (já com promoções).</summary>
    Task<SharedKernel.Results.Result<StorefrontCouponResult>> EvaluateCouponAsync(string code, decimal itemsValue, Guid? customerId, CancellationToken cancellationToken);
    Task<IReadOnlyList<StorefrontOrderSummary>> GetOrdersByCustomerAsync(Guid customerId, CancellationToken cancellationToken);
    Task<SharedKernel.Results.Result> CancelOrderAsync(Guid orderId, string reason, CancellationToken cancellationToken);

    /// <summary>
    /// Cancela por prazo só o pedido que ninguém pagou nem começou a atender.
    /// Pedido com qualquer pagamento (inclusive no balcão) ou já aceito pela loja fica como está.
    /// </summary>
    Task<SharedKernel.Results.Result<UnpaidOrderOutcome>> CancelUnpaidOrderAsync(Guid orderId, string reason, CancellationToken cancellationToken);

    /// <summary>Avança o pedido no fluxo (Confirmed, InPreparation, Ready, Dispatched, Delivered, Completed) — painel de pedidos do cardápio.</summary>
    Task<SharedKernel.Results.Result> AdvanceOrderAsync(Guid orderId, string status, string? note, CancellationToken cancellationToken);

    /// <summary>Valida o cupom num canal específico (ex.: "menu" para o cardápio digital).</summary>
    Task<SharedKernel.Results.Result<StorefrontCouponResult>> EvaluateCouponAsync(string code, decimal itemsValue, Guid? customerId, string channel, CancellationToken cancellationToken);
    Task<bool> HasCustomerPurchasedItemAsync(Guid customerId, Guid itemId, CancellationToken cancellationToken);
}

// ---------- Fiscal (F6): dados do pedido para emitir a nota ----------

public sealed record FiscalOrderLine(Guid ItemId, Guid? VariantId, string Name, string? Sku, string Unit, string? Ncm, decimal Quantity, decimal UnitPrice, decimal Discount, decimal Total);

public sealed record FiscalOrderAddress(string ZipCode, string Street, string Number, string? Complement, string District, string City, string State);

public sealed record FiscalOrderSnapshot(
    Guid OrderId,
    long? Number,
    string Channel,
    string Status,
    Guid? EstablishmentId,
    Guid? CustomerId,
    string? CustomerName,
    decimal Subtotal,
    decimal Discount,
    decimal Freight,
    decimal OtherFees,
    decimal Total,
    IReadOnlyList<FiscalOrderLine> Lines,
    IReadOnlyList<string> PaymentMethods,
    FiscalOrderAddress? Address);

/// <summary>Leitura do pedido para o módulo fiscal (itens com NCM, descontos rateados, frete e pagamentos).</summary>
public interface ISalesFiscalQueries
{
    Task<FiscalOrderSnapshot?> GetOrderAsync(Guid orderId, CancellationToken cancellationToken);
}

// ---------- PDV (F7): venda de balcão completa numa chamada ----------

public sealed record PosSaleLineRequest(Guid ItemId, Guid? VariantId, decimal Quantity, string? Notes = null);

public sealed record PosPaymentRequest(string Method, decimal Amount, decimal? Received = null, string? Reference = null);

public sealed record PosSaleRequest(
    IReadOnlyList<PosSaleLineRequest> Lines,
    IReadOnlyList<PosPaymentRequest> Payments,
    Guid? CustomerId,
    string? CustomerName,
    decimal? DiscountAmount,
    decimal? DiscountPercent,
    string? DiscountReason,
    bool SupervisorApproved);

public sealed record PosSaleResult(Guid OrderId, long Number, decimal Total, decimal Change, IReadOnlyList<string> PaymentMethods);

public sealed record PosPreviewResult(decimal Subtotal, decimal Discount, decimal Total);

/// <summary>Venda do caixa (canal PDV): preço, promoções e desconto calculados aqui; pagamentos precisam fechar o total (RN-POS-03).</summary>
public interface ISalesPosService
{
    Task<SharedKernel.Results.Result<PosSaleResult>> CreateSaleAsync(PosSaleRequest request, CancellationToken cancellationToken);

    Task<SharedKernel.Results.Result> CancelSaleAsync(Guid orderId, string reason, bool supervisor, CancellationToken cancellationToken);
}

// ---------- Mesa / comanda (F8): conta fechada vira pedido no canal Mesa ----------

/// <summary>Preço atual de uma linha da comanda (canal do cardápio, promoções e complementos calculados em Vendas).</summary>
public sealed record TableLinePrice(Guid ItemId, Guid? VariantId, string Name, decimal UnitPrice, decimal Total, IReadOnlyList<string> Modifiers);

public sealed record TableCloseRequest(
    string Label,
    Guid? CustomerId,
    string? CustomerName,
    IReadOnlyList<StorefrontOrderLineDraft> Lines,
    decimal ServiceFee,
    decimal Couvert,
    IReadOnlyList<PosPaymentRequest> Payments,
    string? Notes,
    string Channel = "Table",
    decimal OtherFee = 0m,
    string? OtherFeeLabel = null);

public sealed record TableCloseResult(Guid OrderId, long Number, decimal Total);

/// <summary>Conta da mesa (RN-FOOD-08): fechamento gera o pedido do núcleo (canal Mesa) com taxa de serviço, couvert e pagamentos.</summary>
public interface ISalesTableService
{
    /// <summary>Preço das linhas no canal (padrão: cardápio; "scheduling" para serviços agendados).</summary>
    Task<SharedKernel.Results.Result<IReadOnlyList<TableLinePrice>>> PriceAsync(IReadOnlyList<StorefrontOrderLineDraft> lines, CancellationToken cancellationToken, string? priceChannel = null);

    Task<SharedKernel.Results.Result<TableCloseResult>> CloseAsync(TableCloseRequest request, CancellationToken cancellationToken);
}
