using Orbe.SharedKernel.Domain;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.ValueObjects;

namespace Orbe.Modules.Payments.Domain;

/// <summary>
/// Registro no Inbox para garantir idempotência de webhooks externos do provedor de pagamento (RN-PAY-02).
/// Cada evento recebido com provider_event_id é registrado antes ou durante o processamento.
/// Repetições com o mesmo provider + provider_event_id são reconhecidas e ignoradas sem reprocessar.
/// </summary>
public sealed class PaymentWebhookInbox : AggregateRoot<Guid>
{
    private PaymentWebhookInbox()
    {
    }

    public PaymentWebhookInbox(Guid tenantId, string provider, string providerEventId, string eventType, string payload, DateTimeOffset receivedAt)
        : base(Ids.New(), tenantId)
    {
        Provider = provider;
        ProviderEventId = providerEventId;
        EventType = eventType;
        Payload = payload;
        ReceivedAt = receivedAt;
        ProcessedAt = receivedAt;
    }

    public string Provider { get; private set; } = string.Empty;

    public string ProviderEventId { get; private set; } = string.Empty;

    public string EventType { get; private set; } = string.Empty;

    public string Payload { get; private set; } = string.Empty;

    public DateTimeOffset ReceivedAt { get; private set; }

    public DateTimeOffset? ProcessedAt { get; private set; }
}

public enum PaymentLinkStatus
{
    Active,
    Paid,
    Expired,
    Canceled,
}

/// <summary>
/// Link de pagamento para envio pelo WhatsApp / mensagens (F3-BE-08, docs/20 §20.8).
/// Possui código curto (slug/token) e expiração configurável.
/// </summary>
public sealed class PaymentLink : AggregateRoot<Guid>
{
    private PaymentLink()
    {
    }

    public PaymentLink(Guid tenantId, Guid orderId, decimal amount, string title, string? description, DateTimeOffset now, TimeSpan validity)
        : base(Ids.New(), tenantId)
    {
        OrderId = orderId;
        Amount = amount;
        Title = title;
        Description = description;
        Slug = Guid.NewGuid().ToString("N")[..12];
        Status = PaymentLinkStatus.Active;
        CreatedAt = now;
        ExpiresAt = now.Add(validity);
    }

    public Guid OrderId { get; private set; }

    public decimal Amount { get; private set; }

    public string Title { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    public string Slug { get; private set; } = string.Empty;

    public PaymentLinkStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? PaidAt { get; private set; }

    public bool MarkPaid(DateTimeOffset now)
    {
        if (Status == PaymentLinkStatus.Paid) return false;
        Status = PaymentLinkStatus.Paid;
        PaidAt = now;
        return true;
    }

    public bool ExpireIfDue(DateTimeOffset now)
    {
        if (Status != PaymentLinkStatus.Active || now < ExpiresAt) return false;
        Status = PaymentLinkStatus.Expired;
        return true;
    }

    public Result Cancel()
    {
        if (Status == PaymentLinkStatus.Paid) return Error.Conflict("payments.link_already_paid", "Link de pagamento já foi pago.");
        Status = PaymentLinkStatus.Canceled;
        return Result.Success();
    }
}

public sealed record InstallmentOption(
    int InstallmentNumber,
    decimal InstallmentAmount,
    decimal TotalAmount,
    bool HasInterest,
    decimal InterestRatePercent);

/// <summary>
/// Configuração de formas de pagamento por canal (F3-BE-09, docs/20 §20.8).
/// Define parcelas máximas, juros, parcela mínima e desconto no Pix por canal (Online/Storefront, Pos, WhatsApp).
/// </summary>
public sealed class PaymentChannelConfig : AggregateRoot<Guid>
{
    private PaymentChannelConfig()
    {
    }

    public PaymentChannelConfig(
        Guid tenantId,
        string channel,
        bool allowPix = true,
        decimal pixDiscountPercent = 0m,
        bool allowCreditCard = true,
        int maxInstallments = 12,
        int maxInstallmentsWithoutInterest = 1,
        decimal monthlyInterestRate = 0m,
        decimal minInstallmentAmount = 5m,
        bool allowBoleto = false,
        decimal boletoDiscountPercent = 0m,
        int boletoDueDays = 3,
        bool allowCash = false,
        bool allowStoreCredit = true,
        bool allowCustomerCredit = false,
        int maxCreditInstallments = 1,
        bool isActive = true)
        : base(Ids.New(), tenantId)
    {
        Channel = channel.Trim();
        Update(
            allowPix,
            pixDiscountPercent,
            allowCreditCard,
            maxInstallments,
            maxInstallmentsWithoutInterest,
            monthlyInterestRate,
            minInstallmentAmount,
            allowBoleto,
            boletoDiscountPercent,
            boletoDueDays,
            allowCash,
            allowStoreCredit,
            allowCustomerCredit,
            maxCreditInstallments,
            isActive);
    }

