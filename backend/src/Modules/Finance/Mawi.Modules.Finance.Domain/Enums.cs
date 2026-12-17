namespace Mawi.Modules.Finance.Domain;

public enum FinancialAccountType
{
    CashBox = 1,
    BankAccount = 2,
    PspAccount = 3,
    Wallet = 4,
    Other = 5,
}

public enum AccountStatus
{
    Active = 1,
    Archived = 2,
}

public enum TransactionKind
{
    Credit = 1,
    Debit = 2,
}

public enum ReceivableStatus
{
    Pending = 1,
    PartiallyPaid = 2,
    Paid = 3,
    Canceled = 4,
}

public enum PayableStatus
{
    Pending = 1,
    PartiallyPaid = 2,
    Paid = 3,
    Canceled = 4,
}

public enum CategoryType
{
    Income = 1,
    Expense = 2,
}
