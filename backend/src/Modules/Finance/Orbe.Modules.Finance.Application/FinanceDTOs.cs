namespace Orbe.Modules.Finance.Application;

public sealed record FinancialAccountDto(
    Guid Id,
    Guid? EstablishmentId,
    string Name,
    string Type,
    decimal InitialBalance,
    decimal Balance,
    bool IsDefault,
    string Status,
    string? BankName,
    string? Agency,
    string? AccountNumber,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt);

public sealed record FinancialAccountSummaryDto(
    Guid Id,
    string Name,
    string Type,
    decimal Balance,
    bool IsDefault,
    string Status);

public sealed record FinancialTransactionDto(
    Guid Id,
    Guid AccountId,
    string Kind,
    decimal Amount,
    decimal BalanceAfter,
    DateTimeOffset Date,
    string Description,
    Guid? CategoryId,
    string? OriginType,
    Guid? OriginId,
    Guid? ReceivableId,
    Guid? PayableId,
    DateTimeOffset CreatedAt);

public sealed record ReceivableDto(
    Guid Id,
    Guid? EstablishmentId,
    string Description,
    decimal Amount,
    decimal PaidAmount,
    DateOnly DueDate,
    Guid? CustomerId,
    string? CustomerName,
    Guid? CategoryId,
    int InstallmentNumber,
    int TotalInstallments,
    string Status,
    string? OriginType,
    Guid? OriginId,
    DateTimeOffset? PaidAt,
    Guid? FinancialAccountId,
    string? Notes,
    DateTimeOffset CreatedAt);

public sealed record ReceivableSummaryDto(
    Guid Id,
    string Description,
    decimal Amount,
    decimal PaidAmount,
    DateOnly DueDate,
    string? CustomerName,
    string Status,
    int InstallmentNumber,
    int TotalInstallments);

public sealed record PayableDto(
    Guid Id,
    Guid? EstablishmentId,
    string Description,
    decimal Amount,
    decimal PaidAmount,
    DateOnly DueDate,
    Guid? SupplierId,
    string? SupplierName,
    Guid? CategoryId,
    int InstallmentNumber,
    int TotalInstallments,
    string Status,
    string? OriginType,
    Guid? OriginId,
    DateTimeOffset? PaidAt,
    Guid? FinancialAccountId,
    string? Notes,
    DateTimeOffset CreatedAt);

public sealed record PayableSummaryDto(
    Guid Id,
    string Description,
    decimal Amount,
    decimal PaidAmount,
    DateOnly DueDate,
    string? SupplierName,
    string Status,
    int InstallmentNumber,
    int TotalInstallments);

public sealed record FinancialCategoryDto(
    Guid Id,
    string Name,
    string Type,
    bool IsActive,
    string? Color);

public sealed record FinanceOverviewDto(
    decimal TotalBalance,
    decimal PendingReceivables,
    decimal OverdueReceivables,
    decimal PendingPayables,
    decimal OverduePayables,
    int ActiveAccountsCount,
    IReadOnlyList<FinancialAccountSummaryDto> Accounts,
    IReadOnlyList<ReceivableSummaryDto> RecentReceivables,
    IReadOnlyList<PayableSummaryDto> RecentPayables);
