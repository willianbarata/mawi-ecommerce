using Orbe.Application;
using Orbe.Application.Abstractions;
using Orbe.Application.Messaging;
using Orbe.Application.Pagination;
using Orbe.Modules.Finance.Contracts;
using Orbe.Modules.Finance.Domain;
using Orbe.SharedKernel.Domain;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.Time;

namespace Orbe.Modules.Finance.Application;

// ---------- Accounts Use Cases ----------

public sealed record CreateAccountCommand(
    Guid? EstablishmentId,
    string Name,
    string Type,
    decimal InitialBalance,
    bool IsDefault,
    string? BankName = null,
    string? Agency = null,
    string? AccountNumber = null) : ICommand<FinancialAccountDto>;

internal sealed class CreateAccountHandler(
    IFinancialAccountRepository repository,
    ITenantContext tenant) : ICommandHandler<CreateAccountCommand, FinancialAccountDto>
{
    public async Task<Result<FinancialAccountDto>> Handle(CreateAccountCommand r, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<FinancialAccountType>(r.Type, true, out var type))
        {
            type = FinancialAccountType.CashBox;
        }

        var account = new FinancialAccount(
            tenant.RequireTenantId(),
            r.EstablishmentId,
            r.Name,
            type,
            r.InitialBalance,
            r.IsDefault,
            r.BankName,
            r.Agency,
            r.AccountNumber);

        repository.Add(account);
        await repository.SaveChangesAsync(cancellationToken);

        return FinanceMapping.ToDto(account);
    }
}

public sealed record UpdateAccountCommand(
    Guid Id,
    string Name,
    bool IsDefault,
    string? BankName = null,
    string? Agency = null,
    string? AccountNumber = null) : ICommand<FinancialAccountDto>;

internal sealed class UpdateAccountHandler(
    IFinancialAccountRepository repository) : ICommandHandler<UpdateAccountCommand, FinancialAccountDto>
{
    public async Task<Result<FinancialAccountDto>> Handle(UpdateAccountCommand r, CancellationToken cancellationToken)
    {
        var account = await repository.GetAsync(r.Id, cancellationToken);
        if (account is null)
        {
            return FinanceErrors.AccountNotFound;
        }

        account.UpdateDetails(r.Name, r.IsDefault, r.BankName, r.Agency, r.AccountNumber);
        await repository.SaveChangesAsync(cancellationToken);

        return FinanceMapping.ToDto(account);
    }
}

public sealed record ListAccountsQuery : IQuery<IReadOnlyList<FinancialAccountDto>>;

internal sealed class ListAccountsHandler(
    IFinancialAccountRepository repository) : IQueryHandler<ListAccountsQuery, IReadOnlyList<FinancialAccountDto>>
{
    public async Task<Result<IReadOnlyList<FinancialAccountDto>>> Handle(ListAccountsQuery request, CancellationToken cancellationToken)
    {
        var accounts = await repository.ListAsync(cancellationToken);
        IReadOnlyList<FinancialAccountDto> dtos = accounts.Select(FinanceMapping.ToDto).ToList();
        return Result.Success(dtos);
    }
}

public sealed record GetAccountQuery(Guid Id) : IQuery<FinancialAccountDto>;

internal sealed class GetAccountHandler(
    IFinancialAccountRepository repository) : IQueryHandler<GetAccountQuery, FinancialAccountDto>
{
    public async Task<Result<FinancialAccountDto>> Handle(GetAccountQuery request, CancellationToken cancellationToken)
    {
        var account = await repository.GetAsync(request.Id, cancellationToken);
        return account is null ? FinanceErrors.AccountNotFound : FinanceMapping.ToDto(account);
    }
}

public sealed record GetAccountStatementQuery(Guid AccountId, int Limit = 50) : IQuery<IReadOnlyList<FinancialTransactionDto>>;

internal sealed class GetAccountStatementHandler(
    IFinancialAccountRepository accountRepo,
    IFinancialTransactionRepository repository) : IQueryHandler<GetAccountStatementQuery, IReadOnlyList<FinancialTransactionDto>>
{
    public async Task<Result<IReadOnlyList<FinancialTransactionDto>>> Handle(GetAccountStatementQuery request, CancellationToken cancellationToken)
    {
        var account = await accountRepo.GetAsync(request.AccountId, cancellationToken);
        if (account is null)
        {
            return FinanceErrors.AccountNotFound;
        }

        var txs = await repository.ListByAccountAsync(request.AccountId, request.Limit, cancellationToken);
        IReadOnlyList<FinancialTransactionDto> dtos = txs.Select(FinanceMapping.ToDto).ToList();
        return Result.Success(dtos);
    }
}

