using Orbe.SharedKernel.Domain;
using Orbe.SharedKernel.Results;

namespace Orbe.Modules.Finance.Domain;

public sealed class Payable : AggregateRoot<Guid>
{
    private Payable()
    {
    }

    public Payable(
        Guid tenantId,
        Guid? establishmentId,
        string description,
        decimal amount,
        DateOnly dueDate,
        Guid? supplierId = null,
        string? supplierName = null,
        Guid? categoryId = null,
        int installmentNumber = 1,
        int totalInstallments = 1,
        string? originType = null,
        Guid? originId = null,
        string? notes = null)
        : base(Ids.New(), tenantId)
    {
        EstablishmentId = establishmentId;
        Description = string.IsNullOrWhiteSpace(description) ? throw new ArgumentException("Descrição é obrigatória.", nameof(description)) : description.Trim();
        OriginalAmount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
        Amount = OriginalAmount;
        PaidAmount = 0;
        DueDate = dueDate;
        SupplierId = supplierId;
        SupplierName = string.IsNullOrWhiteSpace(supplierName) ? null : supplierName.Trim();
        CategoryId = categoryId;
        InstallmentNumber = Math.Max(1, installmentNumber);
        TotalInstallments = Math.Max(1, totalInstallments);
        Status = PayableStatus.Pending;
        OriginType = originType;
        OriginId = originId;
        Notes = notes?.Trim();
        CreatedAt = DateTimeOffset.UtcNow;
    }

    public Guid? EstablishmentId { get; private set; }

    public string Description { get; private set; } = string.Empty;

    public Guid? SupplierId { get; private set; }

    public string? SupplierName { get; private set; }

    public Guid? CategoryId { get; private set; }

    public DateOnly DueDate { get; private set; }

    public decimal OriginalAmount { get; private set; }

    public decimal Amount { get; private set; }

    public decimal PaidAmount { get; private set; }

    public int InstallmentNumber { get; private set; }

    public int TotalInstallments { get; private set; }

    public PayableStatus Status { get; private set; }

    public string? OriginType { get; private set; }

    public Guid? OriginId { get; private set; }

    public DateTimeOffset? PaidAt { get; private set; }

    public Guid? FinancialAccountId { get; private set; }

    public string? Notes { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? UpdatedAt { get; private set; }

    public Result Pay(decimal amount, Guid accountId, DateTimeOffset paidAt, string? note = null)
    {
        amount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
        if (amount <= 0)
        {
            return Result.Failure(FinanceErrors.InvalidAmount);
        }

        if (Status == PayableStatus.Paid)
        {
            return Result.Failure(FinanceErrors.PayableAlreadyPaid);
        }

        if (Status == PayableStatus.Canceled)
        {
            return Result.Failure(FinanceErrors.PayableAlreadyCanceled);
        }

        PaidAmount += amount;
        PaidAt = paidAt;
        FinancialAccountId = accountId;
        if (!string.IsNullOrWhiteSpace(note))
        {
            Notes = string.IsNullOrWhiteSpace(Notes) ? note.Trim() : $"{Notes} | {note.Trim()}";
        }

        Status = PaidAmount >= Amount ? PayableStatus.Paid : PayableStatus.PartiallyPaid;
        UpdatedAt = DateTimeOffset.UtcNow;

        return Result.Success();
    }

    public Result Cancel(string reason)
    {
        if (Status == PayableStatus.Paid)
        {
            return Result.Failure(FinanceErrors.PayableAlreadyPaid);
        }

        if (Status == PayableStatus.Canceled)
        {
            return Result.Failure(FinanceErrors.PayableAlreadyCanceled);
        }

        Status = PayableStatus.Canceled;
        Notes = string.IsNullOrWhiteSpace(Notes) ? $"Cancelado: {reason}" : $"{Notes} | Cancelado: {reason}";
        UpdatedAt = DateTimeOffset.UtcNow;

        return Result.Success();
    }
}
