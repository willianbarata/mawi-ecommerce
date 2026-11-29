using System.Security.Cryptography;
using Orbe.SharedKernel.Domain;
using Orbe.SharedKernel.Results;

namespace Orbe.Modules.Foodservice.Domain;

// ============================================================
// Encomendas (F8-BE-07): bolos, salgados e festas com antecedência, capacidade diária e sinal.
// ============================================================

/// <summary>Item do cardápio vendido por encomenda (ex.: bolo com 48 h de antecedência e até 6 por dia).</summary>
public sealed class PreorderProduct : AggregateRoot<Guid>
{
    private PreorderProduct()
    {
    }

    private PreorderProduct(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public Guid ItemId { get; private set; }

    public int LeadTimeHours { get; private set; }

    /// <summary>Unidades por dia (0 = sem limite).</summary>
    public int DailyCapacity { get; private set; }

    /// <summary>Sinal obrigatório em % do total (0 = sem sinal).</summary>
    public decimal DepositPercent { get; private set; }

    public bool IsActive { get; private set; } = true;

    public static Result<PreorderProduct> Create(Guid tenantId, Guid itemId, int leadTimeHours, int dailyCapacity, decimal depositPercent, bool isActive)
    {
        var p = new PreorderProduct(tenantId) { ItemId = itemId };
        var r = p.Update(leadTimeHours, dailyCapacity, depositPercent, isActive);
        return r.IsFailure ? r.Error : p;
    }

    public Result Update(int leadTimeHours, int dailyCapacity, decimal depositPercent, bool isActive)
    {
        if (leadTimeHours is < 0 or > 24 * 60 || dailyCapacity is < 0 or > 10000 || depositPercent is < 0 or > 100)
        {
            return FoodserviceErrors.InvalidPreorderProduct;
        }

        LeadTimeHours = leadTimeHours;
        DailyCapacity = dailyCapacity;
        DepositPercent = decimal.Round(depositPercent, 2);
        IsActive = isActive;
        return Result.Success();
    }
}

/// <summary>Regras de data da encomenda (CA-FOOD-07), no fuso da empresa.</summary>
public static class PreorderRules
{
    /// <summary>Primeiro momento possível de retirada/entrega: agora + a maior antecedência dos itens.</summary>
    public static DateTime Earliest(DateTime nowLocal, int leadTimeHours) => nowLocal.AddHours(leadTimeHours);

    /// <summary>A data é aceita se ainda dá tempo de produzir até o horário pedido (sem horário: até o fim do dia).</summary>
    public static bool DateAllowed(DateOnly date, TimeOnly? time, DateTime nowLocal, int leadTimeHours)
    {
        var at = date.ToDateTime(time ?? new TimeOnly(23, 59));
        return at >= Earliest(nowLocal, leadTimeHours);
    }

    /// <summary>Próximas datas disponíveis (antecedência + capacidade) para o seletor da loja.</summary>
    public static IReadOnlyList<DateOnly> AvailableDates(DateTime nowLocal, int leadTimeHours, int days, Func<DateOnly, bool> hasCapacity)
    {
        var today = DateOnly.FromDateTime(nowLocal);
        return Enumerable.Range(0, Math.Clamp(days, 1, 90))
            .Select(today.AddDays)
            .Where(d => DateAllowed(d, null, nowLocal, leadTimeHours) && hasCapacity(d))
            .ToList();
    }
}

public enum PreorderStatus
{
    /// <summary>Esperando o sinal (encomenda feita pela loja).</summary>
    AwaitingDeposit = 0,
    Confirmed = 1,
    InProduction = 2,
    Ready = 3,
    Delivered = 4,
    Canceled = 5,
}

public sealed record PreorderLine(Guid ItemId, Guid? VariantId, string Name, decimal Quantity, decimal UnitPrice, decimal Total, string? Notes, IReadOnlyList<TabModifier> Modifiers, IReadOnlyList<string> ModifierLabels);

public sealed record PreorderPayment(Guid Id, string Method, decimal Amount, DateTimeOffset At);

public sealed class Preorder : AggregateRoot<Guid>
{
    private List<PreorderLine> _lines = [];
    private List<PreorderPayment> _payments = [];