public sealed record DepositAccountCommand(
    Guid AccountId,
    decimal Amount,
    string Description,
    DateTimeOffset? Date = null,
    Guid? CategoryId = null) : ICommand<FinancialTransactionDto>;

internal sealed class DepositAccountHandler(
    IFinancialAccountRepository accountRepo,
    IFinancialTransactionRepository txRepo,
    IClock clock) : ICommandHandler<DepositAccountCommand, FinancialTransactionDto>
{
    public async Task<Result<FinancialTransactionDto>> Handle(DepositAccountCommand r, CancellationToken cancellationToken)
    {
        var account = await accountRepo.GetAsync(r.AccountId, cancellationToken);
        if (account is null)
        {
            return FinanceErrors.AccountNotFound;
        }

        var depositResult = account.Deposit(r.Amount, r.Description, r.Date ?? clock.UtcNow, r.CategoryId);
        if (!depositResult.IsSuccess)
        {
            return depositResult.Error;
        }

        txRepo.Add(depositResult.Value);
        await accountRepo.SaveChangesAsync(cancellationToken);

        return FinanceMapping.ToDto(depositResult.Value);
    }
}

public sealed record WithdrawAccountCommand(
    Guid AccountId,
    decimal Amount,
    string Description,
    DateTimeOffset? Date = null,
    Guid? CategoryId = null) : ICommand<FinancialTransactionDto>;

internal sealed class WithdrawAccountHandler(
    IFinancialAccountRepository accountRepo,
    IFinancialTransactionRepository txRepo,
    IClock clock) : ICommandHandler<WithdrawAccountCommand, FinancialTransactionDto>
{
    public async Task<Result<FinancialTransactionDto>> Handle(WithdrawAccountCommand r, CancellationToken cancellationToken)
    {
        var account = await accountRepo.GetAsync(r.AccountId, cancellationToken);
        if (account is null)
        {
            return FinanceErrors.AccountNotFound;
        }

        var withdrawResult = account.Withdraw(r.Amount, r.Description, r.Date ?? clock.UtcNow, r.CategoryId);
        if (!withdrawResult.IsSuccess)
        {
            return withdrawResult.Error;
        }

        txRepo.Add(withdrawResult.Value);
        await accountRepo.SaveChangesAsync(cancellationToken);

        return FinanceMapping.ToDto(withdrawResult.Value);
    }
}

// ---------- Receivables Use Cases ----------

public sealed record CreateReceivableCommand(
    Guid? EstablishmentId,
    string Description,
    decimal Amount,
    DateOnly DueDate,
    Guid? CustomerId = null,
    string? CustomerName = null,
    Guid? CategoryId = null,
    int InstallmentNumber = 1,
    int TotalInstallments = 1,
    string? Notes = null) : ICommand<ReceivableDto>;

internal sealed class CreateReceivableHandler(
    IReceivableRepository repository,
    ITenantContext tenant) : ICommandHandler<CreateReceivableCommand, ReceivableDto>
{
    public async Task<Result<ReceivableDto>> Handle(CreateReceivableCommand r, CancellationToken cancellationToken)
    {
        if (r.Amount <= 0)
        {
            return FinanceErrors.InvalidAmount;
        }

        var receivable = new Receivable(
            tenant.RequireTenantId(),
            r.EstablishmentId,
            r.Description,
            r.Amount,
            r.DueDate,
            r.CustomerId,
            r.CustomerName,
            r.CategoryId,
            r.InstallmentNumber,
            r.TotalInstallments,
            originType: "manual",
            originId: null,
            r.Notes);

        repository.Add(receivable);
        await repository.SaveChangesAsync(cancellationToken);

        return FinanceMapping.ToDto(receivable);
    }
}

public sealed record ReceiveReceivableCommand(
    Guid Id,
    decimal Amount,
    Guid AccountId,
    DateTimeOffset? PaidAt = null,
    string? Note = null) : ICommand<ReceivableDto>;

