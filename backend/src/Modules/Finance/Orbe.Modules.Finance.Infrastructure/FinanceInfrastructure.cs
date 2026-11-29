using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Orbe.Application;
using Orbe.Application.Messaging;
using Orbe.Application.Pagination;
using Orbe.Infrastructure;
using Orbe.Infrastructure.Outbox;
using Orbe.Infrastructure.Persistence;
using Orbe.Modules.Finance.Application;
using Orbe.Modules.Finance.Contracts;
using Orbe.Modules.Finance.Domain;
using Orbe.SharedKernel.Results;
using Orbe.Web.Auth;
using Orbe.Web.Http;
using Orbe.Web.Modules;

namespace Orbe.Modules.Finance.Infrastructure;

public sealed class FinanceDbContext(DbContextOptions<FinanceDbContext> options, IServiceProvider services) : ModuleDbContext(options, services)
{
    public override string Schema => FinanceModuleInfo.Schema;

    public DbSet<FinancialAccount> Accounts => Set<FinancialAccount>();

    public DbSet<FinancialTransaction> Transactions => Set<FinancialTransaction>();

    public DbSet<Receivable> Receivables => Set<Receivable>();

    public DbSet<Payable> Payables => Set<Payable>();

    public DbSet<FinancialCategory> Categories => Set<FinancialCategory>();
}

internal sealed class FinancialAccountConfiguration : IEntityTypeConfiguration<FinancialAccount>
{
    public void Configure(EntityTypeBuilder<FinancialAccount> b)
    {
        b.ToTable("accounts");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(120);
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.InitialBalance).HasPrecision(18, 2);
        b.Property(x => x.Balance).HasPrecision(18, 2);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.BankName).HasMaxLength(80);
        b.Property(x => x.Agency).HasMaxLength(20);
        b.Property(x => x.AccountNumber).HasMaxLength(30);
        b.HasIndex(x => new { x.TenantId, x.Status });
    }
}

internal sealed class FinancialTransactionConfiguration : IEntityTypeConfiguration<FinancialTransaction>
{
    public void Configure(EntityTypeBuilder<FinancialTransaction> b)
    {
        b.ToTable("transactions");
        b.HasKey(x => x.Id);
        b.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.Property(x => x.BalanceAfter).HasPrecision(18, 2);
        b.Property(x => x.Description).HasMaxLength(255);
        b.Property(x => x.OriginType).HasMaxLength(50);
        b.HasIndex(x => new { x.TenantId, x.AccountId, x.Date });
        b.HasIndex(x => new { x.TenantId, x.OriginType, x.OriginId });
    }
}

internal sealed class ReceivableConfiguration : IEntityTypeConfiguration<Receivable>
{
    public void Configure(EntityTypeBuilder<Receivable> b)
    {
        b.ToTable("receivables");
        b.HasKey(x => x.Id);
        b.Property(x => x.Description).HasMaxLength(255);
        b.Property(x => x.CustomerName).HasMaxLength(150);
        b.Property(x => x.OriginalAmount).HasPrecision(18, 2);
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.Property(x => x.PaidAmount).HasPrecision(18, 2);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.OriginType).HasMaxLength(50);
        b.Property(x => x.Notes).HasMaxLength(500);
        b.HasIndex(x => new { x.TenantId, x.Status, x.DueDate });
        b.HasIndex(x => new { x.TenantId, x.CustomerId });
        b.HasIndex(x => new { x.TenantId, x.OriginType, x.OriginId });
    }
}

internal sealed class PayableConfiguration : IEntityTypeConfiguration<Payable>
{
    public void Configure(EntityTypeBuilder<Payable> b)
    {
        b.ToTable("payables");
        b.HasKey(x => x.Id);
        b.Property(x => x.Description).HasMaxLength(255);
        b.Property(x => x.SupplierName).HasMaxLength(150);
        b.Property(x => x.OriginalAmount).HasPrecision(18, 2);
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.Property(x => x.PaidAmount).HasPrecision(18, 2);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.OriginType).HasMaxLength(50);
        b.Property(x => x.Notes).HasMaxLength(500);
        b.HasIndex(x => new { x.TenantId, x.Status, x.DueDate });
        b.HasIndex(x => new { x.TenantId, x.SupplierId });
        b.HasIndex(x => new { x.TenantId, x.OriginType, x.OriginId });
    }
}

