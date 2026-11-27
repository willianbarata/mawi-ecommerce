using Orbe.SharedKernel.Domain;
using Orbe.SharedKernel.Results;

namespace Orbe.Modules.Sales.Domain;

public enum StoreCreditTransactionKind
{
    CreditFromReturn = 0,
    DebitToOrder = 1,
    ManualAdjustment = 2,
}

public sealed record StoreCreditTransaction(
    Guid Id,
    decimal Amount,
    decimal BalanceAfter,
    StoreCreditTransactionKind Kind,
    Guid? ReferenceId,
    string? Description,
    DateTimeOffset CreatedAt);

/// <summary>
/// F3-BE-03 / F3-BE-04: Vale-troca / crédito do cliente (docs/20 §20.7).
/// Saldo atualizado atomicamente; transações registradas no extrato.
/// </summary>
public sealed class CustomerStoreCredit : AggregateRoot<Guid>
{
    private List<StoreCreditTransaction> _transactions = [];

    private CustomerStoreCredit()
    {
    }

    public CustomerStoreCredit(Guid tenantId, Guid customerId)
        : base(Ids.New(), tenantId)
    {
        CustomerId = customerId;
        Balance = 0;
    }

    public Guid CustomerId { get; private set; }

    public decimal Balance { get; private set; }

    public IReadOnlyList<StoreCreditTransaction> Transactions => _transactions;

    public void Credit(decimal amount, Guid? returnId, string? description, DateTimeOffset now)
    {
        amount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
        if (amount <= 0)
        {
            return;
        }

        Balance += amount;
        _transactions.Add(new StoreCreditTransaction(
            Ids.New(),
            amount,
            Balance,
            StoreCreditTransactionKind.CreditFromReturn,
            returnId,
            description,
            now));
    }

    public Result Debit(decimal amount, Guid? orderId, string? description, DateTimeOffset now)
    {
        amount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
        if (amount <= 0)
        {
            return SalesErrors.InvalidAmount;
        }

        if (Balance < amount)
        {
            return SalesErrors.InsufficientStoreCredit(Balance);
        }

        Balance -= amount;
        _transactions.Add(new StoreCreditTransaction(
            Ids.New(),
            -amount,
            Balance,
            StoreCreditTransactionKind.DebitToOrder,
            orderId,
            description,
            now));

        return Result.Success();
    }
}