internal sealed class ReceiveReceivableHandler(
    IReceivableRepository receivableRepo,
    IFinancialAccountRepository accountRepo,
    IFinancialTransactionRepository txRepo,
    IClock clock) : ICommandHandler<ReceiveReceivableCommand, ReceivableDto>
{
    public async Task<Result<ReceivableDto>> Handle(ReceiveReceivableCommand r, CancellationToken cancellationToken)
    {
        var receivable = await receivableRepo.GetAsync(r.Id, cancellationToken);
        if (receivable is null)
        {
            return FinanceErrors.ReceivableNotFound;
        }

        var account = await accountRepo.GetAsync(r.AccountId, cancellationToken);
        if (account is null)
        {
            return FinanceErrors.AccountNotFound;
        }

        var paidAt = r.PaidAt ?? clock.UtcNow;
        var receiveResult = receivable.Receive(r.Amount, r.AccountId, paidAt, r.Note);
        if (!receiveResult.IsSuccess)
        {
            return receiveResult.Error;
        }

        var depositResult = account.Deposit(
            r.Amount,
            $"Recebimento: {receivable.Description}",
            paidAt,
            receivable.CategoryId,
            originType: "receivable",
            originId: receivable.Id,
            receivableId: receivable.Id);

        if (!depositResult.IsSuccess)
        {
            return depositResult.Error;
        }

        txRepo.Add(depositResult.Value);
        await receivableRepo.SaveChangesAsync(cancellationToken);

        return FinanceMapping.ToDto(receivable);
    }
}

public sealed record CancelReceivableCommand(Guid Id, string Reason) : ICommand<ReceivableDto>;

