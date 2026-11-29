using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Orbe.Application.Abstractions;
using Orbe.Application.Messaging;
using Orbe.Modules.Catalog.Contracts;
using Orbe.Modules.Finance.Contracts;
using Orbe.Modules.Fiscal.Contracts;
using Orbe.Modules.Identity.Contracts;
using Orbe.Modules.Pos.Contracts;
using Orbe.Modules.Pos.Domain;
using Orbe.Modules.Sales.Contracts;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.Time;

namespace Orbe.Modules.Pos.Application;

// ============================================================
// Portas
// ============================================================

public interface IPosRepository
{
    Task<IReadOnlyList<PosTerminal>> ListTerminalsAsync(CancellationToken cancellationToken);

    Task<PosTerminal?> GetTerminalAsync(Guid id, CancellationToken cancellationToken);

    Task<CashSession?> GetOpenSessionAsync(Guid terminalId, CancellationToken cancellationToken);

    Task<CashSession?> GetSessionAsync(Guid id, CancellationToken cancellationToken);

    Task<CashSession?> GetLastClosedSessionAsync(Guid terminalId, CancellationToken cancellationToken);

    Task<IReadOnlyList<CashSession>> ListSessionsAsync(Guid? terminalId, int take, CancellationToken cancellationToken);

    Task<PosSale?> GetSaleByClientIdAsync(Guid clientId, CancellationToken cancellationToken);

    Task<PosSale?> GetSaleByOrderAsync(Guid orderId, CancellationToken cancellationToken);

    Task<IReadOnlyList<PosSale>> ListSessionSalesAsync(Guid sessionId, CancellationToken cancellationToken);

    Task<IReadOnlyList<PrintJob>> ListJobsAsync(Guid terminalId, int take, CancellationToken cancellationToken);

    Task<PrintJob?> NextJobAsync(Guid terminalId, CancellationToken cancellationToken);

    Task<PrintJob?> GetJobAsync(Guid id, CancellationToken cancellationToken);

    Task<PrintAgent?> GetAgentAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<PrintAgent>> ListAgentsAsync(Guid terminalId, CancellationToken cancellationToken);

    void Add<T>(T entity)
        where T : class;

    void Remove<T>(T entity)
        where T : class;

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

/// <summary>Índice global (sem RLS — ADR-008) chave do agente → empresa, lido antes de existir tenant.</summary>
public interface IPrintAgentKeyIndex
{
    Task<PrintAgentKey?> FindAsync(string keyHash, CancellationToken cancellationToken);
}

/// <summary>Contexto do aparelho da requisição (cabeçalho X-Pos-Device).</summary>
public interface IPosDevice
{
    string? DeviceKey { get; }
}

/// <summary>Catálogo do PDV em cache curto (o preço cobrado é sempre recalculado em Vendas).</summary>
public interface IPosCatalogCache
{
    Task<IReadOnlyList<PosCatalogItem>> GetAsync(Guid tenantId, Func<Task<IReadOnlyList<PosCatalogItem>>> factory, CancellationToken cancellationToken);
}

// ============================================================
// DTOs
// ============================================================

public sealed record TerminalDto(Guid Id, string Name, Guid? EstablishmentId, TerminalSettings Settings, string? DeviceName, DateTimeOffset? PairedAt, bool Paired, bool IsActive, bool HasOpenSession);

public sealed record PairingCodeDto(string Code, DateTimeOffset ExpiresAt);

public sealed record PairedDeviceDto(TerminalDto Terminal, string DeviceKey);

public sealed record CashMovementDto(Guid Id, string Kind, string Method, decimal Amount, string? Reason, Guid? OrderId, DateTimeOffset At, Guid? AuthorizedBy);

public sealed record MethodTotalDto(string Method, decimal Amount);

public sealed record CashSessionDto(
    Guid Id,
    Guid TerminalId,
    string OperatorName,
    string Status,
    DateTimeOffset OpenedAt,
    decimal OpeningAmount,
    DateTimeOffset? ClosedAt,
    decimal? ExpectedCash,
    decimal? CountedCash,
    decimal? Difference,
    bool BlindCount,
    int Sales,
    bool NeedsWithdrawal,
    IReadOnlyList<MethodTotalDto> Totals,
    IReadOnlyList<CashMovementDto> Movements);

public sealed record CashCountDto(decimal Denomination, int Quantity);

public sealed record PosLineDto(Guid ItemId, Guid? VariantId, decimal Quantity);

public sealed record PosPaymentDto(string Method, decimal Amount, decimal? Received, string? Reference);

public sealed record PosSaleResultDto(Guid ClientId, Guid OrderId, long Number, decimal Total, decimal Change, bool Duplicate, IReadOnlyList<IssuedInvoiceSummary> Invoices);

public sealed record PosBatchItemResultDto(Guid ClientId, bool Ok, string? ErrorCode, string? Error, PosSaleResultDto? Sale);

public sealed record PosSaleListItemDto(Guid ClientId, Guid OrderId, long Number, decimal Total, decimal Change, bool Offline, bool Canceled, DateTimeOffset SoldAt);

public sealed record PosLookupDto(PosCatalogItem Item, Guid? VariantId, decimal Quantity, decimal? LabelPrice, string Source);

public sealed record PosPreviewDto(decimal Subtotal, decimal Discount, decimal Total);

public sealed record PrintJobDto(Guid Id, Guid TerminalId, string Kind, string Title, bool OpenDrawer, string Status, int Attempts, string? Error, DateTimeOffset QueuedAt, DateTimeOffset? PrintedAt, IReadOnlyList<PrintLine> Lines, int PaperWidth);

public sealed record PrintAgentDto(Guid Id, Guid TerminalId, string Name, DateTimeOffset PairedAt, DateTimeOffset? LastSeenAt, string? Version);

public sealed record PrintAgentCreatedDto(PrintAgentDto Agent, string Key);

internal static class PosMapping
{
    public static TerminalDto ToDto(PosTerminal t, bool open) => new(t.Id, t.Name, t.EstablishmentId, t.Settings, t.DeviceName, t.PairedAt, t.DeviceKeyHash is not null, t.IsActive, open);

