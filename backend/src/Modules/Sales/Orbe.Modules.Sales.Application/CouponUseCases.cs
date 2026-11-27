using Orbe.Application.Abstractions;
using Orbe.Application.Messaging;
using Orbe.Modules.Sales.Domain;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.Time;

namespace Orbe.Modules.Sales.Application;

// ---------- Portas ----------

public interface ICouponRepository
{
    Task<IReadOnlyList<Coupon>> ListAsync(CancellationToken cancellationToken);

    Task<Coupon?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<Coupon?> GetByCodeAsync(string code, CancellationToken cancellationToken);

    /// <summary>Trava o cupom até o fim da transação (limite de usos com dois caixas ao mesmo tempo).</summary>
    Task<Coupon?> GetByCodeForUpdateAsync(string code, CancellationToken cancellationToken);

    void Add(Coupon coupon);

    /// <summary>Pedidos não cancelados do cliente (fora rascunho) e quantos usaram o cupom.</summary>
    Task<(int Orders, int CouponUses)> CustomerHistoryAsync(Guid customerId, string code, Guid? exceptOrderId, CancellationToken cancellationToken);
}

// ---------- DTOs ----------

public sealed record CouponDto(Guid Id, string Code, string? Description, string Kind, decimal Value, decimal? MinimumOrder, decimal? MaxDiscount, int? MaxUses, int? MaxUsesPerCustomer, bool FirstPurchaseOnly, DateTimeOffset? ValidFrom, DateTimeOffset? ValidUntil, IReadOnlyList<string> Channels, bool IsActive, int Uses);

internal static class CouponMapping
{
    public static CouponDto ToDto(Coupon c) =>
        new(c.Id, c.Code, c.Description, c.Kind.ToString(), c.Value, c.MinimumOrder, c.MaxDiscount, c.MaxUses, c.MaxUsesPerCustomer, c.FirstPurchaseOnly, c.ValidFrom, c.ValidUntil, c.Channels, c.IsActive, c.Uses);
}

/// <summary>Regras de cupom compartilhadas por pedido, validação avulsa (loja/cardápio) e consumo.</summary>
internal sealed class CouponService(ICouponRepository coupons, IClock clock)
{
    public async Task<Result<CouponApplication>> EvaluateAsync(string code, decimal itemsValue, string? channel, Guid? customerId, Guid? orderId, CancellationToken cancellationToken)
    {
        var coupon = await coupons.GetByCodeAsync(Coupon.NormalizeCode(code), cancellationToken);
        if (coupon is null)
        {
            return SalesErrors.CouponNotFound;
        }

        (int Orders, int CouponUses)? history = customerId is { } id ? await coupons.CustomerHistoryAsync(id, coupon.Code, orderId, cancellationToken) : null;
        return coupon.Evaluate(itemsValue, channel, clock.UtcNow, history?.CouponUses, history?.Orders);
    }

    /// <summary>Conta o uso ao finalizar o pedido, conferindo o limite com o cupom travado.</summary>
    public async Task<Result> ConsumeAsync(Order order, CancellationToken cancellationToken)
    {
        if (order.CouponCode is null)
        {
            return Result.Success();
        }

        var coupon = await coupons.GetByCodeForUpdateAsync(order.CouponCode, cancellationToken);
        if (coupon is null)
        {
            return SalesErrors.CouponNotFound;
        }

        if (coupon.MaxUses is { } max && coupon.Uses >= max)
        {
            return SalesErrors.CouponExhausted;
        }

        coupon.RegisterUse();
        return Result.Success();
    }
}

// ---------- Cadastro ----------

public sealed record SaveCouponCommand(
    Guid? Id,
    string Code,
    string Kind,
    decimal Value,
    string? Description = null,
    decimal? MinimumOrder = null,
    decimal? MaxDiscount = null,
    int? MaxUses = null,
    int? MaxUsesPerCustomer = null,
    bool FirstPurchaseOnly = false,
    DateTimeOffset? ValidFrom = null,
    DateTimeOffset? ValidUntil = null,
    IReadOnlyList<string>? Channels = null,
    bool IsActive = true) : ICommand<CouponDto>;

internal sealed class SaveCouponHandler(ITenantContext tenant, ICouponRepository coupons, IOrderRepository orders) : ICommandHandler<SaveCouponCommand, CouponDto>
{
    public async Task<Result<CouponDto>> Handle(SaveCouponCommand r, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<CouponKind>(r.Kind, true, out var kind))
        {
            return SalesErrors.InvalidCoupon;
        }

        Coupon coupon;
        if (r.Id is { } id)
        {
            var found = await coupons.GetAsync(id, cancellationToken);
            if (found is null)
            {
                return SalesErrors.CouponNotFound;
            }

            coupon = found;
        }
        else
        {
            var created = Coupon.Create(tenant.RequireTenantId(), r.Code);
            if (created.IsFailure)
            {
                return created.Error;
            }

            if (await coupons.GetByCodeAsync(created.Value.Code, cancellationToken) is not null)
            {
                return SalesErrors.CouponDuplicated;
            }

            coupon = created.Value;
            coupons.Add(coupon);
        }

        var updated = coupon.Update(r.Description, kind, r.Value, r.MinimumOrder, r.MaxDiscount, r.MaxUses, r.MaxUsesPerCustomer, r.FirstPurchaseOnly, r.ValidFrom, r.ValidUntil, r.Channels ?? [], r.IsActive);
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        await orders.SaveChangesAsync(cancellationToken);
        return CouponMapping.ToDto(coupon);
    }
}

public sealed record ListCouponsQuery : IQuery<IReadOnlyList<CouponDto>>;

internal sealed class ListCouponsHandler(ICouponRepository coupons) : IQueryHandler<ListCouponsQuery, IReadOnlyList<CouponDto>>
{
    public async Task<Result<IReadOnlyList<CouponDto>>> Handle(ListCouponsQuery request, CancellationToken cancellationToken)
    {
        IReadOnlyList<CouponDto> list = (await coupons.ListAsync(cancellationToken)).OrderByDescending(c => c.IsActive).ThenBy(c => c.Code).Select(CouponMapping.ToDto).ToList();
        return Result.Success(list);
    }
}

/// <summary>POST /sales/coupons/validate: confere antes de fechar (loja, cardápio, balcão).</summary>
public sealed record ValidateCouponCommand(string Code, decimal ItemsValue, string? Channel = null, Guid? CustomerId = null) : ICommand<CouponApplication>;

internal sealed class ValidateCouponHandler(CouponService service) : ICommandHandler<ValidateCouponCommand, CouponApplication>
{
    public Task<Result<CouponApplication>> Handle(ValidateCouponCommand r, CancellationToken cancellationToken) =>
        service.EvaluateAsync(r.Code, r.ItemsValue, r.Channel?.ToLowerInvariant(), r.CustomerId, null, cancellationToken);
}