internal sealed class CancelReceivableHandler(
    IReceivableRepository repository) : ICommandHandler<CancelReceivableCommand, ReceivableDto>
{
    public async Task<Result<ReceivableDto>> Handle(CancelReceivableCommand r, CancellationToken cancellationToken)
    {
        var receivable = await repository.GetAsync(r.Id, cancellationToken);
        if (receivable is null)
        {
            return FinanceErrors.ReceivableNotFound;
        }

        var cancelResult = receivable.Cancel(r.Reason);
        if (!cancelResult.IsSuccess)
        {
            return cancelResult.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return FinanceMapping.ToDto(receivable);
    }
}

public sealed record GetReceivableQuery(Guid Id) : IQuery<ReceivableDto>;

internal sealed class GetReceivableHandler(
    IReceivableRepository repository) : IQueryHandler<GetReceivableQuery, ReceivableDto>
{
    public async Task<Result<ReceivableDto>> Handle(GetReceivableQuery request, CancellationToken cancellationToken)
    {
        var receivable = await repository.GetAsync(request.Id, cancellationToken);
        return receivable is null ? FinanceErrors.ReceivableNotFound : FinanceMapping.ToDto(receivable);
    }
}

public sealed record SearchReceivablesQuery(
    string? Q = null,
    string? Status = null,
    DateOnly? DueFrom = null,
    DateOnly? DueTo = null,
    Guid? CustomerId = null,
    int Page = 1,
    int PageSize = 25) : IQuery<PagedResult<ReceivableSummaryDto>>;

internal sealed class SearchReceivablesHandler(
    IReceivableRepository repository) : IQueryHandler<SearchReceivablesQuery, PagedResult<ReceivableSummaryDto>>
{
    public async Task<Result<PagedResult<ReceivableSummaryDto>>> Handle(SearchReceivablesQuery r, CancellationToken cancellationToken)
    {
        ReceivableStatus? status = null;
        if (!string.IsNullOrWhiteSpace(r.Status) && Enum.TryParse<ReceivableStatus>(r.Status, true, out var s))
        {
            status = s;
        }

        var filter = new ReceivableSearchFilter(r.Q, status, r.DueFrom, r.DueTo, r.CustomerId, r.Page, r.PageSize);
        var paged = await repository.SearchAsync(filter, cancellationToken);

        var dtos = paged.Items.Select(FinanceMapping.ToSummary).ToList();
        return new PagedResult<ReceivableSummaryDto>(dtos, paged.Page, paged.PageSize, paged.TotalCount);
    }
}

// ---------- Payables Use Cases ----------

public sealed record CreatePayableCommand(
    Guid? EstablishmentId,
    string Description,
    decimal Amount,
    DateOnly DueDate,
    Guid? SupplierId = null,
    string? SupplierName = null,
    Guid? CategoryId = null,
    int InstallmentNumber = 1,
    int TotalInstallments = 1,
    string? Notes = null) : ICommand<PayableDto>;

internal sealed class CreatePayableHandler(
    IPayableRepository repository,
    ITenantContext tenant) : ICommandHandler<CreatePayableCommand, PayableDto>
{
    public async Task<Result<PayableDto>> Handle(CreatePayableCommand r, CancellationToken cancellationToken)
    {
        if (r.Amount <= 0)
        {
            return FinanceErrors.InvalidAmount;
        }

        var payable = new Payable(
            tenant.RequireTenantId(),
            r.EstablishmentId,
            r.Description,
            r.Amount,
            r.DueDate,
            r.SupplierId,
            r.SupplierName,
            r.CategoryId,
            r.InstallmentNumber,
            r.TotalInstallments,
            originType: "manual",
            originId: null,
            r.Notes);

        repository.Add(payable);
        await repository.SaveChangesAsync(cancellationToken);

        return FinanceMapping.ToDto(payable);
    }
}

public sealed record PayPayableCommand(
    Guid Id,
    decimal Amount,
    Guid AccountId,
    DateTimeOffset? PaidAt = null,
    string? Note = null) : ICommand<PayableDto>;

internal sealed class PayPayableHandler(
    IPayableRepository payableRepo,
    IFinancialAccountRepository accountRepo,
    IFinancialTransactionRepository txRepo,
    IClock clock) : ICommandHandler<PayPayableCommand, PayableDto>
{
    public async Task<Result<PayableDto>> Handle(PayPayableCommand r, CancellationToken cancellationToken)
    {
        var payable = await payableRepo.GetAsync(r.Id, cancellationToken);
        if (payable is null)
        {
            return FinanceErrors.PayableNotFound;
        }

        var account = await accountRepo.GetAsync(r.AccountId, cancellationToken);
        if (account is null)
        {
            return FinanceErrors.AccountNotFound;
        }

        var paidAt = r.PaidAt ?? clock.UtcNow;
        var payResult = payable.Pay(r.Amount, r.AccountId, paidAt, r.Note);
        if (!payResult.IsSuccess)
        {
            return payResult.Error;
        }

        var withdrawResult = account.Withdraw(
            r.Amount,
            $"Pagamento: {payable.Description}",
            paidAt,
            payable.CategoryId,
            originType: "payable",
            originId: payable.Id,
            payableId: payable.Id);

        if (!withdrawResult.IsSuccess)
        {
            return withdrawResult.Error;
        }

        txRepo.Add(withdrawResult.Value);
        await payableRepo.SaveChangesAsync(cancellationToken);

        return FinanceMapping.ToDto(payable);
    }
}

public sealed record CancelPayableCommand(Guid Id, string Reason) : ICommand<PayableDto>;

internal sealed class CancelPayableHandler(
    IPayableRepository repository) : ICommandHandler<CancelPayableCommand, PayableDto>
{
    public async Task<Result<PayableDto>> Handle(CancelPayableCommand r, CancellationToken cancellationToken)
    {
        var payable = await repository.GetAsync(r.Id, cancellationToken);
        if (payable is null)
        {
            return FinanceErrors.PayableNotFound;
        }

        var cancelResult = payable.Cancel(r.Reason);
        if (!cancelResult.IsSuccess)
        {
            return cancelResult.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return FinanceMapping.ToDto(payable);
    }
}

public sealed record GetPayableQuery(Guid Id) : IQuery<PayableDto>;

internal sealed class GetPayableHandler(
    IPayableRepository repository) : IQueryHandler<GetPayableQuery, PayableDto>
{
    public async Task<Result<PayableDto>> Handle(GetPayableQuery request, CancellationToken cancellationToken)
    {
        var payable = await repository.GetAsync(request.Id, cancellationToken);
        return payable is null ? FinanceErrors.PayableNotFound : FinanceMapping.ToDto(payable);
    }
}

public sealed record SearchPayablesQuery(
    string? Q = null,
    string? Status = null,
    DateOnly? DueFrom = null,
    DateOnly? DueTo = null,
    Guid? SupplierId = null,
    int Page = 1,
    int PageSize = 25) : IQuery<PagedResult<PayableSummaryDto>>;

internal sealed class SearchPayablesHandler(
    IPayableRepository repository) : IQueryHandler<SearchPayablesQuery, PagedResult<PayableSummaryDto>>
{
    public async Task<Result<PagedResult<PayableSummaryDto>>> Handle(SearchPayablesQuery r, CancellationToken cancellationToken)
    {
        PayableStatus? status = null;
        if (!string.IsNullOrWhiteSpace(r.Status) && Enum.TryParse<PayableStatus>(r.Status, true, out var s))
        {
            status = s;
        }

        var filter = new PayableSearchFilter(r.Q, status, r.DueFrom, r.DueTo, r.SupplierId, r.Page, r.PageSize);
        var paged = await repository.SearchAsync(filter, cancellationToken);

        var dtos = paged.Items.Select(FinanceMapping.ToSummary).ToList();
        return new PagedResult<PayableSummaryDto>(dtos, paged.Page, paged.PageSize, paged.TotalCount);
    }
}

// ---------- Categories Use Cases ----------

public sealed record ListCategoriesQuery : IQuery<IReadOnlyList<FinancialCategoryDto>>;

internal sealed class ListCategoriesHandler(
    IFinancialCategoryRepository repository) : IQueryHandler<ListCategoriesQuery, IReadOnlyList<FinancialCategoryDto>>
{
    public async Task<Result<IReadOnlyList<FinancialCategoryDto>>> Handle(ListCategoriesQuery request, CancellationToken cancellationToken)
    {
        var categories = await repository.ListAsync(cancellationToken);
        IReadOnlyList<FinancialCategoryDto> dtos = categories.Select(FinanceMapping.ToDto).ToList();
        return Result.Success(dtos);
    }
}

public sealed record CreateCategoryCommand(
    string Name,
    string Type,
    string? Color = null) : ICommand<FinancialCategoryDto>;

internal sealed class CreateCategoryHandler(
    IFinancialCategoryRepository repository,
    ITenantContext tenant) : ICommandHandler<CreateCategoryCommand, FinancialCategoryDto>
{
    public async Task<Result<FinancialCategoryDto>> Handle(CreateCategoryCommand r, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<CategoryType>(r.Type, true, out var type))
        {
            type = CategoryType.Income;
        }

        var category = new FinancialCategory(tenant.RequireTenantId(), r.Name, type, r.Color);
        repository.Add(category);
        await repository.SaveChangesAsync(cancellationToken);

        return FinanceMapping.ToDto(category);
    }
}

// ---------- Overview Use Case ----------

public sealed record GetFinanceOverviewQuery : IQuery<FinanceOverviewDto>;

internal sealed class GetFinanceOverviewHandler(
    IFinancialAccountRepository accountRepo,
    IReceivableRepository receivableRepo,
    IPayableRepository payableRepo,
    IClock clock) : IQueryHandler<GetFinanceOverviewQuery, FinanceOverviewDto>
{
    public async Task<Result<FinanceOverviewDto>> Handle(GetFinanceOverviewQuery request, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(clock.UtcNow.DateTime);
        var accounts = await accountRepo.ListAsync(cancellationToken);
        var totalBalance = accounts.Where(a => a.Status == AccountStatus.Active).Sum(a => a.Balance);

        var pendingReceivablesList = await receivableRepo.ListPendingAsync(null, cancellationToken);
        var pendingReceivables = pendingReceivablesList.Sum(r => r.Amount - r.PaidAmount);
        var overdueReceivables = pendingReceivablesList.Where(r => r.DueDate < today).Sum(r => r.Amount - r.PaidAmount);

        var pendingPayablesList = await payableRepo.ListPendingAsync(null, cancellationToken);
        var pendingPayables = pendingPayablesList.Sum(p => p.Amount - p.PaidAmount);
        var overduePayables = pendingPayablesList.Where(p => p.DueDate < today).Sum(p => p.Amount - p.PaidAmount);

        var recentReceivables = pendingReceivablesList.OrderBy(r => r.DueDate).Take(5).Select(FinanceMapping.ToSummary).ToList();
        var recentPayables = pendingPayablesList.OrderBy(p => p.DueDate).Take(5).Select(FinanceMapping.ToSummary).ToList();

        return new FinanceOverviewDto(
            totalBalance,
            pendingReceivables,
            overdueReceivables,
            pendingPayables,
            overduePayables,
            accounts.Count(a => a.Status == AccountStatus.Active),
            accounts.Select(FinanceMapping.ToSummary).ToList(),
            recentReceivables,
            recentPayables);
    }
}