    public static CashSessionDto ToDto(CashSession s, decimal cashLimit, bool showExpected, int sales) => new(
        s.Id, s.TerminalId, s.OperatorName, s.Status.ToString(), s.OpenedAt, s.OpeningAmount, s.ClosedAt,
        showExpected || s.Status == CashSessionStatus.Closed ? s.ExpectedCash ?? s.ExpectedCashNow() : null,
        s.CountedCash, s.Difference, s.BlindCount, sales, s.Status == CashSessionStatus.Open && s.NeedsWithdrawal(cashLimit),
        showExpected || s.Status == CashSessionStatus.Closed ? s.TotalsByMethod().Select(t => new MethodTotalDto(t.Method, t.Amount)).ToList() : [],
        s.Movements.Select(m => new CashMovementDto(m.Id, m.Kind.ToString(), m.Method, m.Amount, m.Reason, m.OrderId, m.At, m.AuthorizedBy)).ToList());

    public static PrintJobDto ToDto(PrintJob j, int width) => new(j.Id, j.TerminalId, j.Kind.ToString(), j.Title, j.OpenDrawer, j.Status.ToString(), j.Attempts, j.Error, j.QueuedAt, j.PrintedAt, j.Lines, width);

    public static PrintAgentDto ToDto(PrintAgent a) => new(a.Id, a.TerminalId, a.Name, a.PairedAt, a.LastSeenAt, a.Version);

