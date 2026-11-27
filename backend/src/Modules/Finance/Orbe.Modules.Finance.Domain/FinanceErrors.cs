using Orbe.SharedKernel.Results;

namespace Orbe.Modules.Finance.Domain;

public static class FinanceErrors
{
    public static readonly Error AccountNotFound = Error.NotFound("finance.account_not_found", "Conta financeira não encontrada.");
    public static readonly Error InsufficientFunds = Error.Validation("finance.insufficient_funds", "Saldo insuficiente na conta financeira.");
    public static readonly Error InvalidAmount = Error.Validation("finance.invalid_amount", "O valor deve ser maior que zero.");
    public static readonly Error ReceivableNotFound = Error.NotFound("finance.receivable_not_found", "Conta a receber não encontrada.");
    public static readonly Error ReceivableAlreadyPaid = Error.Validation("finance.receivable_already_paid", "Esta conta a receber já está liquidada.");
    public static readonly Error ReceivableAlreadyCanceled = Error.Validation("finance.receivable_already_canceled", "Esta conta a receber foi cancelada.");
    public static readonly Error PayableNotFound = Error.NotFound("finance.payable_not_found", "Conta a pagar não encontrada.");
    public static readonly Error PayableAlreadyPaid = Error.Validation("finance.payable_already_paid", "Esta conta a pagar já está liquidada.");
    public static readonly Error PayableAlreadyCanceled = Error.Validation("finance.payable_already_canceled", "Esta conta a pagar foi cancelada.");
    public static readonly Error CategoryNotFound = Error.NotFound("finance.category_not_found", "Categoria financeira não encontrada.");
    public static readonly Error InvalidDueDate = Error.Validation("finance.invalid_due_date", "Data de vencimento inválida.");
}
