using Orbe.SharedKernel.Domain;
using Orbe.SharedKernel.Results;

namespace Orbe.Modules.Finance.Domain;

public sealed class FinancialAccount : AggregateRoot<Guid>
{
    private FinancialAccount()
    {
    }

    public FinancialAccount(
        Guid tenantId,
        Guid? establishmentId,
        string name,
        FinancialAccountType type,
        decimal initialBalance,
        bool isDefault,
        string? bankName = null,
        string? agency = null,
        string? accountNumber = null)
        : base(Ids.New(), tenantId)
    {
        EstablishmentId = establishmentId;
        Name = string.IsNullOrWhiteSpace(name) ? throw new ArgumentException("Nome da conta é obrigatório.", nameof(name)) : name.Trim();
        Type = type;
        InitialBalance = decimal.Round(initialBalance, 2, MidpointRounding.AwayFromZero);
        Balance = InitialBalance;
        IsDefault = isDefault;
        Status = AccountStatus.Active;
        BankName = string.IsNullOrWhiteSpace(bankName) ? null : bankName.Trim();
        Agency = string.IsNullOrWhiteSpace(agency) ? null : agency.Trim();
        AccountNumber = string.IsNullOrWhiteSpace(accountNumber) ? null : accountNumber.Trim();
        CreatedAt = DateTimeOffset.UtcNow;
    }

    public Guid? EstablishmentId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public FinancialAccountType Type { get; private set; }

    public decimal InitialBalance { get; private set; }

    public decimal Balance { get; private set; }

    public bool IsDefault { get; private set; }

    public AccountStatus Status { get; private set; }

    public string? BankName { get; private set; }

    public string? Agency { get; private set; }

    public string? AccountNumber { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? UpdatedAt { get; private set; }

    public Result<FinancialTransaction> Deposit(
        decimal amount,
        string description,
        DateTimeOffset date,
        Guid? categoryId = null,
        string? originType = null,
        Guid? originId = null,
        Guid? receivableId = null,
        Guid? payableId = null)
    {
        amount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
        if (amount <= 0)
        {
            return FinanceErrors.InvalidAmount;
        }

        Balance += amount;
        UpdatedAt = DateTimeOffset.UtcNow;

        var tx = new FinancialTransaction(
            TenantId,
            Id,
            TransactionKind.Credit,
            amount,
            Balance,
            date,
            description,
            categoryId,
            originType,
            originId,
            receivableId,
            payableId);

        return tx;
    }

    public Result<FinancialTransaction> Withdraw(
        decimal amount,
        string description,
        DateTimeOffset date,
        Guid? categoryId = null,
        string? originType = null,
        Guid? originId = null,
        Guid? receivableId = null,
        Guid? payableId = null,
        bool allowNegative = true)
    {
        amount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
        if (amount <= 0)
        {
            return FinanceErrors.InvalidAmount;
        }

        if (!allowNegative && Balance < amount)
        {
            return FinanceErrors.InsufficientFunds;
        }

        Balance -= amount;
        UpdatedAt = DateTimeOffset.UtcNow;

        var tx = new FinancialTransaction(
            TenantId,
            Id,
            TransactionKind.Debit,
            amount,
            Balance,
            date,
            description,
            categoryId,
            originType,
            originId,
            receivableId,
            payableId);

        return tx;
    }

    public void UpdateDetails(
        string name,
        bool isDefault,
        string? bankName,
        string? agency,
        string? accountNumber)
    {
        Name = string.IsNullOrWhiteSpace(name) ? throw new ArgumentException("Nome da conta é obrigatório.", nameof(name)) : name.Trim();
        IsDefault = isDefault;
        BankName = string.IsNullOrWhiteSpace(bankName) ? null : bankName.Trim();
        Agency = string.IsNullOrWhiteSpace(agency) ? null : agency.Trim();
        AccountNumber = string.IsNullOrWhiteSpace(accountNumber) ? null : accountNumber.Trim();
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void Archive()
    {
        Status = AccountStatus.Archived;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void Activate()
    {
        Status = AccountStatus.Active;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void SetDefault(bool isDefault)
    {
        IsDefault = isDefault;
        UpdatedAt = DateTimeOffset.UtcNow;
    }
}