internal sealed class FinancialCategoryConfiguration : IEntityTypeConfiguration<FinancialCategory>
{
    public void Configure(EntityTypeBuilder<FinancialCategory> b)
    {
        b.ToTable("categories");
        b.HasKey(x => x.Id);
        b.Property(x => x.Name).HasMaxLength(100);
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Color).HasMaxLength(30);
        b.HasIndex(x => new { x.TenantId, x.Type });
    }
}

internal sealed class FinanceDbContextDesignFactory : IDesignTimeDbContextFactory<FinanceDbContext>
{
    public FinanceDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<FinanceDbContext>()
            .UseNpgsql("Host=localhost;Database=orbe", o => o.MigrationsHistoryTable("__ef_migrations_history", FinanceModuleInfo.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        return new FinanceDbContext(options, new ServiceCollection().AddOrbeInfrastructure().BuildServiceProvider());
    }
}

// ---------- Repositories ----------

internal sealed class FinancialAccountRepository(FinanceDbContext db) : IFinancialAccountRepository
{
    public Task<FinancialAccount?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Accounts.SingleOrDefaultAsync(a => a.Id == id, cancellationToken);

    public Task<FinancialAccount?> GetDefaultAsync(CancellationToken cancellationToken) =>
        db.Accounts.FirstOrDefaultAsync(a => a.IsDefault && a.Status == AccountStatus.Active, cancellationToken);

    public Task<FinancialAccount?> GetByTypeAsync(FinancialAccountType type, CancellationToken cancellationToken) =>
        db.Accounts.FirstOrDefaultAsync(a => a.Type == type && a.Status == AccountStatus.Active, cancellationToken);

    public async Task<IReadOnlyList<FinancialAccount>> ListAsync(CancellationToken cancellationToken) =>
        await db.Accounts.OrderBy(a => a.Name).ToListAsync(cancellationToken);

    public void Add(FinancialAccount account) => db.Accounts.Add(account);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    public async Task<Result> SaveWithRetryAsync(Func<CancellationToken, Task<Result>> operation, CancellationToken cancellationToken)
    {
        const int attempts = 5;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                var result = await operation(cancellationToken);
                if (result.IsFailure)
                {
                    db.ChangeTracker.Clear();
                }

                return result;
            }
            catch (DbUpdateConcurrencyException) when (attempt < attempts)
            {
                db.ChangeTracker.Clear();
                await Task.Delay(Random.Shared.Next(5, 25) * attempt, cancellationToken);
            }
        }
    }
}

internal sealed class FinancialTransactionRepository(FinanceDbContext db) : IFinancialTransactionRepository
{
    public async Task<IReadOnlyList<FinancialTransaction>> ListByAccountAsync(Guid accountId, int limit, CancellationToken cancellationToken) =>
        await db.Transactions.Where(t => t.AccountId == accountId)
            .OrderByDescending(t => t.Date)
            .Take(limit)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<FinancialTransaction>> ListRecentAsync(int limit, CancellationToken cancellationToken) =>
        await db.Transactions.OrderByDescending(t => t.Date)
            .Take(limit)
            .ToListAsync(cancellationToken);

    public async Task<decimal> SumByOriginAsync(string originType, Guid originId, CancellationToken cancellationToken) =>
        await db.Transactions.Where(t => t.OriginType == originType && t.OriginId == originId)
            .SumAsync(t => t.Kind == TransactionKind.Credit ? t.Amount : -t.Amount, cancellationToken);

