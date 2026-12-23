using System.Globalization;
using Mawi.Application.Abstractions;
using Mawi.Application.Events;
using Mawi.Application.Messaging;
using Mawi.Modules.Catalog.Contracts;
using Mawi.Modules.Foodservice.Contracts;
using Mawi.Modules.Foodservice.Domain;
using Mawi.Modules.Notifications.Contracts;
using Mawi.Modules.Payments.Contracts;
using Mawi.Modules.Sales.Contracts;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.Time;

namespace Mawi.Modules.Foodservice.Application;

// ============================================================
// Portas
// ============================================================

public interface IFoodserviceRepository
{
    Task<FoodserviceSettings?> GetSettingsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<MenuPeriod>> ListPeriodsAsync(CancellationToken cancellationToken);

    Task<MenuPeriod?> GetPeriodAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<DeliveryArea>> ListAreasAsync(CancellationToken cancellationToken);

    Task<DeliveryArea?> GetAreaAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Courier>> ListCouriersAsync(CancellationToken cancellationToken);

    Task<Courier?> GetCourierAsync(Guid id, CancellationToken cancellationToken);

    Task<Courier?> GetCourierByUserAsync(Guid userId, CancellationToken cancellationToken);

    Task<FoodOrder?> GetOrderAsync(Guid id, CancellationToken cancellationToken);

    Task<FoodOrder?> GetOrderByTokenAsync(string token, CancellationToken cancellationToken);

    Task<FoodOrder?> GetOrderBySalesOrderAsync(Guid salesOrderId, CancellationToken cancellationToken);

    Task<FoodOrder?> GetOrderByClientKeyAsync(string clientKey, CancellationToken cancellationToken);

    Task<IReadOnlyList<FoodOrder>> ListOrdersAsync(IReadOnlyCollection<FoodOrderStatus>? statuses, DateTimeOffset? fromUtc, DateTimeOffset? toUtc, CancellationToken cancellationToken);

    Task<IReadOnlyList<FoodOrder>> ListCourierOrdersAsync(Guid courierId, CancellationToken cancellationToken);

    Task<IReadOnlyList<CourierSettlement>> ListSettlementsAsync(Guid? courierId, CancellationToken cancellationToken);

    void Add<T>(T entity)
        where T : class;

    void Remove<T>(T entity)
        where T : class;

    Task AddPendingAcceptanceAsync(PendingAcceptance pending, CancellationToken cancellationToken);

