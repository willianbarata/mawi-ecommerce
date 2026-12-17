using Mawi.SharedKernel.Domain;

namespace Mawi.Modules.Finance.Domain;

public sealed class FinancialTransaction : Entity<Guid>, IMultiTenant
{
    private FinancialTransaction()
    {
    }

    public FinancialTransaction(
        Guid tenantId,
        Guid accountId,
        TransactionKind kind,
        decimal amount,
        decimal balanceAfter,
        DateTimeOffset date,
        string description,
        Guid? categoryId = null,
        string? originType = null,
        Guid? originId = null,
        Guid? receivableId = null,
        Guid? payableId = null)
        : base(Ids.New())
    {
        TenantId = tenantId;
        AccountId = accountId;
        Kind = kind;
        Amount = amount;
        BalanceAfter = balanceAfter;
        Date = date;
        Description = string.IsNullOrWhiteSpace(description) ? "Lançamento financeiro" : description.Trim();
        CategoryId = categoryId;
        OriginType = originType;
        OriginId = originId;
        ReceivableId = receivableId;
        PayableId = payableId;
        CreatedAt = DateTimeOffset.UtcNow;
    }

    public Guid TenantId { get; private set; }

    public Guid AccountId { get; private set; }

    public TransactionKind Kind { get; private set; }

    public decimal Amount { get; private set; }

    public decimal BalanceAfter { get; private set; }

    public DateTimeOffset Date { get; private set; }

    public string Description { get; private set; } = string.Empty;

    public Guid? CategoryId { get; private set; }

    public string? OriginType { get; private set; }

    public Guid? OriginId { get; private set; }

    public Guid? ReceivableId { get; private set; }

    public Guid? PayableId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
}