    public void Add(FinancialTransaction transaction) => db.Transactions.Add(transaction);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

internal sealed class ReceivableRepository(FinanceDbContext db) : IReceivableRepository
{
    public Task<Receivable?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Receivables.SingleOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<Receivable?> GetByOriginAsync(string originType, Guid originId, CancellationToken cancellationToken) =>
        db.Receivables.FirstOrDefaultAsync(r => r.OriginType == originType && r.OriginId == originId, cancellationToken);

    public async Task<PagedResult<Receivable>> SearchAsync(ReceivableSearchFilter filter, CancellationToken cancellationToken)
    {
        var q = db.Receivables.AsQueryable();

        if (!string.IsNullOrWhiteSpace(filter.Q))
        {
            var term = $"%{filter.Q.Trim()}%";
            q = q.Where(r => EF.Functions.ILike(r.Description, term) || (r.CustomerName != null && EF.Functions.ILike(r.CustomerName, term)));
        }

        if (filter.Status.HasValue)
        {
            q = q.Where(r => r.Status == filter.Status.Value);
        }

        if (filter.DueFrom.HasValue)
        {
            q = q.Where(r => r.DueDate >= filter.DueFrom.Value);
        }

        if (filter.DueTo.HasValue)
        {
            q = q.Where(r => r.DueDate <= filter.DueTo.Value);
        }

        if (filter.CustomerId.HasValue)
        {
            q = q.Where(r => r.CustomerId == filter.CustomerId.Value);
        }

        var total = await q.CountAsync(cancellationToken);
        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);

        var items = await q.OrderBy(r => r.DueDate)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<Receivable>(items, page, pageSize, total);
    }

    public async Task<IReadOnlyList<Receivable>> ListPendingAsync(DateOnly? upToDueDate, CancellationToken cancellationToken)
    {
        var q = db.Receivables.Where(r => r.Status == ReceivableStatus.Pending || r.Status == ReceivableStatus.PartiallyPaid);
        if (upToDueDate.HasValue)
        {
            q = q.Where(r => r.DueDate <= upToDueDate.Value);
        }

        return await q.ToListAsync(cancellationToken);
    }

    public void Add(Receivable receivable) => db.Receivables.Add(receivable);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

internal sealed class PayableRepository(FinanceDbContext db) : IPayableRepository
{
    public Task<Payable?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Payables.SingleOrDefaultAsync(p => p.Id == id, cancellationToken);

    public Task<Payable?> GetByOriginAsync(string originType, Guid originId, CancellationToken cancellationToken) =>
        db.Payables.FirstOrDefaultAsync(p => p.OriginType == originType && p.OriginId == originId, cancellationToken);

    public async Task<PagedResult<Payable>> SearchAsync(PayableSearchFilter filter, CancellationToken cancellationToken)
    {
        var q = db.Payables.AsQueryable();

        if (!string.IsNullOrWhiteSpace(filter.Q))
        {
            var term = $"%{filter.Q.Trim()}%";
            q = q.Where(p => EF.Functions.ILike(p.Description, term) || (p.SupplierName != null && EF.Functions.ILike(p.SupplierName, term)));
        }

        if (filter.Status.HasValue)
        {
            q = q.Where(p => p.Status == filter.Status.Value);
        }

        if (filter.DueFrom.HasValue)
        {
            q = q.Where(p => p.DueDate >= filter.DueFrom.Value);
        }

        if (filter.DueTo.HasValue)
        {
            q = q.Where(p => p.DueDate <= filter.DueTo.Value);
        }

        if (filter.SupplierId.HasValue)
        {
            q = q.Where(p => p.SupplierId == filter.SupplierId.Value);
        }

        var total = await q.CountAsync(cancellationToken);
        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);

        var items = await q.OrderBy(p => p.DueDate)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new PagedResult<Payable>(items, page, pageSize, total);
    }

    public async Task<IReadOnlyList<Payable>> ListPendingAsync(DateOnly? upToDueDate, CancellationToken cancellationToken)
    {
        var q = db.Payables.Where(p => p.Status == PayableStatus.Pending || p.Status == PayableStatus.PartiallyPaid);
        if (upToDueDate.HasValue)
        {
            q = q.Where(p => p.DueDate <= upToDueDate.Value);
        }

        return await q.ToListAsync(cancellationToken);
    }

