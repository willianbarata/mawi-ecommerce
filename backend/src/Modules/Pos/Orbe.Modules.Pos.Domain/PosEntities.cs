using System.Security.Cryptography;
using System.Text;
using Orbe.SharedKernel.Domain;
using Orbe.SharedKernel.Results;

namespace Orbe.Modules.Pos.Domain;

// ============================================================
// Etiqueta de balança (F7-BE-07 / CA-POS-05)
// ============================================================

public enum ScaleLabelMode
{
    /// <summary>Etiqueta traz o preço (centavos) — padrão.</summary>
    Price = 0,

    /// <summary>Etiqueta traz o peso (gramas).</summary>
    Weight = 1,
}

public sealed record ScaleLabelSettings(string Prefix = "2", int ItemCodeDigits = 5, ScaleLabelMode Mode = ScaleLabelMode.Price);

public sealed record ScaleLabel(string ItemCode, decimal? Price, decimal? WeightKg);

/// <summary>EAN-13 de balança: prefixo 2 · código do item · valor (preço ou peso) · dígito verificador.</summary>
public static class ScaleLabels
{
    public static ScaleLabel? Parse(string? raw, ScaleLabelSettings settings)
    {
        var code = new string((raw ?? string.Empty).Where(char.IsDigit).ToArray());
        if (code.Length != 13 || !code.StartsWith(settings.Prefix, StringComparison.Ordinal) || !ValidEan13(code))
        {
            return null;
        }

        var start = settings.Prefix.Length;
        var itemCode = code.Substring(start, settings.ItemCodeDigits);
        // Formato "2 CCCCC 0 VVVVV X": o dígito entre código e valor é livre (às vezes verificador do preço).
        var valueDigits = code.Substring(13 - 1 - 5, 5);
        var value = decimal.Parse(valueDigits, System.Globalization.CultureInfo.InvariantCulture);
        return settings.Mode == ScaleLabelMode.Price
            ? new ScaleLabel(itemCode, value / 100m, null)
            : new ScaleLabel(itemCode, null, value / 1000m);
    }

    public static bool ValidEan13(string code)
    {
        if (code.Length != 13 || !code.All(char.IsDigit))
        {
            return false;
        }

        var sum = 0;
        for (var i = 0; i < 12; i++)
        {
            sum += (code[i] - '0') * (i % 2 == 0 ? 1 : 3);
        }

        return (10 - (sum % 10)) % 10 == code[12] - '0';
    }

    /// <summary>Quantidade do item a partir do preço da etiqueta (3 casas), para o pedido calcular com o preço do cadastro.</summary>
    public static decimal QuantityFor(ScaleLabel label, decimal unitPrice) =>
        label.WeightKg ?? (unitPrice <= 0 ? 1m : decimal.Round(label.Price!.Value / unitPrice, 3, MidpointRounding.AwayFromZero));
}

// ============================================================
// Terminal (F7-BE-01): caixa físico pareado por código
// ============================================================

public sealed record TerminalSettings(
    int PaperWidth = 80,
    bool OpenDrawer = true,
    bool QuickMode = false,
    bool IssueNfce = true,
    decimal CashLimit = 1000m,
    decimal DiscountLimitPercent = 10m,
    ScaleLabelSettings? ScaleLabel = null);

public sealed class PosTerminal : AggregateRoot<Guid>
{
    public static readonly TimeSpan PairingValidity = TimeSpan.FromMinutes(10);

    private PosTerminal()
    {
    }

    private PosTerminal(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public string Name { get; private set; } = string.Empty;

    public Guid? EstablishmentId { get; private set; }

    public TerminalSettings Settings { get; private set; } = new();

    public string? PairingCodeHash { get; private set; }

    public DateTimeOffset? PairingExpiresAt { get; private set; }

    /// <summary>Hash da chave do dispositivo pareado (a chave fica só no aparelho).</summary>
    public string? DeviceKeyHash { get; private set; }

    public string? DeviceName { get; private set; }

    public DateTimeOffset? PairedAt { get; private set; }

    public bool IsActive { get; private set; } = true;

    public static Result<PosTerminal> Create(Guid tenantId, string name, Guid? establishmentId, TerminalSettings? settings)
    {
        var terminal = new PosTerminal(tenantId) { EstablishmentId = establishmentId };
        var result = terminal.Update(name, settings ?? new TerminalSettings(), true);
        return result.IsFailure ? result.Error : terminal;
    }

    public Result Update(string name, TerminalSettings settings, bool isActive)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 60)
        {
            return PosErrors.InvalidName;
        }

