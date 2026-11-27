using Orbe.Application.Abstractions;
using Orbe.Application.Messaging;
using Orbe.Modules.Payments.Domain;
using Orbe.SharedKernel.Results;

namespace Orbe.Modules.Payments.Application;

public interface IPaymentChannelConfigRepository
{
    Task<PaymentChannelConfig?> GetByChannelAsync(string channel, CancellationToken cancellationToken);

    Task<IReadOnlyList<PaymentChannelConfig>> ListAsync(CancellationToken cancellationToken);

    void Add(PaymentChannelConfig config);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public sealed record PaymentChannelConfigDto(
    Guid Id,
    string Channel,
    bool AllowPix,
    decimal PixDiscountPercent,
    bool AllowCreditCard,
    int MaxInstallments,
    int MaxInstallmentsWithoutInterest,
    decimal MonthlyInterestRate,
    decimal MinInstallmentAmount,
    bool AllowBoleto,
    decimal BoletoDiscountPercent,
    int BoletoDueDays,
    bool AllowCash,
    bool AllowStoreCredit,
    bool AllowCustomerCredit,
    int MaxCreditInstallments,
    bool IsActive);

public sealed record InstallmentOptionDto(
    int InstallmentNumber,
    decimal InstallmentAmount,
    decimal TotalAmount,
    bool HasInterest,
    decimal InterestRatePercent);

public sealed record PaymentSimulationDto(
    string Channel,
    decimal OriginalAmount,
    decimal PixAmount,
    decimal PixDiscountPercent,
    IReadOnlyList<InstallmentOptionDto> CreditCardInstallments);

public sealed record GetPaymentChannelConfigQuery(string Channel) : IQuery<PaymentChannelConfigDto>;

public sealed record ListPaymentChannelConfigsQuery : IQuery<IReadOnlyList<PaymentChannelConfigDto>>;

public sealed record SavePaymentChannelConfigCommand(
    string Channel,
    bool AllowPix,
    decimal PixDiscountPercent,
    bool AllowCreditCard,
    int MaxInstallments,
    int MaxInstallmentsWithoutInterest,
    decimal MonthlyInterestRate,
    decimal MinInstallmentAmount,
    bool AllowBoleto,
    decimal BoletoDiscountPercent,
    int BoletoDueDays,
    bool AllowCash,
    bool AllowStoreCredit,
    bool AllowCustomerCredit,
    int MaxCreditInstallments,
    bool IsActive) : ICommand<PaymentChannelConfigDto>;

public sealed record SimulatePaymentOptionsQuery(string Channel, decimal Amount) : IQuery<PaymentSimulationDto>;

internal static class PaymentChannelConfigMappings
{
    public static PaymentChannelConfigDto ToDto(this PaymentChannelConfig c) =>
        new(
            c.Id,
            c.Channel,
            c.AllowPix,
            c.PixDiscountPercent,
            c.AllowCreditCard,
            c.MaxInstallments,
            c.MaxInstallmentsWithoutInterest,
            c.MonthlyInterestRate,
            c.MinInstallmentAmount,
            c.AllowBoleto,
            c.BoletoDiscountPercent,
            c.BoletoDueDays,
            c.AllowCash,
            c.AllowStoreCredit,
            c.AllowCustomerCredit,
            c.MaxCreditInstallments,
            c.IsActive);
}

internal sealed class GetPaymentChannelConfigHandler(
    IPaymentChannelConfigRepository repository,
    ITenantContext tenantContext) : IQueryHandler<GetPaymentChannelConfigQuery, PaymentChannelConfigDto>
{
    public async Task<Result<PaymentChannelConfigDto>> Handle(GetPaymentChannelConfigQuery r, CancellationToken cancellationToken)
    {
        var config = await repository.GetByChannelAsync(r.Channel, cancellationToken);
        if (config is not null)
        {
            return config.ToDto();
        }

        var tenantId = tenantContext.TenantId ?? Guid.Empty;
        var defaultConfig = PaymentChannelConfig.DefaultFor(tenantId, r.Channel);
        return defaultConfig.ToDto();
    }
}

internal sealed class ListPaymentChannelConfigsHandler(
    IPaymentChannelConfigRepository repository) : IQueryHandler<ListPaymentChannelConfigsQuery, IReadOnlyList<PaymentChannelConfigDto>>
{
    public async Task<Result<IReadOnlyList<PaymentChannelConfigDto>>> Handle(ListPaymentChannelConfigsQuery r, CancellationToken cancellationToken)
    {
        var list = await repository.ListAsync(cancellationToken);
        return Result.Success<IReadOnlyList<PaymentChannelConfigDto>>(list.Select(c => c.ToDto()).ToList());
    }
}

internal sealed class SavePaymentChannelConfigHandler(
    IPaymentChannelConfigRepository repository,
    ITenantContext tenantContext) : ICommandHandler<SavePaymentChannelConfigCommand, PaymentChannelConfigDto>
{
    public async Task<Result<PaymentChannelConfigDto>> Handle(SavePaymentChannelConfigCommand r, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.TenantId;
        if (!tenantId.HasValue)
        {
            return Error.Unauthorized("payments.tenant_required", "Tenant não identificado no contexto.");
        }

        var existing = await repository.GetByChannelAsync(r.Channel, cancellationToken);
        if (existing is not null)
        {
            existing.Update(
                r.AllowPix,
                r.PixDiscountPercent,
                r.AllowCreditCard,
                r.MaxInstallments,
                r.MaxInstallmentsWithoutInterest,
                r.MonthlyInterestRate,
                r.MinInstallmentAmount,
                r.AllowBoleto,
                r.BoletoDiscountPercent,
                r.BoletoDueDays,
                r.AllowCash,
                r.AllowStoreCredit,
                r.AllowCustomerCredit,
                r.MaxCreditInstallments,
                r.IsActive);
            await repository.SaveChangesAsync(cancellationToken);
            return existing.ToDto();
        }

        var created = new PaymentChannelConfig(
            tenantId.Value,
            r.Channel,
            r.AllowPix,
            r.PixDiscountPercent,
            r.AllowCreditCard,
            r.MaxInstallments,
            r.MaxInstallmentsWithoutInterest,
            r.MonthlyInterestRate,
            r.MinInstallmentAmount,
            r.AllowBoleto,
            r.BoletoDiscountPercent,
            r.BoletoDueDays,
            r.AllowCash,
            r.AllowStoreCredit,
            r.AllowCustomerCredit,
            r.MaxCreditInstallments,
            r.IsActive);

        repository.Add(created);
        await repository.SaveChangesAsync(cancellationToken);
        return created.ToDto();
    }
}

internal sealed class SimulatePaymentOptionsHandler(
    IPaymentChannelConfigRepository repository,
    ITenantContext tenantContext) : IQueryHandler<SimulatePaymentOptionsQuery, PaymentSimulationDto>
{
    public async Task<Result<PaymentSimulationDto>> Handle(SimulatePaymentOptionsQuery r, CancellationToken cancellationToken)
    {
        var config = await repository.GetByChannelAsync(r.Channel, cancellationToken);
        if (config is null)
        {
            var tenantId = tenantContext.TenantId.GetValueOrDefault();
            if (tenantId == Guid.Empty)
            {
                tenantId = Guid.NewGuid();
            }

            config = PaymentChannelConfig.DefaultFor(tenantId, r.Channel);
        }

        var pixAmount = config.CalculatePixAmount(r.Amount);
        var installments = config.SimulateCreditCardInstallments(r.Amount)
            .Select(i => new InstallmentOptionDto(i.InstallmentNumber, i.InstallmentAmount, i.TotalAmount, i.HasInterest, i.InterestRatePercent))
            .ToList();

        return new PaymentSimulationDto(
            config.Channel,
            r.Amount,
            pixAmount,
            config.PixDiscountPercent,
            installments);
    }
}
