using Orbe.Modules.Finance.Domain;

namespace Orbe.Modules.Finance.Application;

internal static class FinanceMapping
{
    public static FinancialAccountDto ToDto(FinancialAccount a) =>
        new(
            a.Id,
            a.EstablishmentId,
            a.Name,
            a.Type.ToString(),
            a.InitialBalance,
            a.Balance,
            a.IsDefault,
            a.Status.ToString(),
            a.BankName,
            a.Agency,
            a.AccountNumber,
            a.CreatedAt,
            a.UpdatedAt);

    public static FinancialAccountSummaryDto ToSummary(FinancialAccount a) =>
        new(
            a.Id,
            a.Name,
            a.Type.ToString(),
            a.Balance,
            a.IsDefault,
            a.Status.ToString());

    public static FinancialTransactionDto ToDto(FinancialTransaction t) =>
        new(
            t.Id,
            t.AccountId,
            t.Kind.ToString(),
            t.Amount,
            t.BalanceAfter,
            t.Date,
            t.Description,
            t.CategoryId,
            t.OriginType,
            t.OriginId,
            t.ReceivableId,
            t.PayableId,
            t.CreatedAt);

    public static ReceivableDto ToDto(Receivable r) =>
        new(
            r.Id,
            r.EstablishmentId,
            r.Description,
            r.Amount,
            r.PaidAmount,
            r.DueDate,
            r.CustomerId,
            r.CustomerName,
            r.CategoryId,
            r.InstallmentNumber,
            r.TotalInstallments,
            r.Status.ToString(),
            r.OriginType,
            r.OriginId,
            r.PaidAt,
            r.FinancialAccountId,
            r.Notes,
            r.CreatedAt);

    public static ReceivableSummaryDto ToSummary(Receivable r) =>
        new(
            r.Id,
            r.Description,
            r.Amount,
            r.PaidAmount,
            r.DueDate,
            r.CustomerName,
            r.Status.ToString(),
            r.InstallmentNumber,
            r.TotalInstallments);

    public static PayableDto ToDto(Payable p) =>
        new(
            p.Id,
            p.EstablishmentId,
            p.Description,
            p.Amount,
            p.PaidAmount,
            p.DueDate,
            p.SupplierId,
            p.SupplierName,
            p.CategoryId,
            p.InstallmentNumber,
            p.TotalInstallments,
            p.Status.ToString(),
            p.OriginType,
            p.OriginId,
            p.PaidAt,
            p.FinancialAccountId,
            p.Notes,
            p.CreatedAt);

    public static PayableSummaryDto ToSummary(Payable p) =>
        new(
            p.Id,
            p.Description,
            p.Amount,
            p.PaidAmount,
            p.DueDate,
            p.SupplierName,
            p.Status.ToString(),
            p.InstallmentNumber,
            p.TotalInstallments);

    public static FinancialCategoryDto ToDto(FinancialCategory c) =>
        new(
            c.Id,
            c.Name,
            c.Type.ToString(),
            c.IsActive,
            c.Color);
}