        if (settings.PaperWidth is not (58 or 80) || settings.CashLimit < 0 || settings.DiscountLimitPercent is < 0 or > 100)
        {
            return PosErrors.InvalidSettings;
        }

        if (settings.ScaleLabel is { } s && (s.Prefix.Length is < 1 or > 2 || !s.Prefix.All(char.IsDigit) || s.ItemCodeDigits is < 4 or > 6))
        {
            return PosErrors.InvalidSettings;
        }

        Name = name.Trim();
        Settings = settings;
        IsActive = isActive;
        return Result.Success();
    }

    /// <summary>Gera o código de 6 dígitos que o gerente digita no aparelho (válido por 10 minutos).</summary>
    public string NewPairingCode(DateTimeOffset now)
    {
        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("000000", System.Globalization.CultureInfo.InvariantCulture);
        PairingCodeHash = Hash($"{Id:N}:{code}");
        PairingExpiresAt = now.Add(PairingValidity);
        return code;
    }

    public bool MatchesCode(string code, DateTimeOffset now) =>
        PairingCodeHash is not null && PairingExpiresAt > now && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(PairingCodeHash), Encoding.ASCII.GetBytes(Hash($"{Id:N}:{code.Trim()}")));

    /// <summary>Pareia o aparelho: devolve a chave (uma vez) e invalida o código. Pareamento novo desconecta o aparelho anterior.</summary>
    public string Pair(string deviceName, DateTimeOffset now)
    {
        var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        DeviceKeyHash = Hash(key);
        DeviceName = string.IsNullOrWhiteSpace(deviceName) ? "Dispositivo" : deviceName.Trim()[..Math.Min(deviceName.Trim().Length, 60)];
        PairedAt = now;
        PairingCodeHash = null;
        PairingExpiresAt = null;
        return key;
    }

    public bool AcceptsDevice(string? deviceKey) =>
        IsActive && DeviceKeyHash is not null && deviceKey is not null &&
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(DeviceKeyHash), Encoding.ASCII.GetBytes(Hash(deviceKey.Trim())));

    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
}

// ============================================================
// Sessão de caixa (F7-BE-01 / CA-POS-04)
// ============================================================

public enum CashSessionStatus
{
    Open = 0,
    Closed = 1,
}

public enum CashMovementKind
{
    Opening = 0,
    Sale = 1,
    Withdrawal = 2,
    Supply = 3,
    SaleCanceled = 4,
}

public sealed record CashMovement(Guid Id, CashMovementKind Kind, string Method, decimal Amount, string? Reason, Guid? OrderId, DateTimeOffset At, Guid? UserId, Guid? AuthorizedBy);

public sealed record CashCount(decimal Denomination, int Quantity)
{
    public decimal Total => Denomination * Quantity;
}

public sealed record MethodTotal(string Method, decimal Amount);

public sealed class CashSession : AggregateRoot<Guid>
{
    public static readonly decimal[] Denominations = [200m, 100m, 50m, 20m, 10m, 5m, 2m, 1m, 0.5m, 0.25m, 0.1m, 0.05m];

    private List<CashMovement> _movements = [];
    private List<CashCount> _count = [];

    private CashSession()
    {
    }