    Task RemovePendingAcceptanceAsync(Guid foodOrderId, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

/// <summary>Índice global de pedidos aguardando aceite (lido sem tenant pelo serviço de alertas — ADR-008).</summary>
public interface IPendingAcceptanceIndex
{
    Task<IReadOnlyList<PendingAcceptance>> DueAsync(DateTimeOffset now, int take, CancellationToken cancellationToken);
}

/// <summary>
/// Geocodificação do endereço de entrega (CEP + número) para as faixas por raio e polígonos.
/// Produção: adaptador de um serviço de mapas; desenvolvimento/demonstração: simulado (ver Infrastructure).
/// </summary>
public interface IGeocoder
{
    Task<GeoPoint?> GeocodeAsync(FoodAddress address, GeoPoint? origin, CancellationToken cancellationToken);
}

/// <summary>Cache curto do cardápio público (o pedido sempre recalcula no servidor).</summary>
public interface IMenuCache
{
    Task<CatalogMenu> GetAsync(Guid tenantId, Func<Task<CatalogMenu>> factory, CancellationToken cancellationToken);

    void Invalidate(Guid tenantId);
}

// ============================================================
// DTOs
// ============================================================

public sealed record OpeningHoursDto(int Day, string Opens, string Closes);

public sealed record FoodserviceSettingsDto(
    string AcceptanceMode,
    int PrepTimeMinMinutes,
    int PrepTimeMaxMinutes,
    bool StorePaused,
    bool DeliveryPaused,
    string? PauseMessage,
    bool DeliveryEnabled,
    bool PickupEnabled,
    decimal MinimumOrder,
    bool AllowScheduling,
    int MaxScheduleDays,
    int UnacceptedAlertMinutes,
    bool OnlinePixEnabled,
    bool CashOnDeliveryEnabled,
    bool CardOnDeliveryEnabled,
    bool PixOnDeliveryEnabled,
    double? OriginLatitude,
    double? OriginLongitude,
    string? AlertPhone,
    string? AlertEmail,
    IReadOnlyList<OpeningHoursDto> Hours,
    bool IsOpenNow);

public sealed record MenuPeriodDto(Guid Id, string Name, IReadOnlyList<int> Days, string Starts, string Ends, IReadOnlyList<Guid> CategoryIds, bool IsActive);

public sealed record GeoPointDto(double Latitude, double Longitude);

public sealed record DeliveryAreaDto(
    Guid Id,
    string Name,
    string Kind,
    decimal Fee,
    decimal? MinimumOrder,
    int EtaMinMinutes,
    int EtaMaxMinutes,
    IReadOnlyList<string> Districts,
    decimal? MinKm,
    decimal? MaxKm,
    IReadOnlyList<GeoPointDto> Polygon,
    bool IsActive,
    int SortOrder);

public sealed record CourierDto(Guid Id, string Name, string Phone, string? Vehicle, Guid? UserId, bool IsActive);

public sealed record FoodOrderLineDto(string Name, decimal Quantity, string? Options, string? Notes, decimal Total);

public sealed record FoodOrderStatusChangeDto(string Status, DateTimeOffset At, string? Note);

public sealed record FoodAddressDto(string PostalCode, string Street, string Number, string? Complement, string District, string City, string State, string? Reference);

/// <summary>Cartão do painel de pedidos.</summary>
public sealed record FoodOrderDto(
    Guid Id,
    Guid OrderId,
    long Number,
    string Type,
    string Status,
    string PaymentMethod,
    decimal? ChangeFor,
    bool Paid,
    string CustomerName,
    string CustomerPhone,
    FoodAddressDto? Address,
    string? AreaName,
    IReadOnlyList<FoodOrderLineDto> Lines,
    decimal ItemsTotal,
    decimal DeliveryFee,
    decimal Discount,
    decimal Total,
    string? Notes,
    DateTimeOffset? ScheduledFor,
    int EtaMinMinutes,
    int EtaMaxMinutes,
    DateTimeOffset PlacedAt,
    DateTimeOffset? ReceivedAt,
    DateTimeOffset? AcceptedAt,
    DateTimeOffset? ReadyAt,
    DateTimeOffset? DispatchedAt,
    DateTimeOffset? CompletedAt,
    Guid? CourierId,
    string? CourierName,
    string? CancelReason,
    bool Late,
    string TrackingToken,
    IReadOnlyList<FoodOrderStatusChangeDto> History,
    Guid? ChargeId);

public sealed record CourierSettlementPreviewDto(Guid CourierId, string CourierName, int Deliveries, decimal FeesTotal, decimal CashCollected, decimal Balance, IReadOnlyList<FoodOrderDto> Orders);

public sealed record CourierSettlementDto(Guid Id, Guid CourierId, string CourierName, DateTimeOffset SettledAt, int Deliveries, decimal FeesTotal, decimal CashCollected, decimal Balance, string? Notes);

// ---------- Público ----------

public sealed record PublicMenuOptionDto(Guid Id, string Name, decimal Price, bool Available, IReadOnlyList<MenuVariantPrice>? VariantPrices);

public sealed record PublicMenuGroupDto(Guid Id, string Name, int Min, int Max, bool AllowRepeat, string Pricing, string Kind, IReadOnlyList<PublicMenuOptionDto> Options, IReadOnlyList<MenuVariantLimit>? VariantLimits);

public sealed record PublicMenuVariantDto(Guid Id, string Label, decimal Price, bool Available);

public sealed record PublicMenuItemDto(
    Guid Id,
    string Slug,
    string Name,
    string? Description,
    decimal Price,
    decimal? CompareAtPrice,
    string? PromotionName,
    Uri? Thumb,
    Uri? Medium,
    bool Available,
    IReadOnlyList<string> Tags,
    IReadOnlyList<PublicMenuVariantDto> Variants,
    IReadOnlyList<PublicMenuGroupDto> ModifierGroups);

public sealed record PublicMenuCategoryDto(Guid Id, string Name, string Slug, IReadOnlyList<PublicMenuItemDto> Items);

public sealed record PublicMenuDto(
    bool IsOpen,
    bool StorePaused,
    string? PauseMessage,
    bool DeliveryAvailable,
    bool PickupAvailable,
    int PrepTimeMinMinutes,
    int PrepTimeMaxMinutes,
    decimal MinimumOrder,
    bool AllowScheduling,
    int MaxScheduleDays,
    IReadOnlyList<string> PaymentMethods,
    IReadOnlyList<OpeningHoursDto> Hours,
    IReadOnlyList<PublicMenuCategoryDto> Categories);

public sealed record MenuModifierChoiceDto(Guid GroupId, Guid OptionId, int Quantity);

public sealed record MenuOrderLineRequest(Guid ItemId, Guid? VariantId, decimal Quantity, string? Notes, IReadOnlyList<MenuModifierChoiceDto>? Modifiers);

public sealed record MenuAddressRequest(string PostalCode, string Street, string Number, string? Complement, string District, string City, string State, string? Reference);

public sealed record DeliveryQuoteDto(bool Deliverable, string? AreaName, decimal Fee, decimal? MinimumOrder, int EtaMinMinutes, int EtaMaxMinutes, double? DistanceKm);

public sealed record MenuOrderPreviewLineDto(Guid ItemId, Guid? VariantId, string Name, decimal Quantity, decimal UnitPrice, decimal Discount, decimal Total, string? Options, string? Notes);

public sealed record MenuOrderPreviewDto(
    IReadOnlyList<MenuOrderPreviewLineDto> Lines,
    decimal ItemsTotal,
    string? CouponCode,
    decimal Discount,
    string? CouponError,
    decimal DeliveryFee,
    DeliveryQuoteDto? Delivery,
    decimal MinimumOrder,
    bool BelowMinimum,
    int EtaMinMinutes,
    int EtaMaxMinutes,
    decimal Total);

public sealed record MenuCustomerRequest(string Name, string Phone, string? Email);

public sealed record MenuOrderPlacedDto(string Token, long Number, string Status, decimal Total, string PaymentMethod, string? PixCode);

public sealed record PublicOrderTrackingDto(
    long Number,
    string Type,
    string Status,
    string PaymentMethod,
    bool Paid,
    decimal? ChangeFor,
    string? PixCode,
    IReadOnlyList<FoodOrderLineDto> Lines,
    decimal ItemsTotal,
    decimal DeliveryFee,
    decimal Discount,
    decimal Total,
    DateTimeOffset PlacedAt,
    DateTimeOffset? ScheduledFor,
    DateTimeOffset? EstimatedFrom,
    DateTimeOffset? EstimatedTo,
    string? CourierName,
    string? CancelReason,
    IReadOnlyList<FoodOrderStatusChangeDto> History);

internal static class FoodMapping
{
    public static string Hm(TimeOnly t) => t.ToString("HH:mm", CultureInfo.InvariantCulture);

    public static TimeOnly? ParseTime(string? value) =>
        TimeOnly.TryParseExact(value ?? string.Empty, ["HH:mm", "H:mm", "HH:mm:ss"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : null;

    public static FoodserviceSettingsDto ToDto(FoodserviceSettings s, DateTimeOffset now) => new(
        s.AcceptanceMode.ToString(), s.PrepTimeMinMinutes, s.PrepTimeMaxMinutes, s.StorePaused, s.DeliveryPaused, s.PauseMessage,
        s.DeliveryEnabled, s.PickupEnabled, s.MinimumOrder, s.AllowScheduling, s.MaxScheduleDays, s.UnacceptedAlertMinutes,
        s.OnlinePixEnabled, s.CashOnDeliveryEnabled, s.CardOnDeliveryEnabled, s.PixOnDeliveryEnabled, s.OriginLatitude, s.OriginLongitude,
        s.AlertPhone, s.AlertEmail, s.Hours.Select(ToDto).ToList(), s.IsOpenAt(now));

    public static OpeningHoursDto ToDto(OpeningHours h) => new((int)h.Day, Hm(h.Opens), Hm(h.Closes));

    public static MenuPeriodDto ToDto(MenuPeriod p) => new(p.Id, p.Name, p.Days.Select(d => (int)d).ToList(), Hm(p.Starts), Hm(p.Ends), p.CategoryIds, p.IsActive);

    public static DeliveryAreaDto ToDto(DeliveryArea a) => new(
        a.Id, a.Name, a.Kind.ToString(), a.Fee, a.MinimumOrder, a.EtaMinMinutes, a.EtaMaxMinutes, a.Districts, a.MinKm, a.MaxKm,
        a.Polygon.Select(p => new GeoPointDto(p.Latitude, p.Longitude)).ToList(), a.IsActive, a.SortOrder);

    public static CourierDto ToDto(Courier c) => new(c.Id, c.Name, c.Phone, c.Vehicle, c.UserId, c.IsActive);

    public static FoodAddressDto? ToDto(FoodAddress? a) => a is null ? null : new(a.PostalCode, a.Street, a.Number, a.Complement, a.District, a.City, a.State, a.Reference);

    public static FoodOrderDto ToDto(FoodOrder o, DateTimeOffset now, int alertMinutes) => new(
        o.Id, o.OrderId, o.Number, o.Type.ToString(), o.Status.ToString(), o.PaymentMethod.ToString(), o.ChangeFor, o.Paid,
        o.CustomerName, o.CustomerPhone, ToDto(o.Address), o.AreaName,
        o.Lines.Select(l => new FoodOrderLineDto(l.Name, l.Quantity, l.Options, l.Notes, l.Total)).ToList(),
        o.ItemsTotal, o.DeliveryFee, o.Discount, o.Total, o.Notes, o.ScheduledFor, o.EtaMinMinutes, o.EtaMaxMinutes,
        o.PlacedAt, o.ReceivedAt, o.AcceptedAt, o.ReadyAt, o.DispatchedAt, o.CompletedAt, o.CourierId, o.CourierName, o.CancelReason,
        o.IsLate(now, alertMinutes), o.Token, o.History.Select(h => new FoodOrderStatusChangeDto(h.Status.ToString(), h.At, h.Note)).ToList(), o.ChargeId);

    public static CourierSettlementDto ToDto(CourierSettlement s) => new(s.Id, s.CourierId, s.CourierName, s.SettledAt, s.Deliveries, s.FeesTotal, s.CashCollected, s.Balance, s.Notes);

    public static IReadOnlyList<OpeningHours>? ParseHours(IReadOnlyList<OpeningHoursDto>? hours)
    {
        var list = new List<OpeningHours>();
        foreach (var h in hours ?? [])
        {
            if (h.Day is < 0 or > 6 || ParseTime(h.Opens) is not { } opens || ParseTime(h.Closes) is not { } closes)
            {
                return null;
            }

            list.Add(new OpeningHours((DayOfWeek)h.Day, opens, closes));
        }

        return list;
    }

    public static IReadOnlyList<string> PaymentMethods(FoodserviceSettings s, bool onlinePixAvailable)
    {
        var list = new List<string>();
        if (s.OnlinePixEnabled && onlinePixAvailable)
        {
            list.Add(nameof(FoodPaymentMethod.OnlinePix));
        }

        if (s.CashOnDeliveryEnabled)
        {
            list.Add(nameof(FoodPaymentMethod.CashOnDelivery));
        }

        if (s.CardOnDeliveryEnabled)
        {
            list.Add(nameof(FoodPaymentMethod.CardOnDelivery));
        }

        if (s.PixOnDeliveryEnabled)
        {
            list.Add(nameof(FoodPaymentMethod.PixOnDelivery));
        }

        return list;
    }
}

/// <summary>Configurações da empresa, criadas com os valores padrão no primeiro acesso.</summary>
internal sealed class SettingsProvider(IFoodserviceRepository repository, ITenantContext tenant)
{
    public async Task<FoodserviceSettings> GetAsync(CancellationToken cancellationToken)
    {
        var settings = await repository.GetSettingsAsync(cancellationToken);
        if (settings is not null)
        {
            return settings;
        }

        settings = FoodserviceSettings.CreateDefault(tenant.RequireTenantId());
        repository.Add(settings);
        await repository.SaveChangesAsync(cancellationToken);
        return settings;
    }
}

// ============================================================
// Configurações (F5-BE-01)
// ============================================================

public sealed record GetFoodserviceSettingsQuery : IQuery<FoodserviceSettingsDto>;

internal sealed class GetFoodserviceSettingsHandler(SettingsProvider settings, IClock clock) : IQueryHandler<GetFoodserviceSettingsQuery, FoodserviceSettingsDto>
{
    public async Task<Result<FoodserviceSettingsDto>> Handle(GetFoodserviceSettingsQuery request, CancellationToken cancellationToken) =>
        FoodMapping.ToDto(await settings.GetAsync(cancellationToken), clock.UtcNow);
}

public sealed record SaveFoodserviceSettingsCommand(
    string AcceptanceMode,
    int PrepTimeMinMinutes,
    int PrepTimeMaxMinutes,
    bool DeliveryEnabled,
    bool PickupEnabled,
    decimal MinimumOrder,
    bool AllowScheduling,
    int MaxScheduleDays,
    int UnacceptedAlertMinutes,
    bool OnlinePixEnabled,
    bool CashOnDeliveryEnabled,
    bool CardOnDeliveryEnabled,
    bool PixOnDeliveryEnabled,
    double? OriginLatitude,
    double? OriginLongitude,
    string? AlertPhone,
    string? AlertEmail,
    IReadOnlyList<OpeningHoursDto> Hours) : ICommand<FoodserviceSettingsDto>;

internal sealed class SaveFoodserviceSettingsHandler(SettingsProvider provider, IFoodserviceRepository repository, IMenuCache cache, ITenantContext tenant, IClock clock)
    : ICommandHandler<SaveFoodserviceSettingsCommand, FoodserviceSettingsDto>
{
    public async Task<Result<FoodserviceSettingsDto>> Handle(SaveFoodserviceSettingsCommand r, CancellationToken cancellationToken)
    {
        var hours = FoodMapping.ParseHours(r.Hours);
        if (hours is null)
        {
            return FoodserviceErrors.InvalidHours;
        }

        var settings = await provider.GetAsync(cancellationToken);
        var mode = Enum.TryParse<AcceptanceMode>(r.AcceptanceMode, true, out var m) ? m : AcceptanceMode.Manual;
        var result = settings.Update(new FoodserviceSettingsData(
            mode, r.PrepTimeMinMinutes, r.PrepTimeMaxMinutes, r.DeliveryEnabled, r.PickupEnabled, r.MinimumOrder, r.AllowScheduling, r.MaxScheduleDays,
            r.UnacceptedAlertMinutes, r.OnlinePixEnabled, r.CashOnDeliveryEnabled, r.CardOnDeliveryEnabled, r.PixOnDeliveryEnabled,
            r.OriginLatitude, r.OriginLongitude, r.AlertPhone, r.AlertEmail, hours));
        if (result.IsFailure)
        {
            return result.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        cache.Invalidate(tenant.RequireTenantId());
        return FoodMapping.ToDto(settings, clock.UtcNow);
    }
}

/// <summary>Pausar loja/delivery e ajustar o tempo estimado do dia, direto do painel de pedidos.</summary>
public sealed record SetFoodserviceOperationCommand(bool StorePaused, bool DeliveryPaused, string? PauseMessage, int? PrepTimeMinMinutes, int? PrepTimeMaxMinutes) : ICommand<FoodserviceSettingsDto>;

internal sealed class SetFoodserviceOperationHandler(SettingsProvider provider, IFoodserviceRepository repository, IClock clock)
    : ICommandHandler<SetFoodserviceOperationCommand, FoodserviceSettingsDto>
{
    public async Task<Result<FoodserviceSettingsDto>> Handle(SetFoodserviceOperationCommand r, CancellationToken cancellationToken)
    {
        var settings = await provider.GetAsync(cancellationToken);
        var result = settings.SetOperation(r.StorePaused, r.DeliveryPaused, r.PauseMessage, r.PrepTimeMinMinutes, r.PrepTimeMaxMinutes);
        if (result.IsFailure)
        {
            return result.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return FoodMapping.ToDto(settings, clock.UtcNow);
    }
}

// ============================================================
// Períodos do cardápio (F5-BE-02)
// ============================================================

public sealed record ListMenuPeriodsQuery : IQuery<IReadOnlyList<MenuPeriodDto>>;

internal sealed class ListMenuPeriodsHandler(IFoodserviceRepository repository) : IQueryHandler<ListMenuPeriodsQuery, IReadOnlyList<MenuPeriodDto>>
{
    public async Task<Result<IReadOnlyList<MenuPeriodDto>>> Handle(ListMenuPeriodsQuery request, CancellationToken cancellationToken)
    {
        IReadOnlyList<MenuPeriodDto> list = (await repository.ListPeriodsAsync(cancellationToken)).OrderBy(p => p.Starts).Select(FoodMapping.ToDto).ToList();
        return Result.Success(list);
    }
}

public sealed record SaveMenuPeriodCommand(Guid? Id, string Name, IReadOnlyList<int> Days, string Starts, string Ends, IReadOnlyList<Guid> CategoryIds, bool IsActive) : ICommand<MenuPeriodDto>;

internal sealed class SaveMenuPeriodHandler(IFoodserviceRepository repository, IMenuCache cache, ITenantContext tenant) : ICommandHandler<SaveMenuPeriodCommand, MenuPeriodDto>
{
    public async Task<Result<MenuPeriodDto>> Handle(SaveMenuPeriodCommand r, CancellationToken cancellationToken)
    {
        if (FoodMapping.ParseTime(r.Starts) is not { } starts || FoodMapping.ParseTime(r.Ends) is not { } ends || (r.Days ?? []).Any(d => d is < 0 or > 6))
        {
            return FoodserviceErrors.InvalidPeriod;
        }

        var days = (r.Days ?? []).Select(d => (DayOfWeek)d).ToList();
        MenuPeriod period;
        if (r.Id is { } id)
        {
            var existing = await repository.GetPeriodAsync(id, cancellationToken);
            if (existing is null)
            {
                return FoodserviceErrors.NotFound;
            }

            var updated = existing.Update(r.Name, days, starts, ends, r.CategoryIds ?? [], r.IsActive);
            if (updated.IsFailure)
            {
                return updated.Error;
            }

            period = existing;
        }
        else
        {
            var created = MenuPeriod.Create(tenant.RequireTenantId(), r.Name, days, starts, ends, r.CategoryIds ?? [], r.IsActive);
            if (created.IsFailure)
            {
                return created.Error;
            }

            period = created.Value;
            repository.Add(period);
        }

        await repository.SaveChangesAsync(cancellationToken);
        cache.Invalidate(tenant.RequireTenantId());
        return FoodMapping.ToDto(period);
    }
}

public sealed record DeleteMenuPeriodCommand(Guid Id) : ICommand;

internal sealed class DeleteMenuPeriodHandler(IFoodserviceRepository repository, IMenuCache cache, ITenantContext tenant) : ICommandHandler<DeleteMenuPeriodCommand>
{
    public async Task<Result> Handle(DeleteMenuPeriodCommand r, CancellationToken cancellationToken)
    {
        var period = await repository.GetPeriodAsync(r.Id, cancellationToken);
        if (period is null)
        {
            return FoodserviceErrors.NotFound;
        }

        repository.Remove(period);
        await repository.SaveChangesAsync(cancellationToken);
        cache.Invalidate(tenant.RequireTenantId());
        return Result.Success();
    }
}

// ============================================================
// Áreas de entrega (F5-BE-05)
// ============================================================

public sealed record ListDeliveryAreasQuery : IQuery<IReadOnlyList<DeliveryAreaDto>>;

internal sealed class ListDeliveryAreasHandler(IFoodserviceRepository repository) : IQueryHandler<ListDeliveryAreasQuery, IReadOnlyList<DeliveryAreaDto>>
{
    public async Task<Result<IReadOnlyList<DeliveryAreaDto>>> Handle(ListDeliveryAreasQuery request, CancellationToken cancellationToken)
    {
        IReadOnlyList<DeliveryAreaDto> list = (await repository.ListAreasAsync(cancellationToken)).OrderBy(a => a.SortOrder).ThenBy(a => a.Kind).ThenBy(a => a.MinKm).ThenBy(a => a.Name).Select(FoodMapping.ToDto).ToList();
        return Result.Success(list);
    }
}

public sealed record SaveDeliveryAreaCommand(
    Guid? Id,
    string Name,
    string Kind,
    decimal Fee,
    decimal? MinimumOrder,
    int EtaMinMinutes,
    int EtaMaxMinutes,
    IReadOnlyList<string>? Districts,
    decimal? MinKm,
    decimal? MaxKm,
    IReadOnlyList<GeoPointDto>? Polygon,
    bool IsActive,
    int SortOrder) : ICommand<DeliveryAreaDto>;

internal sealed class SaveDeliveryAreaHandler(IFoodserviceRepository repository, ITenantContext tenant) : ICommandHandler<SaveDeliveryAreaCommand, DeliveryAreaDto>
{
    public async Task<Result<DeliveryAreaDto>> Handle(SaveDeliveryAreaCommand r, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<DeliveryAreaKind>(r.Kind, true, out var kind))
        {
            return FoodserviceErrors.InvalidArea;
        }

        var data = new DeliveryAreaData(r.Name, kind, r.Fee, r.MinimumOrder, r.EtaMinMinutes, r.EtaMaxMinutes, r.Districts, r.MinKm, r.MaxKm,
            r.Polygon?.Select(p => new GeoPoint(p.Latitude, p.Longitude)).ToList(), r.IsActive, r.SortOrder);
        DeliveryArea area;
        if (r.Id is { } id)
        {
            var existing = await repository.GetAreaAsync(id, cancellationToken);
            if (existing is null)
            {
                return FoodserviceErrors.NotFound;
            }

            var updated = existing.Update(data);
            if (updated.IsFailure)
            {
                return updated.Error;
            }

            area = existing;
        }
        else
        {
            var created = DeliveryArea.Create(tenant.RequireTenantId(), data);
            if (created.IsFailure)
            {
                return created.Error;
            }

            area = created.Value;
            repository.Add(area);
        }

        await repository.SaveChangesAsync(cancellationToken);
        return FoodMapping.ToDto(area);
    }
}

public sealed record DeleteDeliveryAreaCommand(Guid Id) : ICommand;

internal sealed class DeleteDeliveryAreaHandler(IFoodserviceRepository repository) : ICommandHandler<DeleteDeliveryAreaCommand>
{
    public async Task<Result> Handle(DeleteDeliveryAreaCommand r, CancellationToken cancellationToken)
    {
        var area = await repository.GetAreaAsync(r.Id, cancellationToken);
        if (area is null)
        {
            return FoodserviceErrors.NotFound;
        }

        repository.Remove(area);
        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

/// <summary>Taxa e tempo do endereço — sempre calculados aqui, a partir das áreas cadastradas (CA-FOOD-06).</summary>
public sealed class DeliveryQuoter(IFoodserviceRepository repository, IGeocoder geocoder)
{
    public async Task<DeliveryQuoteDto> QuoteAsync(FoodserviceSettings settings, FoodAddress address, CancellationToken cancellationToken)
    {
        var origin = settings.OriginLatitude is { } lat && settings.OriginLongitude is { } lng ? new GeoPoint(lat, lng) : null;
        var areas = await repository.ListAreasAsync(cancellationToken);
        GeoPoint? point = null;
        if (areas.Any(a => a.IsActive && a.Kind != DeliveryAreaKind.District) && !areas.Any(a => a.IsActive && a.MatchesDistrict(address.District)))
        {
            point = await geocoder.GeocodeAsync(address, origin, cancellationToken);
        }

        var match = DeliveryAreaMatcher.Match(areas, address.District, point, origin);
        return match is null
            ? new DeliveryQuoteDto(false, null, 0m, null, 0, 0, match?.DistanceKm)
            : new DeliveryQuoteDto(true, match.Area.Name, match.Area.Fee, match.Area.MinimumOrder, match.Area.EtaMinMinutes, match.Area.EtaMaxMinutes, match.DistanceKm);
    }
}

// ============================================================
// Entregadores (F5-BE-08)
// ============================================================

public sealed record ListCouriersQuery : IQuery<IReadOnlyList<CourierDto>>;

internal sealed class ListCouriersHandler(IFoodserviceRepository repository) : IQueryHandler<ListCouriersQuery, IReadOnlyList<CourierDto>>
{
    public async Task<Result<IReadOnlyList<CourierDto>>> Handle(ListCouriersQuery request, CancellationToken cancellationToken)
    {
        IReadOnlyList<CourierDto> list = (await repository.ListCouriersAsync(cancellationToken)).OrderByDescending(c => c.IsActive).ThenBy(c => c.Name).Select(FoodMapping.ToDto).ToList();
        return Result.Success(list);
    }
}

public sealed record SaveCourierCommand(Guid? Id, string Name, string Phone, string? Vehicle, Guid? UserId, bool IsActive) : ICommand<CourierDto>;

internal sealed class SaveCourierHandler(IFoodserviceRepository repository, ITenantContext tenant) : ICommandHandler<SaveCourierCommand, CourierDto>
{
    public async Task<Result<CourierDto>> Handle(SaveCourierCommand r, CancellationToken cancellationToken)
    {
        Courier courier;
        if (r.Id is { } id)
        {
            var existing = await repository.GetCourierAsync(id, cancellationToken);
            if (existing is null)
            {
                return FoodserviceErrors.CourierNotFound;
            }

            var updated = existing.Update(r.Name, r.Phone, r.Vehicle, r.UserId, r.IsActive);
            if (updated.IsFailure)
            {
                return updated.Error;
            }

            courier = existing;
        }
        else
        {
            var created = Courier.Create(tenant.RequireTenantId(), r.Name, r.Phone, r.Vehicle, r.UserId, r.IsActive);
            if (created.IsFailure)
            {
                return created.Error;
            }

            courier = created.Value;
            repository.Add(courier);
        }

        await repository.SaveChangesAsync(cancellationToken);
        return FoodMapping.ToDto(courier);
    }
}

public sealed record GetCourierSettlementPreviewQuery(Guid CourierId) : IQuery<CourierSettlementPreviewDto>;

internal sealed class GetCourierSettlementPreviewHandler(IFoodserviceRepository repository, SettingsProvider settings, IClock clock)
    : IQueryHandler<GetCourierSettlementPreviewQuery, CourierSettlementPreviewDto>
{
    public async Task<Result<CourierSettlementPreviewDto>> Handle(GetCourierSettlementPreviewQuery r, CancellationToken cancellationToken)
    {
        var courier = await repository.GetCourierAsync(r.CourierId, cancellationToken);
        if (courier is null)
        {
            return FoodserviceErrors.CourierNotFound;
        }

        var alert = (await settings.GetAsync(cancellationToken)).UnacceptedAlertMinutes;
        var pending = (await repository.ListCourierOrdersAsync(courier.Id, cancellationToken))
            .Where(o => o.Status == FoodOrderStatus.Completed && o.SettlementId is null).OrderBy(o => o.CompletedAt).ToList();
        var fees = pending.Sum(o => o.DeliveryFee);
        var cash = pending.Where(o => o.PaymentMethod == FoodPaymentMethod.CashOnDelivery).Sum(o => o.Total);
        return new CourierSettlementPreviewDto(courier.Id, courier.Name, pending.Count, fees, cash, cash - fees, pending.Select(o => FoodMapping.ToDto(o, clock.UtcNow, alert)).ToList());
    }
}

public sealed record SettleCourierCommand(Guid CourierId, string? Notes) : ICommand<CourierSettlementDto>;

internal sealed class SettleCourierHandler(IFoodserviceRepository repository, ITenantContext tenant, IClock clock) : ICommandHandler<SettleCourierCommand, CourierSettlementDto>
{
    public async Task<Result<CourierSettlementDto>> Handle(SettleCourierCommand r, CancellationToken cancellationToken)
    {
        var courier = await repository.GetCourierAsync(r.CourierId, cancellationToken);
        if (courier is null)
        {
            return FoodserviceErrors.CourierNotFound;
        }

        var pending = (await repository.ListCourierOrdersAsync(courier.Id, cancellationToken)).Where(o => o.Status == FoodOrderStatus.Completed && o.SettlementId is null).ToList();
        var created = CourierSettlement.Create(tenant.RequireTenantId(), courier, pending, r.Notes, clock.UtcNow);
        if (created.IsFailure)
        {
            return created.Error;
        }

        repository.Add(created.Value);
        await repository.SaveChangesAsync(cancellationToken);
        return FoodMapping.ToDto(created.Value);
    }
}

public sealed record ListCourierSettlementsQuery(Guid? CourierId) : IQuery<IReadOnlyList<CourierSettlementDto>>;

internal sealed class ListCourierSettlementsHandler(IFoodserviceRepository repository) : IQueryHandler<ListCourierSettlementsQuery, IReadOnlyList<CourierSettlementDto>>
{
    public async Task<Result<IReadOnlyList<CourierSettlementDto>>> Handle(ListCourierSettlementsQuery r, CancellationToken cancellationToken)
    {
        IReadOnlyList<CourierSettlementDto> list = (await repository.ListSettlementsAsync(r.CourierId, cancellationToken)).OrderByDescending(s => s.SettledAt).Take(100).Select(FoodMapping.ToDto).ToList();
        return Result.Success(list);
    }
}

// ============================================================
// Cardápio público (F5-BE-02)
// ============================================================

public sealed record GetPublicMenuQuery : IQuery<PublicMenuDto>;

/// <summary>Cardápio do canal "menu" filtrado pelos períodos (cardápio por horário) e com o estado da loja.</summary>
public sealed class MenuReader(ITenantContext tenant, ICatalogMenu catalogMenu, IMenuCache cache, IFoodserviceRepository repository)
{
    public async Task<(CatalogMenu Menu, IReadOnlyList<MenuPeriod> Periods)> LoadAsync(CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequireTenantId();
        var menu = await cache.GetAsync(tenantId, () => catalogMenu.GetMenuAsync(SalesChannels.Menu, cancellationToken), cancellationToken);
        return (menu, await repository.ListPeriodsAsync(cancellationToken));
    }

    public static bool Visible(MenuItemSnapshot item, IReadOnlyList<MenuPeriod> periods, DateTime local) =>
        MenuPeriod.CategoryVisible(item.CategoryId, periods, local);
}

internal sealed class GetPublicMenuHandler(ITenantContext tenant, IModuleAccess modules, SettingsProvider settingsProvider, MenuReader reader, IPaymentsStorefrontService payments, IClock clock) : IQueryHandler<GetPublicMenuQuery, PublicMenuDto>
{
    public async Task<Result<PublicMenuDto>> Handle(GetPublicMenuQuery request, CancellationToken cancellationToken)
    {
        // Sem o módulo não há cardápio: a loja de varejo não mostra o atalho "Cardápio" no topo.
        if (!tenant.HasTenant || !await modules.IsEnabledAsync(FoodserviceModuleInfo.Code, cancellationToken))
        {
            return FoodserviceErrors.NotFound;
        }

        var settings = await settingsProvider.GetAsync(cancellationToken);
        var (menu, periods) = await reader.LoadAsync(cancellationToken);
        var now = clock.UtcNow;
        var local = FoodserviceSettings.ToLocal(now);
        var isOpen = settings.IsOpenAt(now);

        var categories = menu.Categories
            .Select(c => new PublicMenuCategoryDto(c.Id, c.Name, c.Slug, menu.Items
                .Where(i => i.CategoryId == c.Id && MenuReader.Visible(i, periods, local))
                .Select(ToDto).ToList()))
            .Where(c => c.Items.Count > 0)
            .ToList();
        var loose = menu.Items.Where(i => i.CategoryId is null || menu.Categories.All(c => c.Id != i.CategoryId)).Select(ToDto).ToList();
        if (loose.Count > 0)
        {
            categories.Add(new PublicMenuCategoryDto(Guid.Empty, "Outros", "outros", loose));
        }

        return new PublicMenuDto(
            isOpen,
            settings.StorePaused,
            settings.PauseMessage,
            settings.DeliveryEnabled && !settings.DeliveryPaused,
            settings.PickupEnabled,
            settings.PrepTimeMinMinutes,
            settings.PrepTimeMaxMinutes,
            settings.MinimumOrder,
            settings.AllowScheduling,
            settings.MaxScheduleDays,
            FoodMapping.PaymentMethods(settings, (await payments.GetOptionsAsync(cancellationToken)).Pix),
            settings.Hours.Select(FoodMapping.ToDto).ToList(),
            categories);
    }

    private static PublicMenuItemDto ToDto(MenuItemSnapshot i) => new(
        i.Id, i.Slug, i.Name, i.Description, i.Price, i.CompareAtPrice, i.PromotionName, i.Thumb, i.Medium, i.Available, i.Tags,
        i.Variants.Select(v => new PublicMenuVariantDto(v.Id, v.Label, v.Price, v.Available)).ToList(),
        i.ModifierGroups.Select(g => new PublicMenuGroupDto(g.Id, g.Name, g.Min, g.Max, g.AllowRepeat, g.Pricing, g.Kind,
            g.Options.Select(o => new PublicMenuOptionDto(o.Id, o.Name, o.Price, o.Available, o.VariantPrices)).ToList(), g.VariantLimits)).ToList());
}

public sealed record QuoteDeliveryFeeQuery(MenuAddressRequest Address) : IQuery<DeliveryQuoteDto>;

internal sealed class QuoteDeliveryFeeHandler(ITenantContext tenant, SettingsProvider settingsProvider, DeliveryQuoter quoter) : IQueryHandler<QuoteDeliveryFeeQuery, DeliveryQuoteDto>
{
    public async Task<Result<DeliveryQuoteDto>> Handle(QuoteDeliveryFeeQuery r, CancellationToken cancellationToken)
    {
        if (!tenant.HasTenant)
        {
            return FoodserviceErrors.NotFound;
        }

        if (MenuOrderCalculator.ToAddress(r.Address) is not { } address)
        {
            return FoodserviceErrors.AddressRequired;
        }

        return await quoter.QuoteAsync(await settingsProvider.GetAsync(cancellationToken), address, cancellationToken);
    }
}

// ============================================================
// Pedido do cardápio (F5-BE-03/04/06): cálculo sempre no servidor
// ============================================================

public sealed record MenuOrderCalculation(MenuOrderPreviewDto Preview, FoodAddress? Address);

public sealed class MenuOrderCalculator(
    ITenantContext tenant,
    MenuReader reader,
    ICatalogQueries catalog,
    IPricingService pricing,
    ISalesStorefrontService sales,
    DeliveryQuoter quoter,
    IClock clock)
{
    public static FoodAddress? ToAddress(MenuAddressRequest? a)
    {
        if (a is null)
        {
            return null;
        }

        var cep = new string((a.PostalCode ?? string.Empty).Where(char.IsDigit).ToArray());
        if (cep.Length != 8 || string.IsNullOrWhiteSpace(a.Street) || string.IsNullOrWhiteSpace(a.Number) || string.IsNullOrWhiteSpace(a.District))
        {
            return null;
        }

        static string Cut(string? v, int max) => (v ?? string.Empty).Trim() is var t && t.Length > max ? t[..max] : (v ?? string.Empty).Trim();
        static string? CutOrNull(string? v, int max) => string.IsNullOrWhiteSpace(v) ? null : Cut(v, max);
        return new FoodAddress(cep, Cut(a.Street, 150), Cut(a.Number, 20), CutOrNull(a.Complement, 80), Cut(a.District, 80), Cut(a.City, 80), Cut(a.State, 2).ToUpperInvariant(), CutOrNull(a.Reference, 150));
    }

    public async Task<Result<MenuOrderCalculation>> CalculateAsync(
        FoodserviceSettings settings,
        FoodOrderType type,
        IReadOnlyList<MenuOrderLineRequest> lines,
        MenuAddressRequest? addressRequest,
        string? couponCode,
        DateTimeOffset? scheduledFor,
        CancellationToken cancellationToken)
    {
        if (lines.Count == 0 || lines.Count > 60 || lines.Any(l => l.Quantity <= 0 || l.Quantity > 99))
        {
            return FoodserviceErrors.Empty;
        }

        // Só itens do cardápio digital, disponíveis e do período em vigor (no horário do pedido ou do agendamento).
        var (menu, periods) = await reader.LoadAsync(cancellationToken);
        var local = FoodserviceSettings.ToLocal(scheduledFor ?? clock.UtcNow);
        foreach (var line in lines)
        {
            var item = menu.Items.FirstOrDefault(i => i.Id == line.ItemId);
            var variantOk = line.VariantId is null ? item?.Variants.Count == 0 : item?.Variants.Any(v => v.Id == line.VariantId && v.Available) == true;
            if (item is null || !item.Available || !variantOk || !MenuReader.Visible(item, periods, local))
            {
                return FoodserviceErrors.ItemUnavailable;
            }
        }

        var snapshots = (await catalog.GetForSaleAsync(lines.Select(l => (l.ItemId, l.VariantId)), cancellationToken))
            .DistinctBy(s => (s.ItemId, s.VariantId)).ToDictionary(s => (s.ItemId, s.VariantId));
        if (lines.Any(l => !snapshots.ContainsKey((l.ItemId, l.VariantId))))
        {
            return FoodserviceErrors.ItemUnavailable;
        }

        var quote = await pricing.QuoteAsync(
            new PriceRequest(lines.Select(l => new PriceRequestLine(l.ItemId, l.VariantId, l.Quantity)).ToList(), SalesChannels.Menu, tenant.EstablishmentId, null, null, clock.UtcNow),
            cancellationToken);

        var previewLines = new List<MenuOrderPreviewLineDto>();
        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];
            var snap = snapshots[(line.ItemId, line.VariantId)];
            var q = index < quote.Lines.Count && quote.Lines[index].ItemId == line.ItemId && quote.Lines[index].VariantId == line.VariantId ? quote.Lines[index] : null;

            // RN-FOOD-01 / CA-FOOD-01 / CA-FOOD-02: complementos e sabores validados e precificados com o preço do tamanho.
            var choices = (line.Modifiers ?? []).Select(m => new ModifierChoice(m.GroupId, m.OptionId, m.Quantity)).ToList();
            var modifiers = await catalog.PriceModifiersAsync(line.ItemId, line.VariantId, choices, cancellationToken);
            if (modifiers.IsFailure)
            {
                return Error.Validation("foodservice.item_options_invalid", $"Revise as opções de \"{snap.Name}\": {modifiers.Error.Message}");
            }

            var unit = (q?.UnitPrice ?? snap.Price) + modifiers.Value.Extra;
            var discount = q?.Discount ?? 0m;
            var notes = string.IsNullOrWhiteSpace(line.Notes) ? null : line.Notes.Trim()[..Math.Min(line.Notes.Trim().Length, 140)];
            previewLines.Add(new MenuOrderPreviewLineDto(line.ItemId, line.VariantId, q?.Name ?? snap.Name, line.Quantity, unit, discount,
                decimal.Round((unit * line.Quantity) - discount, 2, MidpointRounding.AwayFromZero), modifiers.Value.Choices.Count > 0 ? modifiers.Value.Describe() : null, notes));
        }

        var itemsTotal = previewLines.Sum(l => l.Total);

        string? appliedCoupon = null;
        string? couponError = null;
        var discountTotal = 0m;
        var freeDelivery = false;
        if (!string.IsNullOrWhiteSpace(couponCode))
        {
            var coupon = await sales.EvaluateCouponAsync(couponCode.Trim(), itemsTotal, null, SalesChannels.Menu, cancellationToken);
            if (coupon.IsSuccess)
            {
                appliedCoupon = coupon.Value.Code;
                discountTotal = Math.Min(coupon.Value.Discount, itemsTotal);
                freeDelivery = coupon.Value.FreeShipping;
            }
            else
            {
                couponError = coupon.Error.Message;
            }
        }

        FoodAddress? address = null;
        DeliveryQuoteDto? delivery = null;
        var fee = 0m;
        var etaMin = settings.PrepTimeMinMinutes;
        var etaMax = settings.PrepTimeMaxMinutes;
        var minimum = settings.MinimumOrder;
        if (type == FoodOrderType.Delivery && addressRequest is not null)
        {
            address = ToAddress(addressRequest);
            if (address is null)
            {
                return FoodserviceErrors.AddressRequired;
            }

            delivery = await quoter.QuoteAsync(settings, address, cancellationToken);
            if (delivery.Deliverable)
            {
                fee = freeDelivery ? 0m : delivery.Fee;
                etaMin += delivery.EtaMinMinutes;
                etaMax += delivery.EtaMaxMinutes;
                minimum = Math.Max(minimum, delivery.MinimumOrder ?? 0m);
            }
        }

        var total = Math.Max(0m, itemsTotal - discountTotal) + fee;
        var preview = new MenuOrderPreviewDto(previewLines, itemsTotal, appliedCoupon, discountTotal, couponError, fee, delivery, minimum, itemsTotal < minimum, etaMin, etaMax, total);
        return new MenuOrderCalculation(preview, address);
    }
}

public sealed record PreviewMenuOrderQuery(string Type, IReadOnlyList<MenuOrderLineRequest> Lines, MenuAddressRequest? Address, string? CouponCode, DateTimeOffset? ScheduledFor) : IQuery<MenuOrderPreviewDto>;

internal sealed class PreviewMenuOrderHandler(ITenantContext tenant, SettingsProvider settingsProvider, MenuOrderCalculator calculator) : IQueryHandler<PreviewMenuOrderQuery, MenuOrderPreviewDto>
{
    public async Task<Result<MenuOrderPreviewDto>> Handle(PreviewMenuOrderQuery r, CancellationToken cancellationToken)
    {
        if (!tenant.HasTenant)
        {
            return FoodserviceErrors.NotFound;
        }

        var type = string.Equals(r.Type, nameof(FoodOrderType.Pickup), StringComparison.OrdinalIgnoreCase) ? FoodOrderType.Pickup : FoodOrderType.Delivery;
        var calculated = await calculator.CalculateAsync(await settingsProvider.GetAsync(cancellationToken), type, r.Lines ?? [], r.Address, r.CouponCode, r.ScheduledFor, cancellationToken);
        return calculated.IsFailure ? calculated.Error : calculated.Value.Preview;
    }
}

public sealed record PlaceMenuOrderCommand(
    string Type,
    IReadOnlyList<MenuOrderLineRequest> Lines,
    MenuCustomerRequest Customer,
    MenuAddressRequest? Address,
    string PaymentMethod,
    decimal? ChangeFor,
    string? CouponCode,
    string? Notes,
    DateTimeOffset? ScheduledFor,
    string? IdempotencyKey) : ICommand<MenuOrderPlacedDto>;

internal sealed class PlaceMenuOrderHandler(
    ITenantContext tenant,
    SettingsProvider settingsProvider,
    MenuOrderCalculator calculator,
    ISalesStorefrontService sales,
    IPaymentsStorefrontService payments,
    IFoodserviceRepository repository,
    FoodOrderEvents events,
    FoodOrderWorkflow workflow,
    IClock clock) : ICommandHandler<PlaceMenuOrderCommand, MenuOrderPlacedDto>
{
    public async Task<Result<MenuOrderPlacedDto>> Handle(PlaceMenuOrderCommand r, CancellationToken cancellationToken)
    {
        if (!tenant.HasTenant)
        {
            return FoodserviceErrors.NotFound;
        }

        var key = string.IsNullOrWhiteSpace(r.IdempotencyKey) ? null : r.IdempotencyKey.Trim()[..Math.Min(r.IdempotencyKey.Trim().Length, 80)];
        if (key is not null && await repository.GetOrderByClientKeyAsync(key, cancellationToken) is { } existing)
        {
            return Placed(existing);
        }

        var settings = await settingsProvider.GetAsync(cancellationToken);
        var now = clock.UtcNow;
        var type = string.Equals(r.Type, nameof(FoodOrderType.Pickup), StringComparison.OrdinalIgnoreCase) ? FoodOrderType.Pickup : FoodOrderType.Delivery;
        if (!Enum.TryParse<FoodPaymentMethod>(r.PaymentMethod, true, out var payment) || !FoodMapping.PaymentMethods(settings, (await payments.GetOptionsAsync(cancellationToken)).Pix).Contains(payment.ToString()))
        {
            return FoodserviceErrors.PaymentUnavailable;
        }

        var phone = new string((r.Customer?.Phone ?? string.Empty).Where(char.IsDigit).ToArray());
        if (string.IsNullOrWhiteSpace(r.Customer?.Name) || phone.Length is < 10 or > 13)
        {
            return FoodserviceErrors.CustomerRequired;
        }

        // RN-PAY-20: o Pix online exige e-mail do pagador.
        if (payment == FoodPaymentMethod.OnlinePix && !System.Net.Mail.MailAddress.TryCreate(r.Customer.Email?.Trim(), out _))
        {
            return FoodserviceErrors.EmailRequired;
        }

        // RN-FOOD-02: fora do horário só pedido agendado (se a loja aceita).
        if (settings.StorePaused)
        {
            return FoodserviceErrors.StorePaused;
        }

        if (r.ScheduledFor is { } scheduled)
        {
            if (!settings.AllowScheduling)
            {
                return FoodserviceErrors.SchedulingUnavailable;
            }

            if (scheduled < now.AddMinutes(settings.PrepTimeMinMinutes) || scheduled > now.AddDays(settings.MaxScheduleDays + 1) || !settings.ScheduleCovers(scheduled))
            {
                return FoodserviceErrors.InvalidSchedule;
            }
        }
        else if (!settings.IsOpenAt(now))
        {
            return FoodserviceErrors.StoreClosed;
        }

        if (type == FoodOrderType.Delivery && (!settings.DeliveryEnabled || settings.DeliveryPaused))
        {
            return FoodserviceErrors.DeliveryUnavailable;
        }

        if (type == FoodOrderType.Pickup && !settings.PickupEnabled)
        {
            return FoodserviceErrors.PickupUnavailable;
        }

        if (type == FoodOrderType.Delivery && r.Address is null)
        {
            return FoodserviceErrors.AddressRequired;
        }

        var calculated = await calculator.CalculateAsync(settings, type, r.Lines ?? [], r.Address, r.CouponCode, r.ScheduledFor, cancellationToken);
        if (calculated.IsFailure)
        {
            return calculated.Error;
        }

        var preview = calculated.Value.Preview;
        if (type == FoodOrderType.Delivery && preview.Delivery is not { Deliverable: true })
        {
            return FoodserviceErrors.OutOfArea;
        }

        if (preview.BelowMinimum)
        {
            return FoodserviceErrors.BelowMinimum(preview.MinimumOrder);
        }

        if (preview.CouponError is not null)
        {
            return Error.Validation("foodservice.coupon_invalid", preview.CouponError);
        }

        var address = calculated.Value.Address;
        var paymentNote = payment switch
        {
            FoodPaymentMethod.CashOnDelivery => r.ChangeFor is { } c ? $"Dinheiro na entrega — troco para {c.ToString("C", CultureInfo.GetCultureInfo("pt-BR"))}" : "Dinheiro na entrega — sem troco",
            FoodPaymentMethod.CardOnDelivery => "Cartão na entrega (maquininha)",
            FoodPaymentMethod.PixOnDelivery => "Pix na entrega",
            _ => "Pix online",
        };
        var notes = string.Join(" · ", new[] { "Cardápio digital", paymentNote, string.IsNullOrWhiteSpace(r.Notes) ? null : r.Notes.Trim() }.Where(x => x is not null));

        // Vendas recalcula itens, complementos e cupom com as mesmas regras; a taxa de entrega é a da área calculada aqui.
        var order = await sales.CreateOrderAsync(new CreateOrderFromStorefrontRequest(
            SalesChannels.Menu,
            null,
            r.Customer!.Name.Trim(),
            phone,
            string.IsNullOrWhiteSpace(r.Customer.Email) ? null : r.Customer.Email.Trim(),
            (r.Lines ?? []).Select(l => new StorefrontOrderLineDraft(l.ItemId, l.VariantId, l.Quantity, l.Notes, (l.Modifiers ?? []).Select(m => new StorefrontModifierChoice(m.GroupId, m.OptionId, m.Quantity)).ToList())).ToList(),
            preview.DeliveryFee,
            preview.Delivery?.AreaName is { } area ? $"Entrega · {area}" : null,
            address?.PostalCode,
            address?.Street,
            address?.Number,
            address?.Complement,
            address?.District,
            address?.City,
            address?.State,
            preview.CouponCode,
            notes[..Math.Min(notes.Length, 500)],
            type == FoodOrderType.Pickup ? "pickup" : "delivery",
            r.ScheduledFor), cancellationToken);
        if (order.IsFailure)
        {
            return order.Error;
        }

        if (payment == FoodPaymentMethod.CashOnDelivery && r.ChangeFor is { } change && change <= order.Value.Total)
        {
            await sales.CancelOrderAsync(order.Value.OrderId, "Troco inválido no cardápio digital", cancellationToken);
            return FoodserviceErrors.InvalidChange;
        }

        var lines = preview.Lines.Select(l => new FoodOrderLine(l.Name, l.Quantity, l.Options, l.Notes, l.Total)).ToList();
        var food = FoodOrder.Place(
            tenant.RequireTenantId(), order.Value.OrderId, order.Value.Number, type, payment, r.ChangeFor, r.Customer.Name, phone, address,
            preview.Delivery?.AreaName, lines, preview.ItemsTotal, preview.DeliveryFee, preview.Discount, order.Value.Total,
            r.Notes, r.ScheduledFor, preview.EtaMinMinutes, preview.EtaMaxMinutes, now);
        food.SetClientKey(key);

        if (payment == FoodPaymentMethod.OnlinePix)
        {
            var pix = await payments.CreatePixChargeAsync(new CreateStorefrontPixChargeRequest(order.Value.OrderId, order.Value.Total, r.Customer.Name.Trim(), null, r.Customer.Email!.Trim()), cancellationToken);
            if (pix.IsFailure)
            {
                await sales.CancelOrderAsync(order.Value.OrderId, "Falha ao gerar o Pix do cardápio digital", cancellationToken);
                return pix.Error;
            }

            food.AttachPix(pix.Value.ChargeId, pix.Value.PixCode);
        }

        repository.Add(food);
        await repository.SaveChangesAsync(cancellationToken);
        if (food.Status == FoodOrderStatus.New)
        {
            await events.EnteredNewAsync(food, settings, cancellationToken);
            if (settings.AcceptanceMode == AcceptanceMode.Automatic)
            {
                await workflow.ApplyAsync(food, FoodOrderAction.Accept, null, null, settings, cancellationToken);
            }
        }

        return Placed(food);
    }

    private static MenuOrderPlacedDto Placed(FoodOrder o) => new(o.Token, o.Number, o.Status.ToString(), o.Total, o.PaymentMethod.ToString(), o.Status == FoodOrderStatus.AwaitingPayment ? o.PixCode : null);
}

public sealed record GetPublicOrderQuery(string Token) : IQuery<PublicOrderTrackingDto>;

internal sealed class GetPublicOrderHandler(ITenantContext tenant, IFoodserviceRepository repository) : IQueryHandler<GetPublicOrderQuery, PublicOrderTrackingDto>
{
    public async Task<Result<PublicOrderTrackingDto>> Handle(GetPublicOrderQuery r, CancellationToken cancellationToken)
    {
        if (!tenant.HasTenant || string.IsNullOrWhiteSpace(r.Token) || r.Token.Length != 32)
        {
            return FoodserviceErrors.OrderNotFound;
        }

        var o = await repository.GetOrderByTokenAsync(r.Token.ToLowerInvariant(), cancellationToken);
        if (o is null)
        {
            return FoodserviceErrors.OrderNotFound;
        }

        // Previsão: a partir do aceite (ou do horário agendado), com o tempo calculado no pedido.
        DateTimeOffset? from = null;
        DateTimeOffset? to = null;
        if (o.Status is not (FoodOrderStatus.Completed or FoodOrderStatus.Canceled or FoodOrderStatus.Rejected or FoodOrderStatus.AwaitingPayment))
        {
            var start = o.ScheduledFor is { } s ? s.AddMinutes(-o.EtaMinMinutes) : o.AcceptedAt ?? o.ReceivedAt ?? o.PlacedAt;
            from = start.AddMinutes(o.EtaMinMinutes);
            to = start.AddMinutes(o.EtaMaxMinutes);
        }

        return new PublicOrderTrackingDto(
            o.Number, o.Type.ToString(), o.Status.ToString(), o.PaymentMethod.ToString(), o.Paid, o.ChangeFor,
            o.Status == FoodOrderStatus.AwaitingPayment ? o.PixCode : null,
            o.Lines.Select(l => new FoodOrderLineDto(l.Name, l.Quantity, l.Options, l.Notes, l.Total)).ToList(),
            o.ItemsTotal, o.DeliveryFee, o.Discount, o.Total, o.PlacedAt, o.ScheduledFor, from, to,
            o.Status == FoodOrderStatus.OutForDelivery ? o.CourierName : null, o.CancelReason,
            o.History.Select(h => new FoodOrderStatusChangeDto(h.Status.ToString(), h.At, h.Status is FoodOrderStatus.Rejected or FoodOrderStatus.Canceled ? h.Note : null)).ToList());
    }
}

// ============================================================
// Painel de pedidos (F5-BE-07) e tempo real
// ============================================================

/// <summary>Avisos do painel: tempo real (hub "orders") e índice de pedidos aguardando aceite.</summary>
public sealed class FoodOrderEvents(IRealtimeNotifier realtime, IFoodserviceRepository repository, IClock clock)
{
    public async Task EnteredNewAsync(FoodOrder order, FoodserviceSettings settings, CancellationToken cancellationToken)
    {
        await repository.AddPendingAcceptanceAsync(new PendingAcceptance(order.Id, order.TenantId, (order.ReceivedAt ?? clock.UtcNow).AddMinutes(settings.UnacceptedAlertMinutes)), cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        await SafeSendAsync(order, FoodserviceRealtime.OrderNew, settings, cancellationToken);
    }

    public Task UpdatedAsync(FoodOrder order, FoodserviceSettings settings, CancellationToken cancellationToken) =>
        SafeSendAsync(order, FoodserviceRealtime.OrderUpdated, settings, cancellationToken);

    public Task UnacceptedAsync(FoodOrder order, FoodserviceSettings settings, CancellationToken cancellationToken) =>
        SafeSendAsync(order, FoodserviceRealtime.OrderUnaccepted, settings, cancellationToken);

    private async Task SafeSendAsync(FoodOrder order, string method, FoodserviceSettings settings, CancellationToken cancellationToken)
    {
        try
        {
            await realtime.SendToTenantAsync(order.TenantId, FoodserviceRealtime.Channel, method, FoodMapping.ToDto(order, clock.UtcNow, settings.UnacceptedAlertMinutes), cancellationToken);
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Tempo real é melhor esforço: o painel também atualiza por consulta periódica.
        }
    }
}

public sealed record ListFoodOrdersQuery(string? Scope, DateOnly? Date) : IQuery<IReadOnlyList<FoodOrderDto>>;

internal sealed class ListFoodOrdersHandler(IFoodserviceRepository repository, SettingsProvider settings, IClock clock) : IQueryHandler<ListFoodOrdersQuery, IReadOnlyList<FoodOrderDto>>
{
    private static readonly FoodOrderStatus[] Active = [FoodOrderStatus.New, FoodOrderStatus.Preparing, FoodOrderStatus.Ready, FoodOrderStatus.OutForDelivery];

    public async Task<Result<IReadOnlyList<FoodOrderDto>>> Handle(ListFoodOrdersQuery r, CancellationToken cancellationToken)
    {
        var alert = (await settings.GetAsync(cancellationToken)).UnacceptedAlertMinutes;
        var now = clock.UtcNow;
        IReadOnlyList<FoodOrder> orders;
        if (string.Equals(r.Scope, "day", StringComparison.OrdinalIgnoreCase) || r.Date is not null)
        {
            // Dia no fuso da loja, convertido para UTC (datas no banco sempre em UTC).
            var day = r.Date ?? DateOnly.FromDateTime(FoodserviceSettings.ToLocal(now));
            var zone = TimeZoneInfo.FindSystemTimeZoneById(FoodserviceSettings.TimeZoneId);
            var start = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), zone.GetUtcOffset(day.ToDateTime(TimeOnly.MinValue))).ToUniversalTime();
            orders = await repository.ListOrdersAsync(null, start, start.AddDays(1), cancellationToken);
        }
        else
        {
            // Painel: pedidos em andamento + concluídos/recusados das últimas 12 horas.
            var open = await repository.ListOrdersAsync(Active, null, null, cancellationToken);
            var recent = await repository.ListOrdersAsync([FoodOrderStatus.Completed, FoodOrderStatus.Rejected, FoodOrderStatus.Canceled], now.AddHours(-12), null, cancellationToken);
            orders = open.Concat(recent).ToList();
        }

        IReadOnlyList<FoodOrderDto> list = orders.Where(o => o.Status != FoodOrderStatus.AwaitingPayment || string.Equals(r.Scope, "day", StringComparison.OrdinalIgnoreCase))
            .OrderBy(o => o.ReceivedAt ?? o.PlacedAt).Select(o => FoodMapping.ToDto(o, now, alert)).ToList();
        return Result.Success(list);
    }
}

public sealed record GetFoodOrderQuery(Guid Id) : IQuery<FoodOrderDto>;

internal sealed class GetFoodOrderHandler(IFoodserviceRepository repository, SettingsProvider settings, IClock clock) : IQueryHandler<GetFoodOrderQuery, FoodOrderDto>
{
    public async Task<Result<FoodOrderDto>> Handle(GetFoodOrderQuery r, CancellationToken cancellationToken)
    {
        var order = await repository.GetOrderAsync(r.Id, cancellationToken);
        return order is null ? FoodserviceErrors.OrderNotFound : FoodMapping.ToDto(order, clock.UtcNow, (await settings.GetAsync(cancellationToken)).UnacceptedAlertMinutes);
    }
}

public enum FoodOrderAction
{
    Accept,
    Reject,
    Ready,
    AssignCourier,
    Dispatch,
    Complete,
    Cancel,
}

public sealed record ChangeFoodOrderCommand(Guid Id, FoodOrderAction Action, string? Reason = null, Guid? CourierId = null, Guid? OnlyCourierId = null) : ICommand<FoodOrderDto>;

/// <summary>Ações do painel e do app do entregador. Cada passo também avança o pedido de Vendas.</summary>
internal sealed class ChangeFoodOrderHandler(
    IFoodserviceRepository repository,
    SettingsProvider settingsProvider,
    FoodOrderWorkflow workflow,
    IClock clock) : ICommandHandler<ChangeFoodOrderCommand, FoodOrderDto>
{
    public async Task<Result<FoodOrderDto>> Handle(ChangeFoodOrderCommand r, CancellationToken cancellationToken)
    {
        var order = await repository.GetOrderAsync(r.Id, cancellationToken);
        if (order is null || (r.OnlyCourierId is { } own && order.CourierId != own))
        {
            return FoodserviceErrors.OrderNotFound;
        }

        var settings = await settingsProvider.GetAsync(cancellationToken);
        var result = await workflow.ApplyAsync(order, r.Action, r.Reason, r.CourierId, settings, cancellationToken);
        return result.IsFailure ? result.Error : FoodMapping.ToDto(order, clock.UtcNow, settings.UnacceptedAlertMinutes);
    }
}

public sealed class FoodOrderWorkflow(
    IFoodserviceRepository repository,
    ISalesStorefrontService sales,
    IOrderPayments payments,
    FoodOrderEvents events,
    IClock clock)
{
    public async Task<Result> ApplyAsync(FoodOrder order, FoodOrderAction action, string? reason, Guid? courierId, FoodserviceSettings settings, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        Result result;
        switch (action)
        {
            case FoodOrderAction.Accept:
                result = order.Accept(now);
                if (result.IsSuccess)
                {
                    result = await sales.AdvanceOrderAsync(order.OrderId, "InPreparation", "Aceito no painel de pedidos", cancellationToken);
                }

                break;
            case FoodOrderAction.Ready:
                result = order.MarkReady(now);
                if (result.IsSuccess)
                {
                    result = await sales.AdvanceOrderAsync(order.OrderId, "Ready", null, cancellationToken);
                }

                break;
            case FoodOrderAction.AssignCourier:
                var courier = courierId is { } cid ? await repository.GetCourierAsync(cid, cancellationToken) : null;
                result = courier is null || !courier.IsActive ? FoodserviceErrors.CourierNotFound : order.AssignCourier(courier.Id, courier.Name);
                break;
            case FoodOrderAction.Dispatch:
                result = order.Dispatch(now);
                if (result.IsSuccess)
                {
                    result = await sales.AdvanceOrderAsync(order.OrderId, "Dispatched", order.CourierName, cancellationToken);
                }

                break;
            case FoodOrderAction.Complete:
                result = order.Complete(now);
                if (result.IsSuccess && order.PaymentMethod != FoodPaymentMethod.OnlinePix)
                {
                    // Pagamento na entrega/retirada: registra o recebimento no pedido de Vendas (idempotente pela referência).
                    var method = order.PaymentMethod switch
                    {
                        FoodPaymentMethod.CashOnDelivery => "Cash",
                        FoodPaymentMethod.PixOnDelivery => "Pix",
                        _ => "CreditCard",
                    };
                    var balance = await payments.GetBalanceAsync(order.OrderId, cancellationToken);
                    if (balance is { Balance: > 0 })
                    {
                        result = await payments.RegisterAsync(order.OrderId, method, balance.Balance, $"food:{order.Id}", cancellationToken);
                    }
                }

                if (result.IsSuccess)
                {
                    result = await sales.AdvanceOrderAsync(order.OrderId, "Completed", order.Type == FoodOrderType.Delivery ? "Entregue" : "Retirado", cancellationToken);
                }

                break;
            case FoodOrderAction.Reject:
                result = order.Reject(reason ?? string.Empty, now);
                if (result.IsSuccess)
                {
                    result = await sales.CancelOrderAsync(order.OrderId, $"Recusado no painel: {order.CancelReason}", cancellationToken);
                }

                break;
            case FoodOrderAction.Cancel:
                result = order.Cancel(reason ?? string.Empty, now);
                if (result.IsSuccess)
                {
                    result = await sales.CancelOrderAsync(order.OrderId, $"Cancelado no painel: {order.CancelReason}", cancellationToken);
                }

                break;
            default:
                result = FoodserviceErrors.InvalidTransition;
                break;
        }

        if (result.IsFailure)
        {
            return result;
        }

        if (order.Status != FoodOrderStatus.New)
        {
            await repository.RemovePendingAcceptanceAsync(order.Id, cancellationToken);
        }

        await repository.SaveChangesAsync(cancellationToken);
        await events.UpdatedAsync(order, settings, cancellationToken);
        return Result.Success();
    }
}

/// <summary>CA-FOOD-03: Pix confirmado → pedido em "Novos" (com aceite automático, já vai para o preparo).</summary>
internal sealed class FoodOrderPaymentConfirmedHandler(
    IFoodserviceRepository repository,
    SettingsProvider settingsProvider,
    FoodOrderEvents events,
    FoodOrderWorkflow workflow,
    IClock clock) : IIntegrationEventHandler<PaymentConfirmedIntegrationEvent>
{
    public async Task Handle(PaymentConfirmedIntegrationEvent e, CancellationToken cancellationToken)
    {
        var order = await repository.GetOrderBySalesOrderAsync(e.OrderId, cancellationToken);
        if (order is null || !order.MarkPaid(clock.UtcNow))
        {
            return;
        }

        await repository.SaveChangesAsync(cancellationToken);
        var settings = await settingsProvider.GetAsync(cancellationToken);
        if (order.Status != FoodOrderStatus.New)
        {
            await events.UpdatedAsync(order, settings, cancellationToken);
            return;
        }

        await events.EnteredNewAsync(order, settings, cancellationToken);
        if (settings.AcceptanceMode == AcceptanceMode.Automatic)
        {
            await workflow.ApplyAsync(order, FoodOrderAction.Accept, null, null, settings, cancellationToken);
        }
    }
}

/// <summary>RN-FOOD-03: pedido sem aceite depois de X min → alerta no painel e aviso ao dono.</summary>
public sealed record ProcessUnacceptedOrderCommand(Guid FoodOrderId) : ICommand;

internal sealed class ProcessUnacceptedOrderHandler(
    IFoodserviceRepository repository,
    SettingsProvider settingsProvider,
    FoodOrderEvents events,
    INotificationsService notifications,
    IClock clock) : ICommandHandler<ProcessUnacceptedOrderCommand>
{
    public async Task<Result> Handle(ProcessUnacceptedOrderCommand r, CancellationToken cancellationToken)
    {
        var order = await repository.GetOrderAsync(r.FoodOrderId, cancellationToken);
        await repository.RemovePendingAcceptanceAsync(r.FoodOrderId, cancellationToken);
        if (order is null || order.Status != FoodOrderStatus.New || order.AlertSentAt is not null)
        {
            await repository.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }

        var settings = await settingsProvider.GetAsync(cancellationToken);
        order.MarkAlerted(clock.UtcNow);
        await repository.SaveChangesAsync(cancellationToken);
        await events.UnacceptedAsync(order, settings, cancellationToken);

        var body = $"Pedido #{order.Number} de {order.CustomerName} ({order.Total.ToString("C", CultureInfo.GetCultureInfo("pt-BR"))}) está esperando aceite há mais de {settings.UnacceptedAlertMinutes} min no painel de pedidos.";
        if (settings.AlertPhone is { } phone)
        {
            await notifications.EnqueueAsync(new SendNotificationRequest("WhatsApp", phone, null, body, "foodservice.order", order.Id), cancellationToken);
        }

        if (settings.AlertEmail is { } email)
        {
            await notifications.EnqueueAsync(new SendNotificationRequest("Email", email, $"Pedido #{order.Number} sem aceite", body, "foodservice.order", order.Id), cancellationToken);
        }

        return Result.Success();
    }
}

// ============================================================
// App do entregador (F5-BE-08) — só as próprias entregas
// ============================================================

public sealed record ListMyDeliveriesQuery(Guid UserId) : IQuery<IReadOnlyList<FoodOrderDto>>;

internal sealed class ListMyDeliveriesHandler(IFoodserviceRepository repository, SettingsProvider settings, IClock clock) : IQueryHandler<ListMyDeliveriesQuery, IReadOnlyList<FoodOrderDto>>
{
    public async Task<Result<IReadOnlyList<FoodOrderDto>>> Handle(ListMyDeliveriesQuery r, CancellationToken cancellationToken)
    {
        var courier = await repository.GetCourierByUserAsync(r.UserId, cancellationToken);
        if (courier is null)
        {
            return FoodserviceErrors.CourierNotFound;
        }

        var alert = (await settings.GetAsync(cancellationToken)).UnacceptedAlertMinutes;
        var now = clock.UtcNow;
        IReadOnlyList<FoodOrderDto> list = (await repository.ListCourierOrdersAsync(courier.Id, cancellationToken))
            .Where(o => o.Status is FoodOrderStatus.Preparing or FoodOrderStatus.Ready or FoodOrderStatus.OutForDelivery || (o.Status == FoodOrderStatus.Completed && o.CompletedAt > now.AddHours(-12)))
            .OrderBy(o => o.Status == FoodOrderStatus.Completed).ThenBy(o => o.ReadyAt ?? o.PlacedAt)
            .Select(o => FoodMapping.ToDto(o, now, alert)).ToList();
        return Result.Success(list);
    }
}

public sealed record ResolveCourierQuery(Guid UserId) : IQuery<CourierDto>;

internal sealed class ResolveCourierHandler(IFoodserviceRepository repository) : IQueryHandler<ResolveCourierQuery, CourierDto>
{
    public async Task<Result<CourierDto>> Handle(ResolveCourierQuery r, CancellationToken cancellationToken) =>
        await repository.GetCourierByUserAsync(r.UserId, cancellationToken) is { } courier ? FoodMapping.ToDto(courier) : FoodserviceErrors.CourierNotFound;
}