    public static string Money(decimal v) => v.ToString("C", CultureInfo.GetCultureInfo("pt-BR"));
}

/// <summary>Terminal do aparelho da requisição: precisa estar pareado com a chave enviada (F7-BE-01).</summary>
public sealed class DeviceGuard(IPosRepository repository, IPosDevice device)
{
    public async Task<Result<PosTerminal>> TerminalAsync(Guid terminalId, CancellationToken cancellationToken)
    {
        var terminal = await repository.GetTerminalAsync(terminalId, cancellationToken);
        if (terminal is null)
        {
            return PosErrors.TerminalNotFound;
        }

        return terminal.AcceptsDevice(device.DeviceKey) ? terminal : PosErrors.DeviceNotPaired;
    }
}

// ============================================================
// Terminais e pareamento (F7-BE-01)
// ============================================================

public sealed record ListTerminalsQuery : IQuery<IReadOnlyList<TerminalDto>>;

internal sealed class ListTerminalsHandler(IPosRepository repository) : IQueryHandler<ListTerminalsQuery, IReadOnlyList<TerminalDto>>
{
    public async Task<Result<IReadOnlyList<TerminalDto>>> Handle(ListTerminalsQuery request, CancellationToken cancellationToken)
    {
        var list = new List<TerminalDto>();
        foreach (var t in (await repository.ListTerminalsAsync(cancellationToken)).OrderBy(t => t.Name))
        {
            list.Add(PosMapping.ToDto(t, await repository.GetOpenSessionAsync(t.Id, cancellationToken) is not null));
        }

        return list;
    }
}

public sealed record SaveTerminalCommand(Guid? Id, string Name, Guid? EstablishmentId, TerminalSettings? Settings, bool IsActive = true) : ICommand<TerminalDto>;

internal sealed class SaveTerminalHandler(IPosRepository repository, ITenantContext tenant) : ICommandHandler<SaveTerminalCommand, TerminalDto>
{
    public async Task<Result<TerminalDto>> Handle(SaveTerminalCommand r, CancellationToken cancellationToken)
    {
        PosTerminal terminal;
        if (r.Id is { } id)
        {
            var existing = await repository.GetTerminalAsync(id, cancellationToken);
            if (existing is null)
            {
                return PosErrors.TerminalNotFound;
            }

            var updated = existing.Update(r.Name, r.Settings ?? existing.Settings, r.IsActive);
            if (updated.IsFailure)
            {
                return updated.Error;
            }

            terminal = existing;
        }
        else
        {
            var created = PosTerminal.Create(tenant.RequireTenantId(), r.Name, r.EstablishmentId, r.Settings);
            if (created.IsFailure)
            {
                return created.Error;
            }

            terminal = created.Value;
            repository.Add(terminal);
        }

        await repository.SaveChangesAsync(cancellationToken);
        return PosMapping.ToDto(terminal, false);
    }
}

public sealed record NewPairingCodeCommand(Guid TerminalId) : ICommand<PairingCodeDto>;

internal sealed class NewPairingCodeHandler(IPosRepository repository, IClock clock) : ICommandHandler<NewPairingCodeCommand, PairingCodeDto>
{
    public async Task<Result<PairingCodeDto>> Handle(NewPairingCodeCommand r, CancellationToken cancellationToken)
    {
        var terminal = await repository.GetTerminalAsync(r.TerminalId, cancellationToken);
        if (terminal is null)
        {
            return PosErrors.TerminalNotFound;
        }

        var code = terminal.NewPairingCode(clock.UtcNow);
        await repository.SaveChangesAsync(cancellationToken);
        return new PairingCodeDto(code, terminal.PairingExpiresAt!.Value);
    }
}

/// <summary>O operador logado digita no aparelho o código gerado no painel: o aparelho recebe a chave do caixa.</summary>
public sealed record PairDeviceCommand(string Code, string? DeviceName) : ICommand<PairedDeviceDto>;

internal sealed class PairDeviceHandler(IPosRepository repository, IClock clock) : ICommandHandler<PairDeviceCommand, PairedDeviceDto>
{
    public async Task<Result<PairedDeviceDto>> Handle(PairDeviceCommand r, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var code = new string((r.Code ?? string.Empty).Where(char.IsDigit).ToArray());
        if (code.Length != 6)
        {
            return PosErrors.InvalidPairingCode;
        }

        var terminal = (await repository.ListTerminalsAsync(cancellationToken)).FirstOrDefault(t => t.IsActive && t.MatchesCode(code, now));
        if (terminal is null)
        {
            return PosErrors.InvalidPairingCode;
        }

        var key = terminal.Pair(r.DeviceName ?? "Dispositivo", now);
        await repository.SaveChangesAsync(cancellationToken);
        return new PairedDeviceDto(PosMapping.ToDto(terminal, await repository.GetOpenSessionAsync(terminal.Id, cancellationToken) is not null), key);
    }
}

public sealed record GetDeviceTerminalQuery(Guid TerminalId) : IQuery<TerminalDto>;

internal sealed class GetDeviceTerminalHandler(DeviceGuard guard, IPosRepository repository) : IQueryHandler<GetDeviceTerminalQuery, TerminalDto>
{
    public async Task<Result<TerminalDto>> Handle(GetDeviceTerminalQuery r, CancellationToken cancellationToken)
    {
        var terminal = await guard.TerminalAsync(r.TerminalId, cancellationToken);
        return terminal.IsFailure ? terminal.Error : PosMapping.ToDto(terminal.Value, await repository.GetOpenSessionAsync(r.TerminalId, cancellationToken) is not null);
    }
}

// ============================================================
// Sessão de caixa, sangria, suprimento e fechamento (F7-BE-01 / CA-POS-04)
// ============================================================

public sealed record GetCurrentSessionQuery(Guid TerminalId) : IQuery<CashSessionDto>;

internal sealed class GetCurrentSessionHandler(DeviceGuard guard, IPosRepository repository, ICurrentUser user) : IQueryHandler<GetCurrentSessionQuery, CashSessionDto>
{
    public async Task<Result<CashSessionDto>> Handle(GetCurrentSessionQuery r, CancellationToken cancellationToken)
    {
        var terminal = await guard.TerminalAsync(r.TerminalId, cancellationToken);
        if (terminal.IsFailure)
        {
            return terminal.Error;
        }

        var session = await repository.GetOpenSessionAsync(r.TerminalId, cancellationToken);
        if (session is null)
        {
            return PosErrors.SessionNotFound;
        }

        var sales = (await repository.ListSessionSalesAsync(session.Id, cancellationToken)).Count(s => !s.Canceled);
        return PosMapping.ToDto(session, terminal.Value.Settings.CashLimit, user.HasPermission(PosPermissions.Supervise), sales);
    }
}

public sealed record OpenSessionCommand(Guid TerminalId, decimal OpeningAmount, string? OperatorName = null) : ICommand<CashSessionDto>;

internal sealed class OpenSessionHandler(DeviceGuard guard, IPosRepository repository, ITenantContext tenant, ICurrentUser user, IClock clock) : ICommandHandler<OpenSessionCommand, CashSessionDto>
{
    public async Task<Result<CashSessionDto>> Handle(OpenSessionCommand r, CancellationToken cancellationToken)
    {
        var terminal = await guard.TerminalAsync(r.TerminalId, cancellationToken);
        if (terminal.IsFailure)
        {
            return terminal.Error;
        }

        if (await repository.GetOpenSessionAsync(r.TerminalId, cancellationToken) is not null)
        {
            return PosErrors.SessionOpen;
        }

        var session = CashSession.Open(tenant.RequireTenantId(), r.TerminalId, user.UserId ?? Guid.Empty, string.IsNullOrWhiteSpace(r.OperatorName) ? "Operador" : r.OperatorName.Trim()[..Math.Min(r.OperatorName.Trim().Length, 80)], r.OpeningAmount, clock.UtcNow);
        if (session.IsFailure)
        {
            return session.Error;
        }

        repository.Add(session.Value);
        await repository.SaveChangesAsync(cancellationToken);
        return PosMapping.ToDto(session.Value, terminal.Value.Settings.CashLimit, true, 0);
    }
}

/// <summary>Fundo de troco sugerido = dinheiro contado no último fechamento.</summary>
public sealed record SuggestedOpeningQuery(Guid TerminalId) : IQuery<decimal>;

internal sealed class SuggestedOpeningHandler(DeviceGuard guard, IPosRepository repository) : IQueryHandler<SuggestedOpeningQuery, decimal>
{
    public async Task<Result<decimal>> Handle(SuggestedOpeningQuery r, CancellationToken cancellationToken)
    {
        var terminal = await guard.TerminalAsync(r.TerminalId, cancellationToken);
        if (terminal.IsFailure)
        {
            return terminal.Error;
        }

        return (await repository.GetLastClosedSessionAsync(r.TerminalId, cancellationToken))?.CountedCash ?? 0m;
    }
}

public sealed record CashMovementCommand(Guid TerminalId, string Kind, decimal Amount, string Reason, string? SupervisorToken) : ICommand<CashSessionDto>;

internal sealed class CashMovementHandler(
    DeviceGuard guard,
    IPosRepository repository,
    ISupervisorApprovals approvals,
    ICurrentUser user,
    ITenantContext tenant,
    IClock clock) : ICommandHandler<CashMovementCommand, CashSessionDto>
{
    public async Task<Result<CashSessionDto>> Handle(CashMovementCommand r, CancellationToken cancellationToken)
    {
        var terminal = await guard.TerminalAsync(r.TerminalId, cancellationToken);
        if (terminal.IsFailure)
        {
            return terminal.Error;
        }

        var session = await repository.GetOpenSessionAsync(r.TerminalId, cancellationToken);
        if (session is null)
        {
            return PosErrors.SessionClosed;
        }

        var kind = string.Equals(r.Kind, "supply", StringComparison.OrdinalIgnoreCase) ? CashMovementKind.Supply : string.Equals(r.Kind, "withdrawal", StringComparison.OrdinalIgnoreCase) ? CashMovementKind.Withdrawal : (CashMovementKind?)null;
        if (kind is null)
        {
            return PosErrors.InvalidAmount;
        }

        // Sangria acima do limite do caixa: só com supervisor (permissão própria ou PIN).
        Guid? authorizedBy = null;
        if (kind == CashMovementKind.Withdrawal && r.Amount > terminal.Value.Settings.CashLimit && !user.HasPermission(PosPermissions.Supervise))
        {
            var approval = approvals.Verify(r.SupervisorToken, PosPermissions.Supervise);
            if (approval is null)
            {
                return PosErrors.SupervisorRequired;
            }

            authorizedBy = approval.SupervisorUserId;
        }

        var moved = session.Move(kind.Value, r.Amount, r.Reason, clock.UtcNow, user.UserId, authorizedBy);
        if (moved.IsFailure)
        {
            return moved.Error;
        }

        var title = kind == CashMovementKind.Withdrawal ? "SANGRIA" : "SUPRIMENTO";
        repository.Add(new PrintJob(tenant.RequireTenantId(), terminal.Value.Id, kind == CashMovementKind.Withdrawal ? PrintJobKind.Withdrawal : PrintJobKind.Supply, title,
        [
            new PrintLine("text", terminal.Value.Name, "center", true),
            new PrintLine("text", title, "center", true, 2),
            new PrintLine("text", $"Valor: {PosMapping.Money(moved.Value.Amount)}", "left", true),
            new PrintLine("text", $"Motivo: {moved.Value.Reason}"),
            new PrintLine("text", $"Data: {FormatLocal(moved.Value.At)}"),
            new PrintLine("feed"),
            new PrintLine("text", "Assinatura: ______________________"),
            new PrintLine("cut"),
        ], kind == CashMovementKind.Withdrawal && terminal.Value.Settings.OpenDrawer, clock.UtcNow));
        await repository.SaveChangesAsync(cancellationToken);
        var sales = (await repository.ListSessionSalesAsync(session.Id, cancellationToken)).Count(s => !s.Canceled);
        return PosMapping.ToDto(session, terminal.Value.Settings.CashLimit, user.HasPermission(PosPermissions.Supervise), sales);
    }

    internal static string FormatLocal(DateTimeOffset at) =>
        TimeZoneInfo.ConvertTime(at, TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo")).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
}

public sealed record CloseSessionCommand(Guid TerminalId, IReadOnlyList<CashCountDto> Count, bool Blind, string? Notes) : ICommand<CashSessionDto>;

internal sealed class CloseSessionHandler(
    DeviceGuard guard,
    IPosRepository repository,
    IFinanceService finance,
    ITenantContext tenant,
    IClock clock) : ICommandHandler<CloseSessionCommand, CashSessionDto>
{
    public async Task<Result<CashSessionDto>> Handle(CloseSessionCommand r, CancellationToken cancellationToken)
    {
        var terminal = await guard.TerminalAsync(r.TerminalId, cancellationToken);
        if (terminal.IsFailure)
        {
            return terminal.Error;
        }

        var session = await repository.GetOpenSessionAsync(r.TerminalId, cancellationToken);
        if (session is null)
        {
            return PosErrors.SessionNotFound;
        }

        var closed = session.Close((r.Count ?? []).Select(c => new CashCount(c.Denomination, c.Quantity)), r.Blind, r.Notes, clock.UtcNow);
        if (closed.IsFailure)
        {
            return closed.Error;
        }

        var sales = (await repository.ListSessionSalesAsync(session.Id, cancellationToken)).Count(s => !s.Canceled);
        var lines = new List<PrintLine>
        {
            new("text", terminal.Value.Name, "center", true),
            new("text", "FECHAMENTO DE CAIXA", "center", true, 2),
            new("text", $"Abertura: {CashMovementHandler.FormatLocal(session.OpenedAt)}"),
            new("text", $"Fechamento: {CashMovementHandler.FormatLocal(session.ClosedAt!.Value)}"),
            new("text", $"Vendas: {sales}"),
            new("line"),
        };
        lines.AddRange(session.TotalsByMethod().Select(t => new PrintLine("text", $"{t.Method}: {PosMapping.Money(t.Amount)}")));
        lines.Add(new PrintLine("line"));
        lines.Add(new PrintLine("text", $"Dinheiro esperado: {PosMapping.Money(session.ExpectedCash ?? 0)}"));
        lines.Add(new PrintLine("text", $"Dinheiro contado: {PosMapping.Money(session.CountedCash ?? 0)}"));
        lines.Add(new PrintLine("text", $"Diferença: {PosMapping.Money(session.Difference ?? 0)}", "left", true));
        lines.Add(new PrintLine("cut"));
        repository.Add(new PrintJob(tenant.RequireTenantId(), terminal.Value.Id, PrintJobKind.Closing, "FECHAMENTO", lines, false, clock.UtcNow));
        await repository.SaveChangesAsync(cancellationToken);

        // CA-POS-04: diferença vai para o financeiro ("quebra de caixa" quando falta).
        if (session.Difference is { } diff && diff != 0)
        {
            var text = diff < 0 ? $"Quebra de caixa — {terminal.Value.Name} (falta de {PosMapping.Money(-diff)})" : $"Sobra de caixa — {terminal.Value.Name} ({PosMapping.Money(diff)})";
            await finance.RegisterCashDifferenceAsync(session.Id, diff, text, clock.UtcNow, cancellationToken);
        }

        return PosMapping.ToDto(session, terminal.Value.Settings.CashLimit, true, sales);
    }
}

public sealed record GetSessionReportQuery(Guid SessionId) : IQuery<CashSessionDto>;

internal sealed class GetSessionReportHandler(IPosRepository repository) : IQueryHandler<GetSessionReportQuery, CashSessionDto>
{
    public async Task<Result<CashSessionDto>> Handle(GetSessionReportQuery r, CancellationToken cancellationToken)
    {
        var session = await repository.GetSessionAsync(r.SessionId, cancellationToken);
        if (session is null)
        {
            return PosErrors.SessionNotFound;
        }

        var terminal = await repository.GetTerminalAsync(session.TerminalId, cancellationToken);
        var sales = (await repository.ListSessionSalesAsync(session.Id, cancellationToken)).Count(s => !s.Canceled);
        return PosMapping.ToDto(session, terminal?.Settings.CashLimit ?? 0, true, sales);
    }
}

public sealed record ListSessionsQuery(Guid? TerminalId) : IQuery<IReadOnlyList<CashSessionDto>>;

internal sealed class ListSessionsHandler(IPosRepository repository) : IQueryHandler<ListSessionsQuery, IReadOnlyList<CashSessionDto>>
{
    public async Task<Result<IReadOnlyList<CashSessionDto>>> Handle(ListSessionsQuery r, CancellationToken cancellationToken)
    {
        var list = new List<CashSessionDto>();
        foreach (var s in await repository.ListSessionsAsync(r.TerminalId, 50, cancellationToken))
        {
            list.Add(PosMapping.ToDto(s, 0, true, (await repository.ListSessionSalesAsync(s.Id, cancellationToken)).Count(x => !x.Canceled)));
        }

        return list;
    }
}

// ============================================================
// Catálogo do PDV, leitura de código e etiqueta de balança (F7-BE-03 / F7-BE-07)
// ============================================================

public sealed record PosCatalogQuery : IQuery<IReadOnlyList<PosCatalogItem>>;

internal sealed class PosCatalogHandler(ICatalogMenu catalog, IPosCatalogCache cache, ITenantContext tenant) : IQueryHandler<PosCatalogQuery, IReadOnlyList<PosCatalogItem>>
{
    public async Task<Result<IReadOnlyList<PosCatalogItem>>> Handle(PosCatalogQuery request, CancellationToken cancellationToken) =>
        Result.Success(await cache.GetAsync(tenant.RequireTenantId(), () => catalog.GetPosCatalogAsync(cancellationToken), cancellationToken));
}

public sealed record PosLookupQuery(Guid TerminalId, string Code) : IQuery<PosLookupDto>;

internal sealed class PosLookupHandler(DeviceGuard guard, ICatalogMenu catalog, IPosCatalogCache cache, ITenantContext tenant) : IQueryHandler<PosLookupQuery, PosLookupDto>
{
    public async Task<Result<PosLookupDto>> Handle(PosLookupQuery r, CancellationToken cancellationToken)
    {
        var terminal = await guard.TerminalAsync(r.TerminalId, cancellationToken);
        if (terminal.IsFailure)
        {
            return terminal.Error;
        }

        var items = await cache.GetAsync(tenant.RequireTenantId(), () => catalog.GetPosCatalogAsync(cancellationToken), cancellationToken);
        return PosLookup.Find(items, r.Code, terminal.Value.Settings.ScaleLabel ?? new ScaleLabelSettings()) is { } found ? found : PosErrors.ItemNotFound;
    }
}

/// <summary>Código lido no caixa: código de barras do item/variação, SKU ou etiqueta de balança (CA-POS-05).</summary>
public static class PosLookup
{
    public static PosLookupDto? Find(IReadOnlyList<PosCatalogItem> items, string code, ScaleLabelSettings scale)
    {
        var clean = (code ?? string.Empty).Trim();
        if (clean.Length == 0)
        {
            return null;
        }

        foreach (var item in items)
        {
            if (item.Variants.FirstOrDefault(v => v.Barcode == clean || string.Equals(v.Sku, clean, StringComparison.OrdinalIgnoreCase)) is { } variant)
            {
                return new PosLookupDto(item, variant.Id, 1m, null, "variant");
            }

            if (item.Barcodes.Contains(clean) || string.Equals(item.Sku, clean, StringComparison.OrdinalIgnoreCase))
            {
                return new PosLookupDto(item, null, 1m, null, "barcode");
            }
        }

        if (ScaleLabels.Parse(clean, scale) is { } label)
        {
            var item = items.FirstOrDefault(i => string.Equals(i.Sku, label.ItemCode, StringComparison.OrdinalIgnoreCase) || i.Barcodes.Contains(label.ItemCode)
                || (int.TryParse(label.ItemCode, out var n) && int.TryParse(i.Sku, out var m) && n == m));
            if (item is not null)
            {
                return new PosLookupDto(item, null, ScaleLabels.QuantityFor(label, item.Price), label.Price, "scale");
            }
        }

        return null;
    }
}

// ============================================================
// Venda (F7-BE-02 / F7-BE-05) — idempotente; em lote para o modo offline
// ============================================================

public sealed record PosSaleCommand(
    Guid ClientId,
    Guid TerminalId,
    IReadOnlyList<PosLineDto> Lines,
    IReadOnlyList<PosPaymentDto> Payments,
    Guid? CustomerId,
    string? CustomerName,
    string? CustomerDocument,
    decimal? DiscountAmount,
    decimal? DiscountPercent,
    string? DiscountReason,
    string? SupervisorToken,
    DateTimeOffset? SoldAt,
    bool Offline) : ICommand<PosSaleResultDto>;

public sealed class PosSaleProcessor(
    DeviceGuard guard,
    IPosRepository repository,
    ISalesPosService sales,
    ISalesFiscalQueries orders,
    IFiscalService fiscal,
    ISupervisorApprovals approvals,
    ICurrentUser user,
    ITenantContext tenant,
    IClock clock)
{
    /// <summary>RN-POS-05: NFC-e a partir de R$ 10.000 exige identificação do consumidor.</summary>
    public const decimal IdentificationThreshold = 10_000m;

    public async Task<Result<PosSaleResultDto>> ProcessAsync(PosSaleCommand r, CancellationToken cancellationToken)
    {
        if (r.ClientId == Guid.Empty)
        {
            return PosErrors.InvalidAmount;
        }

        // Idempotência (CA-POS-03): o mesmo id do aparelho nunca vira duas vendas.
        if (await repository.GetSaleByClientIdAsync(r.ClientId, cancellationToken) is { } existing)
        {
            return new PosSaleResultDto(existing.ClientId, existing.OrderId, existing.Number, existing.Total, existing.Change, true, await fiscal.GetForOrderAsync(existing.OrderId, cancellationToken));
        }

        var terminal = await guard.TerminalAsync(r.TerminalId, cancellationToken);
        if (terminal.IsFailure)
        {
            return terminal.Error;
        }

        var session = await repository.GetOpenSessionAsync(r.TerminalId, cancellationToken);
        if (session is null)
        {
            return PosErrors.SessionClosed;
        }

        var document = new string((r.CustomerDocument ?? string.Empty).Where(char.IsDigit).ToArray());
        var identified = CheckIdentification((r.Payments ?? []).Sum(p => p.Amount), document);
        if (identified.IsFailure)
        {
            return identified.Error;
        }

        var supervisor = approvals.Verify(r.SupervisorToken, PosPermissions.Supervise) is not null || user.HasPermission(PosPermissions.Supervise);

        // CA-POS-06: desconto acima do limite do caixa só com autorização.
        if (r.DiscountPercent is { } pct && pct > terminal.Value.Settings.DiscountLimitPercent && !supervisor)
        {
            return PosErrors.SupervisorRequired;
        }

        var sale = await sales.CreateSaleAsync(new PosSaleRequest(
            (r.Lines ?? []).Select(l => new PosSaleLineRequest(l.ItemId, l.VariantId, l.Quantity)).ToList(),
            (r.Payments ?? []).Select(p => new PosPaymentRequest(p.Method, p.Amount, p.Received, p.Reference)).ToList(),
            r.CustomerId, r.CustomerName, r.DiscountAmount, r.DiscountPercent, r.DiscountReason, supervisor), cancellationToken);
        if (sale.IsFailure)
        {
            return sale.Error.Code == "sales.discount_needs_supervisor" ? PosErrors.SupervisorRequired : sale.Error;
        }

        var now = clock.UtcNow;
        var payments = (r.Payments ?? []).GroupBy(p => p.Method).Select(g => new MethodTotal(g.Key, g.Sum(p => p.Amount))).ToList();
        session.RegisterSale(sale.Value.OrderId, payments, now, user.UserId);
        var pos = new PosSale(tenant.RequireTenantId(), r.ClientId, terminal.Value.Id, session.Id, sale.Value.OrderId, sale.Value.Number, sale.Value.Total, sale.Value.Change, r.Offline, r.SoldAt?.ToUniversalTime() ?? now, now);
        repository.Add(pos);

        IReadOnlyList<IssuedInvoiceSummary> invoices = [];
        if (terminal.Value.Settings.IssueNfce)
        {
            var issued = await fiscal.IssueForOrderAsync(sale.Value.OrderId, document.Length > 0 ? document : null, cancellationToken);
            invoices = issued.IsSuccess ? issued.Value : await fiscal.GetForOrderAsync(sale.Value.OrderId, cancellationToken);
        }

        repository.Add(await ReceiptAsync(terminal.Value, sale.Value, document, invoices, cancellationToken));
        await repository.SaveChangesAsync(cancellationToken);
        return new PosSaleResultDto(r.ClientId, sale.Value.OrderId, sale.Value.Number, sale.Value.Total, sale.Value.Change, false, invoices);
    }

    /// <summary>Valida antes de chamar Vendas: CPF obrigatório acima do limite (RN-POS-05).</summary>
    public static Result CheckIdentification(decimal total, string? document) =>
        total >= IdentificationThreshold && new string((document ?? string.Empty).Where(char.IsDigit).ToArray()).Length is not (11 or 14) ? PosErrors.DocumentRequired : Result.Success();

    private async Task<PrintJob> ReceiptAsync(PosTerminal terminal, PosSaleResult sale, string document, IReadOnlyList<IssuedInvoiceSummary> invoices, CancellationToken cancellationToken)
    {
        var order = await orders.GetOrderAsync(sale.OrderId, cancellationToken);
        var lines = new List<PrintLine>
        {
            new("text", terminal.Name, "center", true),
            new("text", $"VENDA #{sale.Number}", "center", true, 2),
            new("text", CashMovementHandler.FormatLocal(clock.UtcNow), "center"),
            new("line"),
        };
        foreach (var l in order?.Lines ?? [])
        {
            lines.Add(new PrintLine("text", $"{l.Quantity.ToString("0.###", CultureInfo.GetCultureInfo("pt-BR"))} x {l.Name}"));
            lines.Add(new PrintLine("text", PosMapping.Money(l.Total), "right"));
        }

        lines.Add(new PrintLine("line"));
        if (order?.Discount is > 0)
        {
            lines.Add(new PrintLine("text", $"Desconto: {PosMapping.Money(order.Discount)}", "right"));
        }

        lines.Add(new PrintLine("text", $"TOTAL {PosMapping.Money(sale.Total)}", "right", true, 2));
        lines.AddRange((order?.PaymentMethods ?? []).Select(m => new PrintLine("text", m, "right")));
        if (sale.Change > 0)
        {
            lines.Add(new PrintLine("text", $"Troco: {PosMapping.Money(sale.Change)}", "right", true));
        }

        if (document.Length > 0)
        {
            lines.Add(new PrintLine("text", $"CPF/CNPJ: {document}"));
        }

        if (invoices.FirstOrDefault(i => i.Type == "Nfce") is { } nfce)
        {
            lines.Add(new PrintLine("line"));
            lines.Add(new PrintLine("text", $"NFC-e nº {nfce.Number} série {nfce.Series} — homologação, sem valor fiscal", "center"));
            lines.Add(new PrintLine("qr", nfce.AccessKey, "center"));
        }

        lines.Add(new PrintLine("feed"));
        lines.Add(new PrintLine("cut"));
        var cash = (order?.PaymentMethods ?? []).Contains("Cash");
        return new PrintJob(tenant.RequireTenantId(), terminal.Id, PrintJobKind.Receipt, $"Venda #{sale.Number}", lines, cash && terminal.Settings.OpenDrawer, clock.UtcNow);
    }
}

internal sealed class PosSaleHandler(PosSaleProcessor processor) : ICommandHandler<PosSaleCommand, PosSaleResultDto>
{
    public Task<Result<PosSaleResultDto>> Handle(PosSaleCommand request, CancellationToken cancellationToken) => processor.ProcessAsync(request, cancellationToken);
}

public sealed record PosSaleBatchCommand(IReadOnlyList<PosSaleCommand> Sales) : ICommand<IReadOnlyList<PosBatchItemResultDto>>;

/// <summary>Vendas feitas sem internet sobem em lote, em ordem; cada uma é idempotente (RN-POS-08 / CA-POS-03).</summary>
internal sealed class PosSaleBatchHandler(IServiceScopeFactory scopes, ITenantContext tenant) : ICommandHandler<PosSaleBatchCommand, IReadOnlyList<PosBatchItemResultDto>>
{
    public async Task<Result<IReadOnlyList<PosBatchItemResultDto>>> Handle(PosSaleBatchCommand r, CancellationToken cancellationToken)
    {
        var results = new List<PosBatchItemResultDto>();
        foreach (var sale in (r.Sales ?? []).Take(100))
        {
            // Cada venda num escopo próprio (contextos do banco limpos), como se chegasse sozinha.
            await using var scope = scopes.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenant.RequireTenantId(), tenant.EstablishmentId);
            var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();
            Result<PosSaleResultDto> result;
            try
            {
                result = await dispatcher.Send(sale with { Offline = true }, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Uma venda com problema não derruba o lote: fica para reenviar (o aparelho tenta de novo).
                results.Add(new PosBatchItemResultDto(sale.ClientId, false, "pos.sale_failed", ex.GetType().Name + ": " + ex.Message, null));
                continue;
            }

            results.Add(result.IsSuccess
                ? new PosBatchItemResultDto(sale.ClientId, true, null, null, result.Value)
                : new PosBatchItemResultDto(sale.ClientId, false, result.Error.Code, result.Error.Message, null));
        }

        IReadOnlyList<PosBatchItemResultDto> list = results;
        return Result.Success(list);
    }
}

public sealed record PosPreviewCommand(IReadOnlyList<PosLineDto> Lines, decimal? DiscountAmount, decimal? DiscountPercent) : IQuery<PosPreviewDto>;

/// <summary>Total da tela com o preço do canal PDV (o cobrado é recalculado na venda).</summary>
internal sealed class PosPreviewHandler(IPricingService pricing, ITenantContext tenant, IClock clock) : IQueryHandler<PosPreviewCommand, PosPreviewDto>
{
    public async Task<Result<PosPreviewDto>> Handle(PosPreviewCommand r, CancellationToken cancellationToken)
    {
        var quote = await pricing.QuoteAsync(new PriceRequest((r.Lines ?? []).Select(l => new PriceRequestLine(l.ItemId, l.VariantId, l.Quantity)).ToList(), SalesChannels.Pos, tenant.EstablishmentId, null, null, clock.UtcNow), cancellationToken);
        var subtotal = quote.Total;
        var discount = r.DiscountAmount is { } a ? Math.Min(a, subtotal) : r.DiscountPercent is { } p ? decimal.Round(subtotal * p / 100m, 2, MidpointRounding.AwayFromZero) : 0m;
        return new PosPreviewDto(subtotal, discount, subtotal - discount);
    }
}

public sealed record ListSessionSalesQuery(Guid TerminalId) : IQuery<IReadOnlyList<PosSaleListItemDto>>;

internal sealed class ListSessionSalesHandler(DeviceGuard guard, IPosRepository repository) : IQueryHandler<ListSessionSalesQuery, IReadOnlyList<PosSaleListItemDto>>
{
    public async Task<Result<IReadOnlyList<PosSaleListItemDto>>> Handle(ListSessionSalesQuery r, CancellationToken cancellationToken)
    {
        var terminal = await guard.TerminalAsync(r.TerminalId, cancellationToken);
        if (terminal.IsFailure)
        {
            return terminal.Error;
        }

        var session = await repository.GetOpenSessionAsync(r.TerminalId, cancellationToken);
        IReadOnlyList<PosSaleListItemDto> list = session is null ? [] : (await repository.ListSessionSalesAsync(session.Id, cancellationToken))
            .OrderByDescending(s => s.SoldAt).Select(s => new PosSaleListItemDto(s.ClientId, s.OrderId, s.Number, s.Total, s.Change, s.Offline, s.Canceled, s.SoldAt)).ToList();
        return Result.Success(list);
    }
}

public sealed record CancelPosSaleCommand(Guid TerminalId, Guid OrderId, string Reason) : ICommand;

internal sealed class CancelPosSaleHandler(DeviceGuard guard, IPosRepository repository, ISalesPosService sales, ICurrentUser user, IClock clock) : ICommandHandler<CancelPosSaleCommand>
{
    public async Task<Result> Handle(CancelPosSaleCommand r, CancellationToken cancellationToken)
    {
        var terminal = await guard.TerminalAsync(r.TerminalId, cancellationToken);
        if (terminal.IsFailure)
        {
            return terminal.Error;
        }

        var sale = await repository.GetSaleByOrderAsync(r.OrderId, cancellationToken);
        var session = sale is null ? null : await repository.GetSessionAsync(sale.SessionId, cancellationToken);
        if (sale is null || sale.Canceled || session is null || sale.TerminalId != r.TerminalId)
        {
            return PosErrors.SaleNotFound;
        }

        if (string.IsNullOrWhiteSpace(r.Reason))
        {
            return PosErrors.ReasonRequired;
        }

        var canceled = await sales.CancelSaleAsync(r.OrderId, r.Reason, true, cancellationToken);
        if (canceled.IsFailure)
        {
            return canceled;
        }

        sale.MarkCanceled();
        if (session.Status == CashSessionStatus.Open)
        {
            session.RegisterCancellation(r.OrderId, clock.UtcNow, user.UserId, r.Reason.Trim());
        }

        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

// ============================================================
// Impressão (F7-BE-06): fila por terminal, consumida pelo agente
// ============================================================

public sealed record ListPrintJobsQuery(Guid TerminalId) : IQuery<IReadOnlyList<PrintJobDto>>;

internal sealed class ListPrintJobsHandler(IPosRepository repository) : IQueryHandler<ListPrintJobsQuery, IReadOnlyList<PrintJobDto>>
{
    public async Task<Result<IReadOnlyList<PrintJobDto>>> Handle(ListPrintJobsQuery r, CancellationToken cancellationToken)
    {
        var terminal = await repository.GetTerminalAsync(r.TerminalId, cancellationToken);
        if (terminal is null)
        {
            return PosErrors.TerminalNotFound;
        }

        IReadOnlyList<PrintJobDto> list = (await repository.ListJobsAsync(r.TerminalId, 50, cancellationToken)).Select(j => PosMapping.ToDto(j, terminal.Settings.PaperWidth)).ToList();
        return Result.Success(list);
    }
}

public sealed record TestPrintCommand(Guid TerminalId) : ICommand<PrintJobDto>;

internal sealed class TestPrintHandler(IPosRepository repository, ITenantContext tenant, IClock clock) : ICommandHandler<TestPrintCommand, PrintJobDto>
{
    public async Task<Result<PrintJobDto>> Handle(TestPrintCommand r, CancellationToken cancellationToken)
    {
        var terminal = await repository.GetTerminalAsync(r.TerminalId, cancellationToken);
        if (terminal is null)
        {
            return PosErrors.TerminalNotFound;
        }

        var job = new PrintJob(tenant.RequireTenantId(), terminal.Id, PrintJobKind.Test, "Teste de impressão",
        [
            new PrintLine("text", "TESTE DE IMPRESSÃO", "center", true, 2),
            new PrintLine("text", terminal.Name, "center"),
            new PrintLine("text", $"Bobina {terminal.Settings.PaperWidth} mm"),
            new PrintLine("text", "ÁÉÍÓÚ ÂÊÔ ÃÕ Ç à"),
            new PrintLine("qr", "https://orbe.app", "center"),
            new PrintLine("cut"),
        ], terminal.Settings.OpenDrawer, clock.UtcNow);
        repository.Add(job);
        await repository.SaveChangesAsync(cancellationToken);
        return PosMapping.ToDto(job, terminal.Settings.PaperWidth);
    }
}

public sealed record CreatePrintAgentCommand(Guid TerminalId, string Name) : ICommand<PrintAgentCreatedDto>;

internal sealed class CreatePrintAgentHandler(IPosRepository repository, ITenantContext tenant, IClock clock) : ICommandHandler<CreatePrintAgentCommand, PrintAgentCreatedDto>
{
    public async Task<Result<PrintAgentCreatedDto>> Handle(CreatePrintAgentCommand r, CancellationToken cancellationToken)
    {
        var terminal = await repository.GetTerminalAsync(r.TerminalId, cancellationToken);
        if (terminal is null)
        {
            return PosErrors.TerminalNotFound;
        }

        var key = $"pa_{Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24)).ToLowerInvariant()}";
        var hash = PosTerminal.Hash(key);
        var agent = new PrintAgent(tenant.RequireTenantId(), terminal.Id, string.IsNullOrWhiteSpace(r.Name) ? "Agente" : r.Name.Trim()[..Math.Min(r.Name.Trim().Length, 60)], hash, clock.UtcNow);
        repository.Add(agent);
        repository.Add(new PrintAgentKey(hash, agent.TenantId, agent.Id));
        await repository.SaveChangesAsync(cancellationToken);
        return new PrintAgentCreatedDto(PosMapping.ToDto(agent), key);
    }
}

public sealed record ListPrintAgentsQuery(Guid TerminalId) : IQuery<IReadOnlyList<PrintAgentDto>>;

internal sealed class ListPrintAgentsHandler(IPosRepository repository) : IQueryHandler<ListPrintAgentsQuery, IReadOnlyList<PrintAgentDto>>
{
    public async Task<Result<IReadOnlyList<PrintAgentDto>>> Handle(ListPrintAgentsQuery r, CancellationToken cancellationToken)
    {
        if (await repository.GetTerminalAsync(r.TerminalId, cancellationToken) is null)
        {
            return PosErrors.TerminalNotFound;
        }

        IReadOnlyList<PrintAgentDto> list = (await repository.ListAgentsAsync(r.TerminalId, cancellationToken)).Select(PosMapping.ToDto).ToList();
        return Result.Success(list);
    }
}

/// <summary>O agente (já com a empresa definida pela chave) busca o próximo trabalho do seu terminal.</summary>
public sealed record AgentNextJobQuery(Guid AgentId, string? Version) : IQuery<PrintJobDto?>;

internal sealed class AgentNextJobHandler(IPosRepository repository, IClock clock) : IQueryHandler<AgentNextJobQuery, PrintJobDto?>
{
    public async Task<Result<PrintJobDto?>> Handle(AgentNextJobQuery r, CancellationToken cancellationToken)
    {
        var agent = await repository.GetAgentAsync(r.AgentId, cancellationToken);
        if (agent is null)
        {
            return PosErrors.AgentNotFound;
        }

        agent.Seen(clock.UtcNow, r.Version);
        var job = await repository.NextJobAsync(agent.TerminalId, cancellationToken);
        job?.Take();
        await repository.SaveChangesAsync(cancellationToken);
        if (job is null)
        {
            return Result.Success<PrintJobDto?>(null);
        }

        var terminal = await repository.GetTerminalAsync(agent.TerminalId, cancellationToken);
        return Result.Success<PrintJobDto?>(PosMapping.ToDto(job, terminal?.Settings.PaperWidth ?? 80));
    }
}

public sealed record AgentJobResultCommand(Guid AgentId, Guid JobId, bool Ok, string? Error) : ICommand;

internal sealed class AgentJobResultHandler(IPosRepository repository, IClock clock) : ICommandHandler<AgentJobResultCommand>
{
    public async Task<Result> Handle(AgentJobResultCommand r, CancellationToken cancellationToken)
    {
        var agent = await repository.GetAgentAsync(r.AgentId, cancellationToken);
        var job = await repository.GetJobAsync(r.JobId, cancellationToken);
        if (agent is null || job is null || job.TerminalId != agent.TerminalId)
        {
            return PosErrors.SaleNotFound;
        }

        job.Complete(r.Ok, r.Error, clock.UtcNow);
        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