    private CashSession(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public Guid TerminalId { get; private set; }

    public Guid OperatorId { get; private set; }

    public string OperatorName { get; private set; } = string.Empty;

    public CashSessionStatus Status { get; private set; }

    public DateTimeOffset OpenedAt { get; private set; }

    public decimal OpeningAmount { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    public decimal? CountedCash { get; private set; }

    public decimal? ExpectedCash { get; private set; }

    /// <summary>Contado − esperado (negativo = falta, "quebra de caixa").</summary>
    public decimal? Difference { get; private set; }

    public bool BlindCount { get; private set; }

    public string? CloseNotes { get; private set; }

    public IReadOnlyList<CashMovement> Movements => _movements;

    public IReadOnlyList<CashCount> Count => _count;

    public static Result<CashSession> Open(Guid tenantId, Guid terminalId, Guid operatorId, string operatorName, decimal openingAmount, DateTimeOffset now)
    {
        if (openingAmount < 0)
        {
            return PosErrors.InvalidAmount;
        }

        var session = new CashSession(tenantId)
        {
            TerminalId = terminalId,
            OperatorId = operatorId,
            OperatorName = operatorName,
            Status = CashSessionStatus.Open,
            OpenedAt = now,
            OpeningAmount = decimal.Round(openingAmount, 2),
        };
        session._movements.Add(new CashMovement(Ids.New(), CashMovementKind.Opening, "Cash", session.OpeningAmount, "Fundo de troco", null, now, operatorId, null));
        return session;
    }

    public Result RegisterSale(Guid orderId, IEnumerable<MethodTotal> payments, DateTimeOffset now, Guid? userId)
    {
        if (Status != CashSessionStatus.Open)
        {
            return PosErrors.SessionClosed;
        }

        foreach (var p in payments)
        {
            _movements.Add(new CashMovement(Ids.New(), CashMovementKind.Sale, p.Method, p.Amount, null, orderId, now, userId, null));
        }

        return Result.Success();
    }

    public Result RegisterCancellation(Guid orderId, DateTimeOffset now, Guid? userId, string reason)
    {
        var sale = _movements.Where(m => m.Kind == CashMovementKind.Sale && m.OrderId == orderId).ToList();
        if (sale.Count == 0 || _movements.Any(m => m.Kind == CashMovementKind.SaleCanceled && m.OrderId == orderId))
        {
            return PosErrors.SaleNotFound;
        }

        foreach (var m in sale)
        {
            _movements.Add(new CashMovement(Ids.New(), CashMovementKind.SaleCanceled, m.Method, -m.Amount, reason, orderId, now, userId, null));
        }

        return Result.Success();
    }

    /// <summary>Sangria (retirada) ou suprimento (reforço) com motivo; acima do limite exige autorização.</summary>
    public Result<CashMovement> Move(CashMovementKind kind, decimal amount, string reason, DateTimeOffset now, Guid? userId, Guid? authorizedBy)
    {
        if (Status != CashSessionStatus.Open)
        {
            return PosErrors.SessionClosed;
        }

        if (kind is not (CashMovementKind.Withdrawal or CashMovementKind.Supply) || amount <= 0)
        {
            return PosErrors.InvalidAmount;
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            return PosErrors.ReasonRequired;
        }

        if (kind == CashMovementKind.Withdrawal && amount > ExpectedCashNow())
        {
            return PosErrors.NotEnoughCash;
        }

        var movement = new CashMovement(Ids.New(), kind, "Cash", decimal.Round(amount, 2), reason.Trim(), null, now, userId, authorizedBy);
        _movements.Add(movement);
        return movement;
    }

    public decimal ExpectedCashNow() => _movements.Where(m => m.Method == "Cash").Sum(m => m.Kind == CashMovementKind.Withdrawal ? -m.Amount : m.Amount);

    public IReadOnlyList<MethodTotal> TotalsByMethod() =>
        _movements.Where(m => m.Kind is CashMovementKind.Sale or CashMovementKind.SaleCanceled)
            .GroupBy(m => m.Method).Select(g => new MethodTotal(g.Key, g.Sum(m => m.Amount))).OrderBy(t => t.Method).ToList();

    /// <summary>RN-POS-06: dinheiro em caixa acima do limite sugere sangria.</summary>
    public bool NeedsWithdrawal(decimal cashLimit) => cashLimit > 0 && ExpectedCashNow() > cashLimit;

    /// <summary>Fechamento com contagem por cédula/moeda. Conferência cega: o operador não vê o esperado antes de contar.</summary>
    public Result Close(IEnumerable<CashCount> count, bool blind, string? notes, DateTimeOffset now)
    {
        if (Status != CashSessionStatus.Open)
        {
            return PosErrors.SessionClosed;
        }

        var list = count.Where(c => c.Quantity > 0).ToList();
        if (list.Any(c => c.Quantity < 0 || !Denominations.Contains(c.Denomination)))
        {
            return PosErrors.InvalidCount;
        }

        _count = list;
        CountedCash = list.Sum(c => c.Total);
        ExpectedCash = ExpectedCashNow();
        Difference = CountedCash - ExpectedCash;
        BlindCount = blind;
        CloseNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        Status = CashSessionStatus.Closed;
        ClosedAt = now;
        return Result.Success();
    }
}

// ============================================================
// Venda do PDV (F7-BE-02) — idempotente pelo id gerado no aparelho
// ============================================================

public sealed class PosSale : AggregateRoot<Guid>
{
    private PosSale()
    {
    }

    public PosSale(Guid tenantId, Guid clientId, Guid terminalId, Guid sessionId, Guid orderId, long number, decimal total, decimal change, bool offline, DateTimeOffset soldAt, DateTimeOffset now)
        : base(Ids.New(), tenantId)
    {
        ClientId = clientId;
        TerminalId = terminalId;
        SessionId = sessionId;
        OrderId = orderId;
        Number = number;
        Total = total;
        Change = change;
        Offline = offline;
        SoldAt = soldAt;
        SyncedAt = now;
    }

    public Guid ClientId { get; private set; }

    public Guid TerminalId { get; private set; }

    public Guid SessionId { get; private set; }

    public Guid OrderId { get; private set; }

    public long Number { get; private set; }

    public decimal Total { get; private set; }

    public decimal Change { get; private set; }

    public bool Offline { get; private set; }

    public DateTimeOffset SoldAt { get; private set; }

    public DateTimeOffset SyncedAt { get; private set; }

    public bool Canceled { get; private set; }

    public void MarkCanceled() => Canceled = true;
}

// ============================================================
// Impressão (F7-BE-06) — fila para o agente
// ============================================================

public enum PrintJobKind
{
    Receipt = 0,
    Withdrawal = 1,
    Supply = 2,
    Closing = 3,
    Test = 4,
    Kitchen = 5,
}

public enum PrintJobStatus
{
    Pending = 0,
    Printing = 1,
    Done = 2,
    Failed = 3,
}

/// <summary>Linha do cupom (o agente converte em ESC/POS): texto, alinhamento, negrito, tamanho, QR Code, corte, gaveta.</summary>
public sealed record PrintLine(string Type, string? Text = null, string Align = "left", bool Bold = false, int Size = 1);

public sealed class PrintJob : AggregateRoot<Guid>
{
    private List<PrintLine> _lines = [];

    private PrintJob()
    {
    }

    public PrintJob(Guid tenantId, Guid terminalId, PrintJobKind kind, string title, IEnumerable<PrintLine> lines, bool openDrawer, DateTimeOffset now)
        : base(Ids.New(), tenantId)
    {
        TerminalId = terminalId;
        Kind = kind;
        Title = title;
        _lines = lines.ToList();
        OpenDrawer = openDrawer;
        QueuedAt = now;
    }

    public Guid TerminalId { get; private set; }

    public PrintJobKind Kind { get; private set; }

    public string Title { get; private set; } = string.Empty;

    public bool OpenDrawer { get; private set; }

    public PrintJobStatus Status { get; private set; }

    public int Attempts { get; private set; }

    public string? Error { get; private set; }

    public DateTimeOffset QueuedAt { get; private set; }

    public DateTimeOffset? PrintedAt { get; private set; }

    public IReadOnlyList<PrintLine> Lines => _lines;

    public void Take() => Status = PrintJobStatus.Printing;

    public void Complete(bool ok, string? error, DateTimeOffset now)
    {
        Attempts++;
        Status = ok ? PrintJobStatus.Done : Attempts >= 3 ? PrintJobStatus.Failed : PrintJobStatus.Pending;
        Error = ok ? null : error?[..Math.Min(error.Length, 300)];
        PrintedAt = ok ? now : PrintedAt;
    }
}

/// <summary>Agente de impressão pareado ao terminal (chave só no computador do agente).</summary>
public sealed class PrintAgent : AggregateRoot<Guid>
{
    private PrintAgent()
    {
    }

    public PrintAgent(Guid tenantId, Guid terminalId, string name, string keyHash, DateTimeOffset now)
        : base(Ids.New(), tenantId)
    {
        TerminalId = terminalId;
        Name = name;
        KeyHash = keyHash;
        PairedAt = now;
    }

    public Guid TerminalId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string KeyHash { get; private set; } = string.Empty;

    public DateTimeOffset PairedAt { get; private set; }

    public DateTimeOffset? LastSeenAt { get; private set; }

    public string? Version { get; private set; }

    public void Seen(DateTimeOffset now, string? version)
    {
        LastSeenAt = now;
        Version = version?[..Math.Min(version.Length, 30)];
    }
}

/// <summary>Índice global chave do agente → empresa (sem RLS, ADR-008): o agente não tem login nem domínio.</summary>
[TenantExempt]
public sealed class PrintAgentKey
{
    private PrintAgentKey()
    {
    }

    public PrintAgentKey(string keyHash, Guid tenantId, Guid agentId)
    {
        KeyHash = keyHash;
        TenantId = tenantId;
        AgentId = agentId;
    }

    public string KeyHash { get; private set; } = string.Empty;

    public Guid TenantId { get; private set; }

    public Guid AgentId { get; private set; }
}

public static class PosErrors
{
    public static readonly Error InvalidName = Error.Validation("pos.invalid_name", "Informe o nome do caixa (até 60 caracteres).");
    public static readonly Error InvalidSettings = Error.Validation("pos.invalid_settings", "Confira bobina (58/80 mm), limites e etiqueta de balança.");
    public static readonly Error TerminalNotFound = Error.NotFound("pos.terminal_not_found", "Caixa não encontrado.");
    public static readonly Error InvalidPairingCode = Error.Validation("pos.invalid_pairing_code", "Código de pareamento inválido ou vencido. Gere outro no painel.");
    public static readonly Error DeviceNotPaired = Error.Forbidden("pos.device_not_paired", "Este aparelho não está pareado com o caixa. Pareie de novo com o código do painel.");
    public static readonly Error SessionOpen = Error.Conflict("pos.session_open", "Este caixa já está aberto.");
    public static readonly Error SessionClosed = Error.Conflict("pos.session_closed", "Abra o caixa antes de vender (RN-POS-01).");
    public static readonly Error SessionNotFound = Error.NotFound("pos.session_not_found", "Caixa não encontrado ou fechado.");
    public static readonly Error InvalidAmount = Error.Validation("pos.invalid_amount", "Valor inválido.");
    public static readonly Error ReasonRequired = Error.Validation("pos.reason_required", "Informe o motivo.");
    public static readonly Error NotEnoughCash = Error.Validation("pos.not_enough_cash", "Não há esse valor em dinheiro no caixa.");
    public static readonly Error InvalidCount = Error.Validation("pos.invalid_count", "Contagem inválida.");
    public static readonly Error SupervisorRequired = Error.Forbidden("pos.supervisor_required", "Precisa da autorização de um supervisor (PIN).");
    public static readonly Error SaleNotFound = Error.NotFound("pos.sale_not_found", "Venda não encontrada neste caixa.");
    public static readonly Error DocumentRequired = Error.Validation("pos.document_required", "Venda a partir de R$ 10.000,00: informe o CPF/CNPJ do consumidor na NFC-e (RN-POS-05).");
    public static readonly Error AgentNotFound = Error.Unauthorized("pos.agent_unknown", "Agente de impressão não reconhecido. Pareie de novo.");
    public static readonly Error ItemNotFound = Error.NotFound("pos.item_not_found", "Produto não encontrado para esse código.");
}