    public void Add(Payable payable) => db.Payables.Add(payable);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

internal sealed class FinancialCategoryRepository(FinanceDbContext db) : IFinancialCategoryRepository
{
    public async Task<IReadOnlyList<FinancialCategory>> ListAsync(CancellationToken cancellationToken) =>
        await db.Categories.Where(c => c.IsActive).OrderBy(c => c.Name).ToListAsync(cancellationToken);

    public Task<FinancialCategory?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Categories.SingleOrDefaultAsync(c => c.Id == id, cancellationToken);

    public void Add(FinancialCategory category) => db.Categories.Add(category);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

// ---------- Module Definition & Endpoints ----------

public sealed class FinanceModule : IModule, IModuleMigrator
{
    public string Code => FinanceModuleInfo.Code;

    public bool IsCore => true;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<FinanceDbContext>(FinanceModuleInfo.Schema, sp => sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString);
        services.AddScoped<IFinancialAccountRepository, FinancialAccountRepository>();
        services.AddScoped<IFinancialTransactionRepository, FinancialTransactionRepository>();
        services.AddScoped<IReceivableRepository, ReceivableRepository>();
        services.AddScoped<IPayableRepository, PayableRepository>();
        services.AddScoped<IFinancialCategoryRepository, FinancialCategoryRepository>();
        services.AddScoped<FinanceService>();
        services.AddScoped<IFinanceService>(sp => sp.GetRequiredService<FinanceService>());
        services.AddHandlersFromAssembly(typeof(IFinancialAccountRepository).Assembly);

        if (configuration.GetValue("Outbox:Enabled", true))
        {
            services.AddSingleton<IHostedService, OutboxProcessor<FinanceDbContext>>();
        }
    }

    public async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        await services.GetRequiredService<FinanceDbContext>().Database.MigrateAsync(cancellationToken);

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        var g = api.MapGroup("/finance").WithTags("Finance");

        // Overview
        g.MapGet("/overview", async (IDispatcher d, CancellationToken ct) =>
            (await d.Send(new GetFinanceOverviewQuery(), ct)).ToHttp())
            .RequirePermission(FinancePermissions.ReportsRead)
            .Produces<FinanceOverviewDto>()
            .WithName("GetFinanceOverview");

        // Accounts
        var accounts = g.MapGroup("/accounts");

        accounts.MapGet("/", async (IDispatcher d, CancellationToken ct) =>
            (await d.Send(new ListAccountsQuery(), ct)).ToHttp())
            .RequirePermission(FinancePermissions.AccountsRead)
            .Produces<IReadOnlyList<FinancialAccountDto>>()
            .WithName("ListFinancialAccounts");

        accounts.MapPost("/", async (CreateAccountApiRequest body, IDispatcher d, CancellationToken ct) =>
            (await d.Send(new CreateAccountCommand(body.EstablishmentId, body.Name, body.Type, body.InitialBalance, body.IsDefault, body.BankName, body.Agency, body.AccountNumber), ct)).ToHttp())
            .RequirePermission(FinancePermissions.AccountsWrite)
            .Produces<FinancialAccountDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithName("CreateFinancialAccount");

        accounts.MapGet("/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) =>
            (await d.Send(new GetAccountQuery(id), ct)).ToHttp())
            .RequirePermission(FinancePermissions.AccountsRead)
            .Produces<FinancialAccountDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("GetFinancialAccount");

        accounts.MapPut("/{id:guid}", async (Guid id, UpdateAccountApiRequest body, IDispatcher d, CancellationToken ct) =>
            (await d.Send(new UpdateAccountCommand(id, body.Name, body.IsDefault, body.BankName, body.Agency, body.AccountNumber), ct)).ToHttp())
            .RequirePermission(FinancePermissions.AccountsWrite)
            .Produces<FinancialAccountDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("UpdateFinancialAccount");