    private Preorder()
    {
    }

    private Preorder(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public string Token { get; private set; } = string.Empty;

    public string CustomerName { get; private set; } = string.Empty;

    public string CustomerPhone { get; private set; } = string.Empty;

    public DateOnly ReadyDate { get; private set; }

    public TimeOnly? ReadyTime { get; private set; }

    public string? Notes { get; private set; }

    public decimal Total { get; private set; }

    public decimal Deposit { get; private set; }

    public PreorderStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public string Source { get; private set; } = "panel";

    public IReadOnlyList<PreorderLine> Lines => _lines;

    public IReadOnlyList<PreorderPayment> Payments => _payments;

    public decimal Paid => _payments.Sum(p => p.Amount);

    public decimal Balance => Math.Max(0, Total - Paid);

    public static Result<Preorder> Create(Guid tenantId, string customerName, string customerPhone, DateOnly date, TimeOnly? time, string? notes, IReadOnlyList<PreorderLine> lines, decimal depositPercent, string source, DateTimeOffset now)
    {
        var phone = new string((customerPhone ?? string.Empty).Where(char.IsDigit).ToArray());
        if (string.IsNullOrWhiteSpace(customerName) || customerName.Trim().Length > 120 || phone.Length is < 10 or > 13)
        {
            return FoodserviceErrors.CustomerRequired;
        }

        if (lines.Count == 0)
        {
            return FoodserviceErrors.Empty;
        }

        var total = lines.Sum(l => l.Total);
        var deposit = decimal.Round(total * Math.Clamp(depositPercent, 0, 100) / 100m, 2, MidpointRounding.AwayFromZero);
        return new Preorder(tenantId)
        {
            Token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant(),
            CustomerName = customerName.Trim(),
            CustomerPhone = phone,
            ReadyDate = date,
            ReadyTime = time,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim()[..Math.Min(notes.Trim().Length, 500)],
            _lines = lines.ToList(),
            Total = total,
            Deposit = deposit,
            Status = deposit > 0 ? PreorderStatus.AwaitingDeposit : PreorderStatus.Confirmed,
            CreatedAt = now,
            Source = source,
        };
    }

    /// <summary>Pagamento (sinal ou saldo). Quando o sinal é atingido, a encomenda é confirmada e entra na produção.</summary>
    public Result AddPayment(string method, decimal amount, DateTimeOffset now)
    {
        amount = decimal.Round(amount, 2);
        if (Status is PreorderStatus.Canceled or PreorderStatus.Delivered || amount <= 0 || amount > Balance)
        {
            return FoodserviceErrors.InvalidPayment;
        }

        _payments = [.. _payments, new PreorderPayment(Ids.New(), method, amount, now)];
        if (Status == PreorderStatus.AwaitingDeposit && Paid >= Deposit)
        {
            Status = PreorderStatus.Confirmed;
        }

        return Result.Success();
    }

    public Result Advance(PreorderStatus target)
    {
        if (Status is PreorderStatus.Canceled or PreorderStatus.Delivered || target == PreorderStatus.AwaitingDeposit)
        {
            return FoodserviceErrors.InvalidTransition;
        }

        if (target == PreorderStatus.Canceled)
        {
            Status = target;
            return Result.Success();
        }

        if (Status == PreorderStatus.AwaitingDeposit || target <= Status)
        {
            return FoodserviceErrors.InvalidTransition;
        }

        // Entrega só com tudo pago (saldo na retirada).
        if (target == PreorderStatus.Delivered && Balance > 0)
        {
            return FoodserviceErrors.BalanceOpen;
        }

        Status = target;
        return Result.Success();
    }
}
