using Orbe.Application.Pagination;
using Orbe.Modules.Finance.Domain;
using Orbe.SharedKernel.Results;

namespace Orbe.Modules.Finance.Application;

public interface IFinancialAccountRepository
{
    Task<FinancialAccount?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<FinancialAccount?> GetDefaultAsync(CancellationToken cancellationToken);

    Task<FinancialAccount?> GetByTypeAsync(FinancialAccountType type, CancellationToken cancellationToken);

    Task<IReadOnlyList<FinancialAccount>> ListAsync(CancellationToken cancellationToken);

    void Add(FinancialAccount account);

    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Executa um lançamento e salva; se outro lançamento mudou a mesma conta ao mesmo tempo (o saldo é uma linha disputada),
    /// descarta o que foi carregado e repete a operação inteira com os dados atuais.
    /// </summary>
    Task<Result> SaveWithRetryAsync(Func<CancellationToken, Task<Result>> operation, CancellationToken cancellationToken);
}

public interface IFinancialTransactionRepository
{
    Task<IReadOnlyList<FinancialTransaction>> ListByAccountAsync(Guid accountId, int limit, CancellationToken cancellationToken);

    Task<IReadOnlyList<FinancialTransaction>> ListRecentAsync(int limit, CancellationToken cancellationToken);

    /// <summary>Total já lançado (créditos − débitos) para uma origem, ex.: recebimentos de um pedido.</summary>
    Task<decimal> SumByOriginAsync(string originType, Guid originId, CancellationToken cancellationToken);

    void Add(FinancialTransaction transaction);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public sealed record ReceivableSearchFilter(
    string? Q,
    ReceivableStatus? Status,
    DateOnly? DueFrom,
    DateOnly? DueTo,
    Guid? CustomerId,
    int Page = 1,
    int PageSize = 25);

public interface IReceivableRepository
{
    Task<Receivable?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<Receivable?> GetByOriginAsync(string originType, Guid originId, CancellationToken cancellationToken);

    Task<PagedResult<Receivable>> SearchAsync(ReceivableSearchFilter filter, CancellationToken cancellationToken);

    Task<IReadOnlyList<Receivable>> ListPendingAsync(DateOnly? upToDueDate, CancellationToken cancellationToken);

    void Add(Receivable receivable);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public sealed record PayableSearchFilter(
    string? Q,
    PayableStatus? Status,
    DateOnly? DueFrom,
    DateOnly? DueTo,
    Guid? SupplierId,
    int Page = 1,
    int PageSize = 25);

public interface IPayableRepository
{
    Task<Payable?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<Payable?> GetByOriginAsync(string originType, Guid originId, CancellationToken cancellationToken);

    Task<PagedResult<Payable>> SearchAsync(PayableSearchFilter filter, CancellationToken cancellationToken);

    Task<IReadOnlyList<Payable>> ListPendingAsync(DateOnly? upToDueDate, CancellationToken cancellationToken);

    void Add(Payable payable);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public interface IFinancialCategoryRepository
{
    Task<IReadOnlyList<FinancialCategory>> ListAsync(CancellationToken cancellationToken);

    Task<FinancialCategory?> GetAsync(Guid id, CancellationToken cancellationToken);

    void Add(FinancialCategory category);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