        accounts.MapGet("/{id:guid}/statement", async (Guid id, int? limit, IDispatcher d, CancellationToken ct) =>
            (await d.Send(new GetAccountStatementQuery(id, limit ?? 50), ct)).ToHttp())
            .RequirePermission(FinancePermissions.AccountsRead)
            .Produces<IReadOnlyList<FinancialTransactionDto>>()
            .WithName("GetAccountStatement");

        accounts.MapPost("/{id:guid}/deposit", async (Guid id, AccountTransactionApiRequest body, IDispatcher d, CancellationToken ct) =>
            (await d.Send(new DepositAccountCommand(id, body.Amount, body.Description, body.Date, body.CategoryId), ct)).ToHttp())
            .RequirePermission(FinancePermissions.AccountsWrite)
            .Produces<FinancialTransactionDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithName("DepositAccount");

        accounts.MapPost("/{id:guid}/withdraw", async (Guid id, AccountTransactionApiRequest body, IDispatcher d, CancellationToken ct) =>
            (await d.Send(new WithdrawAccountCommand(id, body.Amount, body.Description, body.Date, body.CategoryId), ct)).ToHttp())
            .RequirePermission(FinancePermissions.AccountsWrite)
            .Produces<FinancialTransactionDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithName("WithdrawAccount");

        // Receivables
        var receivables = g.MapGroup("/receivables");

        receivables.MapGet("/", async (string? q, string? status, DateOnly? dueFrom, DateOnly? dueTo, Guid? customerId, int? page, int? pageSize, IDispatcher d, CancellationToken ct) =>
            (await d.Send(new SearchReceivablesQuery(q, status, dueFrom, dueTo, customerId, page ?? 1, pageSize ?? 25), ct)).ToHttp())
            .RequirePermission(FinancePermissions.ReceivablesRead)
            .Produces<PagedResult<ReceivableSummaryDto>>()
            .WithName("SearchReceivables");

        receivables.MapPost("/", async (CreateReceivableApiRequest body, IDispatcher d, CancellationToken ct) =>
            (await d.Send(new CreateReceivableCommand(body.EstablishmentId, body.Description, body.Amount, body.DueDate, body.CustomerId, body.CustomerName, body.CategoryId, body.InstallmentNumber ?? 1, body.TotalInstallments ?? 1, body.Notes), ct)).ToHttp())
            .RequirePermission(FinancePermissions.ReceivablesWrite)
            .Produces<ReceivableDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithName("CreateReceivable");

        receivables.MapGet("/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) =>
            (await d.Send(new GetReceivableQuery(id), ct)).ToHttp())
            .RequirePermission(FinancePermissions.ReceivablesRead)
            .Produces<ReceivableDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("GetReceivable");

        receivables.MapPost("/{id:guid}/receive", async (Guid id, ReceiveReceivableApiRequest body, IDispatcher d, CancellationToken ct) =>
            (await d.Send(new ReceiveReceivableCommand(id, body.Amount, body.AccountId, body.PaidAt, body.Note), ct)).ToHttp())
            .RequirePermission(FinancePermissions.ReceivablesWrite)
            .Produces<ReceivableDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithName("ReceiveReceivable");

        receivables.MapPost("/{id:guid}/cancel", async (Guid id, CancelApiRequest body, IDispatcher d, CancellationToken ct) =>
            (await d.Send(new CancelReceivableCommand(id, body.Reason), ct)).ToHttp())
            .RequirePermission(FinancePermissions.ReceivablesWrite)
            .Produces<ReceivableDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithName("CancelReceivable");

        // Payables
        var payables = g.MapGroup("/payables");

        payables.MapGet("/", async (string? q, string? status, DateOnly? dueFrom, DateOnly? dueTo, Guid? supplierId, int? page, int? pageSize, IDispatcher d, CancellationToken ct) =>
            (await d.Send(new SearchPayablesQuery(q, status, dueFrom, dueTo, supplierId, page ?? 1, pageSize ?? 25), ct)).ToHttp())
            .RequirePermission(FinancePermissions.PayablesRead)
            .Produces<PagedResult<PayableSummaryDto>>()
            .WithName("SearchPayables");