    public string Channel { get; private set; } = string.Empty;
    public bool AllowPix { get; private set; } = true;
    public decimal PixDiscountPercent { get; private set; }
    public bool AllowCreditCard { get; private set; } = true;
    public int MaxInstallments { get; private set; } = 12;
    public int MaxInstallmentsWithoutInterest { get; private set; } = 1;
    public decimal MonthlyInterestRate { get; private set; }
    public decimal MinInstallmentAmount { get; private set; } = 5m;
    public bool AllowBoleto { get; private set; }
    public decimal BoletoDiscountPercent { get; private set; }
    public int BoletoDueDays { get; private set; } = 3;
    public bool AllowCash { get; private set; }
    public bool AllowStoreCredit { get; private set; } = true;
    public bool AllowCustomerCredit { get; private set; }
    public int MaxCreditInstallments { get; private set; } = 1;
    public bool IsActive { get; private set; } = true;

    public void Update(
        bool allowPix,
        decimal pixDiscountPercent,
        bool allowCreditCard,
        int maxInstallments,
        int maxInstallmentsWithoutInterest,
        decimal monthlyInterestRate,
        decimal minInstallmentAmount,
        bool allowBoleto,
        decimal boletoDiscountPercent,
        int boletoDueDays,
        bool allowCash,
        bool allowStoreCredit,
        bool allowCustomerCredit,
        int maxCreditInstallments,
        bool isActive)
    {
        AllowPix = allowPix;
        PixDiscountPercent = Math.Clamp(pixDiscountPercent, 0m, 100m);
        AllowCreditCard = allowCreditCard;
        MaxInstallments = Math.Clamp(maxInstallments, 1, 36);
        MaxInstallmentsWithoutInterest = Math.Clamp(maxInstallmentsWithoutInterest, 1, MaxInstallments);
        MonthlyInterestRate = Math.Max(0m, monthlyInterestRate);
        MinInstallmentAmount = Math.Max(0m, minInstallmentAmount);
        AllowBoleto = allowBoleto;
        BoletoDiscountPercent = Math.Clamp(boletoDiscountPercent, 0m, 100m);
        BoletoDueDays = Math.Clamp(boletoDueDays, 1, 30);
        AllowCash = allowCash;
        AllowStoreCredit = allowStoreCredit;
        AllowCustomerCredit = allowCustomerCredit;
        MaxCreditInstallments = Math.Clamp(maxCreditInstallments, 1, 36);
        IsActive = isActive;
    }

    public IReadOnlyList<InstallmentOption> SimulateCreditCardInstallments(decimal amount)
    {
        if (!AllowCreditCard || amount <= 0m)
        {
            return Array.Empty<InstallmentOption>();
        }

        var options = new List<InstallmentOption>();
        for (var n = 1; n <= MaxInstallments; n++)
        {
            decimal total;
            bool hasInterest;
            decimal interestRate;

            if (n <= MaxInstallmentsWithoutInterest || MonthlyInterestRate <= 0m)
            {
                total = amount;
                hasInterest = false;
                interestRate = 0m;
            }
            else
            {
                var factor = 1m + ((MonthlyInterestRate / 100m) * n);
                total = Math.Round(amount * factor, 2, MidpointRounding.AwayFromZero);
                hasInterest = true;
                interestRate = MonthlyInterestRate;
            }

            var installmentAmount = Math.Round(total / n, 2, MidpointRounding.AwayFromZero);
            if (n > 1 && MinInstallmentAmount > 0m && installmentAmount < MinInstallmentAmount)
            {
                break;
            }

            options.Add(new InstallmentOption(n, installmentAmount, total, hasInterest, interestRate));
        }

        return options;
    }

    public decimal CalculatePixAmount(decimal amount)
    {
        if (!AllowPix || PixDiscountPercent <= 0m || amount <= 0m)
        {
            return amount;
        }

        var discount = Math.Round(amount * (PixDiscountPercent / 100m), 2, MidpointRounding.AwayFromZero);
        return Math.Max(0m, amount - discount);
    }

    public static PaymentChannelConfig DefaultFor(Guid tenantId, string channel)
    {
        var norm = channel.Trim();
        var isPos = norm.Equals("Pos", StringComparison.OrdinalIgnoreCase);
        return new PaymentChannelConfig(
            tenantId,
            norm,
            allowPix: true,
            pixDiscountPercent: 0m,
            allowCreditCard: true,
            maxInstallments: 12,
            maxInstallmentsWithoutInterest: 1,
            monthlyInterestRate: 0m,
            minInstallmentAmount: 5m,
            allowBoleto: !isPos,
            boletoDiscountPercent: 0m,
            boletoDueDays: 3,
            allowCash: isPos,
            allowStoreCredit: true,
            allowCustomerCredit: isPos,
            maxCreditInstallments: 6,
            isActive: true);
    }
}

/// <summary>
/// Índice global "slug do link → empresa" (sem RLS, ADR-008): o cliente abre o link sem login e o tenant
/// é descoberto só por aqui. Guarda apenas o slug e o id da empresa — nenhum dado do link.
/// </summary>
[Orbe.SharedKernel.Domain.TenantExempt]
public sealed class PaymentLinkSlug
{
    private PaymentLinkSlug()
    {
    }

    public PaymentLinkSlug(string slug, Guid tenantId)
    {
        Slug = slug;
        TenantId = tenantId;
    }

    public string Slug { get; private set; } = string.Empty;

    public Guid TenantId { get; private set; }
}