        payables.MapPost("/", async (CreatePayableApiRequest body, IDispatcher d, CancellationToken ct) =>
            (await d.Send(new CreatePayableCommand(body.EstablishmentId, body.Description, body.Amount, body.DueDate, body.SupplierId, body.SupplierName, body.CategoryId, body.InstallmentNumber ?? 1, body.TotalInstallments ?? 1, body.Notes), ct)).ToHttp())
            .RequirePermission(FinancePermissions.PayablesWrite)
            .Produces<PayableDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithName("CreatePayable");

        payables.MapGet("/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) =>
            (await d.Send(new GetPayableQuery(id), ct)).ToHttp())
            .RequirePermission(FinancePermissions.PayablesRead)
            .Produces<PayableDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("GetPayable");

        payables.MapPost("/{id:guid}/pay", async (Guid id, PayPayableApiRequest body, IDispatcher d, CancellationToken ct) =>
            (await d.Send(new PayPayableCommand(id, body.Amount, body.AccountId, body.PaidAt, body.Note), ct)).ToHttp())
            .RequirePermission(FinancePermissions.PayablesWrite)
            .Produces<PayableDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithName("PayPayable");

        payables.MapPost("/{id:guid}/cancel", async (Guid id, CancelApiRequest body, IDispatcher d, CancellationToken ct) =>
            (await d.Send(new CancelPayableCommand(id, body.Reason), ct)).ToHttp())
            .RequirePermission(FinancePermissions.PayablesWrite)
            .Produces<PayableDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithName("CancelPayable");

        // Categories
        var categories = g.MapGroup("/categories");

        categories.MapGet("/", async (IDispatcher d, CancellationToken ct) =>
            (await d.Send(new ListCategoriesQuery(), ct)).ToHttp())
            .RequirePermission(FinancePermissions.ReportsRead)
            .Produces<IReadOnlyList<FinancialCategoryDto>>()
            .WithName("ListFinancialCategories");

        categories.MapPost("/", async (CreateCategoryApiRequest body, IDispatcher d, CancellationToken ct) =>
            (await d.Send(new CreateCategoryCommand(body.Name, body.Type, body.Color), ct)).ToHttp())
            .RequirePermission(FinancePermissions.AccountsWrite)
            .Produces<FinancialCategoryDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .WithName("CreateFinancialCategory");
    }
}

public sealed record CreateAccountApiRequest(
    Guid? EstablishmentId,
    string Name,
    string Type,
    decimal InitialBalance,
    bool IsDefault,
    string? BankName,
    string? Agency,
    string? AccountNumber);

public sealed record UpdateAccountApiRequest(
    string Name,
    bool IsDefault,
    string? BankName,
    string? Agency,
    string? AccountNumber);

public sealed record AccountTransactionApiRequest(
    decimal Amount,
    string Description,
    DateTimeOffset? Date,
    Guid? CategoryId);

public sealed record CreateReceivableApiRequest(
    Guid? EstablishmentId,
    string Description,
    decimal Amount,
    DateOnly DueDate,
    Guid? CustomerId,
    string? CustomerName,
    Guid? CategoryId,
    int? InstallmentNumber,
    int? TotalInstallments,
    string? Notes);

public sealed record ReceiveReceivableApiRequest(
    decimal Amount,
    Guid AccountId,
    DateTimeOffset? PaidAt,
    string? Note);

public sealed record CreatePayableApiRequest(
    Guid? EstablishmentId,
    string Description,
    decimal Amount,
    DateOnly DueDate,
    Guid? SupplierId,
    string? SupplierName,
    Guid? CategoryId,
    int? InstallmentNumber,
    int? TotalInstallments,
    string? Notes);

public sealed record PayPayableApiRequest(
    decimal Amount,
    Guid AccountId,
    DateTimeOffset? PaidAt,
    string? Note);

public sealed record CancelApiRequest(string Reason);

public sealed record CreateCategoryApiRequest(
    string Name,
    string Type,
    string? Color);
