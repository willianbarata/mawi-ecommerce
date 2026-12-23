using Mawi.SharedKernel.Domain;
using Mawi.SharedKernel.Results;

namespace Mawi.Modules.Foodservice.Domain;

// ============================================================
// Configurações do cardápio digital (F5-BE-01) — uma por empresa.
// ============================================================

public enum AcceptanceMode
{
    /// <summary>Padrão (RN-FOOD-03): alguém aceita no painel de pedidos.</summary>
    Manual = 0,
    Automatic = 1,
}

/// <summary>Horário de um dia da semana. Fechamento antes da abertura = passa da meia-noite (18:00–02:00).</summary>
public sealed record OpeningHours(DayOfWeek Day, TimeOnly Opens, TimeOnly Closes)
{
    public bool Covers(DayOfWeek day, TimeOnly time)
    {
        if (Closes > Opens)
        {
            return day == Day && time >= Opens && time < Closes;
        }

        // Atravessa a meia-noite: parte do próprio dia (depois da abertura) e da madrugada seguinte.
        var next = (DayOfWeek)(((int)Day + 1) % 7);
        return (day == Day && time >= Opens) || (day == next && time < Closes);
    }
}

public sealed record FoodserviceSettingsData(
    AcceptanceMode AcceptanceMode,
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
    IReadOnlyList<OpeningHours> Hours);

public sealed class FoodserviceSettings : AggregateRoot<Guid>
{
    public const string TimeZoneId = "America/Sao_Paulo";

    private List<OpeningHours> _hours = [];

    private FoodserviceSettings()
    {
    }

    private FoodserviceSettings(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public AcceptanceMode AcceptanceMode { get; private set; }

    public int PrepTimeMinMinutes { get; private set; } = 30;

    public int PrepTimeMaxMinutes { get; private set; } = 45;

    public bool StorePaused { get; private set; }

    public bool DeliveryPaused { get; private set; }

    public string? PauseMessage { get; private set; }

    public bool DeliveryEnabled { get; private set; } = true;

    public bool PickupEnabled { get; private set; } = true;

    public decimal MinimumOrder { get; private set; }

    public bool AllowScheduling { get; private set; }

    public int MaxScheduleDays { get; private set; } = 2;

    public int UnacceptedAlertMinutes { get; private set; } = 3;

    public bool OnlinePixEnabled { get; private set; } = true;

    public bool CashOnDeliveryEnabled { get; private set; } = true;

    public bool CardOnDeliveryEnabled { get; private set; } = true;

    public bool PixOnDeliveryEnabled { get; private set; }

    /// <summary>Endereço da unidade (origem das faixas por raio).</summary>
    public double? OriginLatitude { get; private set; }

    public double? OriginLongitude { get; private set; }

    /// <summary>Quem recebe o aviso de pedido não aceito (RN-FOOD-03).</summary>
    public string? AlertPhone { get; private set; }

    public string? AlertEmail { get; private set; }

    public IReadOnlyList<OpeningHours> Hours => _hours;

    /// <summary>Configuração inicial: aceite manual, retirada e entrega, aberto todos os dias das 18h às 23h.</summary>
    public static FoodserviceSettings CreateDefault(Guid tenantId)
    {
        var settings = new FoodserviceSettings(tenantId);
        settings._hours = Enum.GetValues<DayOfWeek>().Select(d => new OpeningHours(d, new TimeOnly(18, 0), new TimeOnly(23, 0))).ToList();
        return settings;
    }

    public Result Update(FoodserviceSettingsData d)
    {
        if (d.PrepTimeMinMinutes < 1 || d.PrepTimeMaxMinutes < d.PrepTimeMinMinutes || d.PrepTimeMaxMinutes > 600)
        {
            return FoodserviceErrors.InvalidTimes;
        }

        if (d.MinimumOrder < 0 || d.MaxScheduleDays is < 0 or > 30 || d.UnacceptedAlertMinutes is < 1 or > 120)
        {
            return FoodserviceErrors.InvalidSettings;
        }

        if (!d.DeliveryEnabled && !d.PickupEnabled)
        {
            return FoodserviceErrors.NoServiceType;
        }

        if (!d.OnlinePixEnabled && !d.CashOnDeliveryEnabled && !d.CardOnDeliveryEnabled && !d.PixOnDeliveryEnabled)
        {
            return FoodserviceErrors.NoPaymentMethod;
        }

        if (d.OriginLatitude is < -90 or > 90 || d.OriginLongitude is < -180 or > 180 || (d.OriginLatitude is null) != (d.OriginLongitude is null))
        {
            return FoodserviceErrors.InvalidCoordinates;
        }

        if (d.Hours.Any(h => h.Opens == h.Closes) || d.Hours.Count > 21)
        {
            return FoodserviceErrors.InvalidHours;
        }

        AcceptanceMode = d.AcceptanceMode;
        PrepTimeMinMinutes = d.PrepTimeMinMinutes;
        PrepTimeMaxMinutes = d.PrepTimeMaxMinutes;
        DeliveryEnabled = d.DeliveryEnabled;
        PickupEnabled = d.PickupEnabled;
        MinimumOrder = decimal.Round(d.MinimumOrder, 2);
        AllowScheduling = d.AllowScheduling;
        MaxScheduleDays = d.MaxScheduleDays;
        UnacceptedAlertMinutes = d.UnacceptedAlertMinutes;
        OnlinePixEnabled = d.OnlinePixEnabled;
        CashOnDeliveryEnabled = d.CashOnDeliveryEnabled;
        CardOnDeliveryEnabled = d.CardOnDeliveryEnabled;
        PixOnDeliveryEnabled = d.PixOnDeliveryEnabled;
        OriginLatitude = d.OriginLatitude;
        OriginLongitude = d.OriginLongitude;
        AlertPhone = Clean(d.AlertPhone);
        AlertEmail = Clean(d.AlertEmail);
        _hours = d.Hours.ToList();
        return Result.Success();
    }

    /// <summary>Pausar a loja inteira ou só o delivery, com tempo estimado do dia (ex.: 40–50 min hoje).</summary>
    public Result SetOperation(bool storePaused, bool deliveryPaused, string? pauseMessage, int? prepMin, int? prepMax)
    {
        if (prepMin is not null || prepMax is not null)
        {
            var min = prepMin ?? PrepTimeMinMinutes;
            var max = prepMax ?? PrepTimeMaxMinutes;
            if (min < 1 || max < min || max > 600)
            {
                return FoodserviceErrors.InvalidTimes;
            }

            PrepTimeMinMinutes = min;
            PrepTimeMaxMinutes = max;
        }

        StorePaused = storePaused;
        DeliveryPaused = deliveryPaused;
        PauseMessage = Clean(pauseMessage)?[..Math.Min(Clean(pauseMessage)!.Length, 200)];
        return Result.Success();
    }

    public static DateTime ToLocal(DateTimeOffset utc) =>
        TimeZoneInfo.ConvertTime(utc, TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId)).DateTime;

    /// <summary>RN-FOOD-02: aberto pelo horário cadastrado (e sem pausa).</summary>
    public bool IsOpenAt(DateTimeOffset utc)
    {
        if (StorePaused)
        {
            return false;
        }

        var local = ToLocal(utc);
        return _hours.Any(h => h.Covers(local.DayOfWeek, TimeOnly.FromDateTime(local)));
    }

    /// <summary>Horário cadastrado cobre o momento (sem considerar pausa) — usado para pedidos agendados.</summary>
    public bool ScheduleCovers(DateTimeOffset utc)
    {
        var local = ToLocal(utc);
        return _hours.Any(h => h.Covers(local.DayOfWeek, TimeOnly.FromDateTime(local)));
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

// ============================================================
// Cardápio por horário (F5-BE-02): café da manhã, almoço executivo, cardápio do dia.
// ============================================================

public sealed class MenuPeriod : AggregateRoot<Guid>
{
    private List<DayOfWeek> _days = [];
    private List<Guid> _categoryIds = [];

    private MenuPeriod()
    {
    }

    private MenuPeriod(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public string Name { get; private set; } = string.Empty;

    public TimeOnly Starts { get; private set; }

    public TimeOnly Ends { get; private set; }

    public bool IsActive { get; private set; } = true;

    public IReadOnlyList<DayOfWeek> Days => _days;

    public IReadOnlyList<Guid> CategoryIds => _categoryIds;

    public static Result<MenuPeriod> Create(Guid tenantId, string name, IEnumerable<DayOfWeek> days, TimeOnly starts, TimeOnly ends, IEnumerable<Guid> categoryIds, bool isActive)
    {
        var period = new MenuPeriod(tenantId);
        var result = period.Update(name, days, starts, ends, categoryIds, isActive);
        return result.IsFailure ? result.Error : period;
    }

    public Result Update(string name, IEnumerable<DayOfWeek> days, TimeOnly starts, TimeOnly ends, IEnumerable<Guid> categoryIds, bool isActive)
    {
        var dayList = days.Distinct().ToList();
        var categories = categoryIds.Distinct().ToList();
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 80)
        {
            return FoodserviceErrors.InvalidName;
        }

        if (dayList.Count == 0 || starts == ends || categories.Count == 0)
        {
            return FoodserviceErrors.InvalidPeriod;
        }

        Name = name.Trim();
        _days = dayList;
        Starts = starts;
        Ends = ends;
        _categoryIds = categories;
        IsActive = isActive;
        return Result.Success();
    }

    public bool CoversLocal(DateTime local) =>
        IsActive && _days.Any(d => new OpeningHours(d, Starts, Ends).Covers(local.DayOfWeek, TimeOnly.FromDateTime(local)));

    /// <summary>
    /// Categorias visíveis agora: as que não estão em nenhum período ativo ficam sempre;
    /// as de período só aparecem enquanto um dos seus períodos cobre o horário.
    /// </summary>
    public static bool CategoryVisible(Guid? categoryId, IReadOnlyList<MenuPeriod> periods, DateTime local)
    {
        if (categoryId is null)
        {
            return true;
        }

        var own = periods.Where(p => p.IsActive && p._categoryIds.Contains(categoryId.Value)).ToList();
        return own.Count == 0 || own.Any(p => p.CoversLocal(local));
    }
}

// ============================================================
// Áreas de entrega (F5-BE-05) — bairro, faixa de raio ou polígono.
// ============================================================

public enum DeliveryAreaKind
{
    District = 0,
    Radius = 1,
    Polygon = 2,
}

public sealed record GeoPoint(double Latitude, double Longitude)
{
    /// <summary>Distância em linha reta (Haversine), em km.</summary>
    public double DistanceKm(GeoPoint other)
    {
        const double earthRadiusKm = 6371.0;
        var dLat = ToRad(other.Latitude - Latitude);
        var dLon = ToRad(other.Longitude - Longitude);
        var a = (Math.Sin(dLat / 2) * Math.Sin(dLat / 2)) +
                (Math.Cos(ToRad(Latitude)) * Math.Cos(ToRad(other.Latitude)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2));
        return earthRadiusKm * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }

    /// <summary>Ponto a <paramref name="km"/> km na direção <paramref name="bearingDegrees"/> (0 = norte).</summary>
    public GeoPoint Offset(double km, double bearingDegrees)
    {
        const double earthRadiusKm = 6371.0;
        var d = km / earthRadiusKm;
        var b = ToRad(bearingDegrees);
        var lat1 = ToRad(Latitude);
        var lon1 = ToRad(Longitude);
        var lat2 = Math.Asin((Math.Sin(lat1) * Math.Cos(d)) + (Math.Cos(lat1) * Math.Sin(d) * Math.Cos(b)));
        var lon2 = lon1 + Math.Atan2(Math.Sin(b) * Math.Sin(d) * Math.Cos(lat1), Math.Cos(d) - (Math.Sin(lat1) * Math.Sin(lat2)));
        return new GeoPoint(lat2 * 180 / Math.PI, lon2 * 180 / Math.PI);
    }

    private static double ToRad(double degrees) => degrees * Math.PI / 180;
}

public sealed class DeliveryArea : AggregateRoot<Guid>
{
    private List<string> _districts = [];
    private List<GeoPoint> _polygon = [];

    private DeliveryArea()
    {
    }

    private DeliveryArea(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public string Name { get; private set; } = string.Empty;

    public DeliveryAreaKind Kind { get; private set; }

    public decimal Fee { get; private set; }

    public decimal? MinimumOrder { get; private set; }

    public int EtaMinMinutes { get; private set; }

    public int EtaMaxMinutes { get; private set; }

    /// <summary>Faixa de raio: de <see cref="MinKm"/> (inclusive) até <see cref="MaxKm"/> (exclusive).</summary>
    public decimal? MinKm { get; private set; }

    public decimal? MaxKm { get; private set; }

    public bool IsActive { get; private set; } = true;

    public int SortOrder { get; private set; }

    public IReadOnlyList<string> Districts => _districts;

    public IReadOnlyList<GeoPoint> Polygon => _polygon;

    public static Result<DeliveryArea> Create(Guid tenantId, DeliveryAreaData data)
    {
        var area = new DeliveryArea(tenantId);
        var result = area.Update(data);
        return result.IsFailure ? result.Error : area;
    }

    public Result Update(DeliveryAreaData d)
    {
        if (string.IsNullOrWhiteSpace(d.Name) || d.Name.Trim().Length > 80)
        {
            return FoodserviceErrors.InvalidName;
        }

        if (d.Fee < 0 || d.MinimumOrder < 0 || d.EtaMinMinutes < 0 || d.EtaMaxMinutes < d.EtaMinMinutes || d.EtaMaxMinutes > 600)
        {
            return FoodserviceErrors.InvalidArea;
        }

        var districts = (d.Districts ?? []).Select(NormalizeDistrict).Where(x => x.Length > 0).Distinct().ToList();
        var polygon = (d.Polygon ?? []).ToList();
        switch (d.Kind)
        {
            case DeliveryAreaKind.District when districts.Count == 0:
            case DeliveryAreaKind.Radius when d.MaxKm is null || d.MaxKm <= 0 || (d.MinKm ?? 0) < 0 || (d.MinKm ?? 0) >= d.MaxKm || d.MaxKm > 100:
            case DeliveryAreaKind.Polygon when polygon.Count < 3 || polygon.Count > 200 || polygon.Any(p => p.Latitude is < -90 or > 90 || p.Longitude is < -180 or > 180):
                return FoodserviceErrors.InvalidArea;
        }

        Name = d.Name.Trim();
        Kind = d.Kind;
        Fee = decimal.Round(d.Fee, 2);
        MinimumOrder = d.MinimumOrder is { } m ? decimal.Round(m, 2) : null;
        EtaMinMinutes = d.EtaMinMinutes;
        EtaMaxMinutes = d.EtaMaxMinutes;
        _districts = d.Kind == DeliveryAreaKind.District ? (d.Districts ?? []).Select(x => x.Trim()).Where(x => x.Length > 0).DistinctBy(NormalizeDistrict).ToList() : [];
        MinKm = d.Kind == DeliveryAreaKind.Radius ? d.MinKm ?? 0 : null;
        MaxKm = d.Kind == DeliveryAreaKind.Radius ? d.MaxKm : null;
        _polygon = d.Kind == DeliveryAreaKind.Polygon ? polygon : [];
        IsActive = d.IsActive;
        SortOrder = d.SortOrder;
        return Result.Success();
    }

    public bool MatchesDistrict(string? district) =>
        Kind == DeliveryAreaKind.District && !string.IsNullOrWhiteSpace(district) && _districts.Any(x => NormalizeDistrict(x) == NormalizeDistrict(district));

    public bool MatchesDistance(double km) =>
        Kind == DeliveryAreaKind.Radius && km >= (double)(MinKm ?? 0) && km < (double)MaxKm!.Value;

    /// <summary>Ponto dentro do polígono (ray casting).</summary>
    public bool Contains(GeoPoint point)
    {
        if (Kind != DeliveryAreaKind.Polygon || _polygon.Count < 3)
        {
            return false;
        }

        var inside = false;
        for (int i = 0, j = _polygon.Count - 1; i < _polygon.Count; j = i++)
        {
            var pi = _polygon[i];
            var pj = _polygon[j];
            if ((pi.Latitude > point.Latitude) != (pj.Latitude > point.Latitude) &&
                point.Longitude < ((pj.Longitude - pi.Longitude) * (point.Latitude - pi.Latitude) / (pj.Latitude - pi.Latitude)) + pi.Longitude)
            {
                inside = !inside;
            }
        }

        return inside;
    }

    public static string NormalizeDistrict(string value)
    {
        var normalized = value.Trim().ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
        var chars = normalized.Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark);
        return string.Join(' ', new string(chars.ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }
}

public sealed record DeliveryAreaData(
    string Name,
    DeliveryAreaKind Kind,
    decimal Fee,
    decimal? MinimumOrder,
    int EtaMinMinutes,
    int EtaMaxMinutes,
    IReadOnlyList<string>? Districts,
    decimal? MinKm,
    decimal? MaxKm,
    IReadOnlyList<GeoPoint>? Polygon,
    bool IsActive,
    int SortOrder);

public sealed record DeliveryMatch(DeliveryArea Area, double? DistanceKm);

/// <summary>
/// CA-FOOD-06: escolhe a área que atende o endereço. Ordem: bairro cadastrado → polígono → faixa de raio.
/// Fora de todas as áreas ativas → sem entrega (só retirada).
/// </summary>
public static class DeliveryAreaMatcher
{
    public static DeliveryMatch? Match(IReadOnlyList<DeliveryArea> areas, string? district, GeoPoint? point, GeoPoint? origin)
    {
        var active = areas.Where(a => a.IsActive).OrderBy(a => a.SortOrder).ThenBy(a => a.Fee).ToList();
        double? distance = point is not null && origin is not null ? Math.Round(origin.DistanceKm(point), 2) : null;

        if (active.FirstOrDefault(a => a.MatchesDistrict(district)) is { } byDistrict)
        {
            return new DeliveryMatch(byDistrict, distance);
        }

        if (point is not null && active.FirstOrDefault(a => a.Contains(point)) is { } byPolygon)
        {
            return new DeliveryMatch(byPolygon, distance);
        }

        if (distance is { } km && active.Where(a => a.MatchesDistance(km)).OrderBy(a => a.MaxKm).FirstOrDefault() is { } byRadius)
        {
            return new DeliveryMatch(byRadius, distance);
        }

        return null;
    }
}

// ============================================================
// Pedido do cardápio (F5-BE-06/07/09) — o cartão do painel de pedidos; o pedido fiscal/financeiro é o Order de Vendas.
// ============================================================

public enum FoodOrderType
{
    Delivery = 0,
    Pickup = 1,
}

public enum FoodOrderStatus
{
    /// <summary>Pix online gerado, aguardando confirmação do PSP (não aparece em "Novos").</summary>
    AwaitingPayment = 0,
    New = 1,
    Preparing = 2,
    Ready = 3,
    OutForDelivery = 4,
    Completed = 5,
    Rejected = 90,
    Canceled = 99,
}

public enum FoodPaymentMethod
{
    OnlinePix = 0,
    CashOnDelivery = 1,
    CardOnDelivery = 2,
    PixOnDelivery = 3,
}

public sealed record FoodOrderLine(string Name, decimal Quantity, string? Options, string? Notes, decimal Total);

public sealed record FoodOrderStatusChange(FoodOrderStatus Status, DateTimeOffset At, string? Note);

public sealed record FoodAddress(string PostalCode, string Street, string Number, string? Complement, string District, string City, string State, string? Reference);

public sealed class FoodOrder : AggregateRoot<Guid>
{
    private List<FoodOrderLine> _lines = [];
    private List<FoodOrderStatusChange> _history = [];

    private FoodOrder()
    {
    }

    private FoodOrder(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public Guid OrderId { get; private set; }

    public long Number { get; private set; }

    /// <summary>Código do link público de acompanhamento (não dá para adivinhar).</summary>
    public string Token { get; private set; } = string.Empty;

    public FoodOrderType Type { get; private set; }

    public FoodOrderStatus Status { get; private set; }

    public FoodPaymentMethod PaymentMethod { get; private set; }

    /// <summary>"Troco para R$ 100" (dinheiro na entrega).</summary>
    public decimal? ChangeFor { get; private set; }

    public bool Paid { get; private set; }

    public string CustomerName { get; private set; } = string.Empty;

    public string CustomerPhone { get; private set; } = string.Empty;

    public FoodAddress? Address { get; private set; }

    public string? AreaName { get; private set; }

    public decimal ItemsTotal { get; private set; }

    public decimal DeliveryFee { get; private set; }

    public decimal Discount { get; private set; }

    public decimal Total { get; private set; }

    public string? Notes { get; private set; }

    public DateTimeOffset? ScheduledFor { get; private set; }

    public int EtaMinMinutes { get; private set; }

    public int EtaMaxMinutes { get; private set; }

    public string? PixCode { get; private set; }

    public Guid? ChargeId { get; private set; }

    public DateTimeOffset PlacedAt { get; private set; }

    /// <summary>Quando entrou em "Novos" (pago online ou pagamento na entrega).</summary>
    public DateTimeOffset? ReceivedAt { get; private set; }

    public DateTimeOffset? AcceptedAt { get; private set; }

    public DateTimeOffset? ReadyAt { get; private set; }

    public DateTimeOffset? DispatchedAt { get; private set; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public string? CancelReason { get; private set; }

    public Guid? CourierId { get; private set; }

    public string? CourierName { get; private set; }

    public DateTimeOffset? AlertSentAt { get; private set; }

    public Guid? SettlementId { get; private set; }

    /// <summary>Chave enviada pelo navegador para não duplicar o pedido ao reenviar (idempotência).</summary>
    public string? ClientKey { get; private set; }

    public IReadOnlyList<FoodOrderLine> Lines => _lines;

    public IReadOnlyList<FoodOrderStatusChange> History => _history;

    public static FoodOrder Place(
        Guid tenantId,
        Guid orderId,
        long number,
        FoodOrderType type,
        FoodPaymentMethod payment,
        decimal? changeFor,
        string customerName,
        string customerPhone,
        FoodAddress? address,
        string? areaName,
        IEnumerable<FoodOrderLine> lines,
        decimal itemsTotal,
        decimal deliveryFee,
        decimal discount,
        decimal total,
        string? notes,
        DateTimeOffset? scheduledFor,
        int etaMin,
        int etaMax,
        DateTimeOffset now)
    {
        var order = new FoodOrder(tenantId)
        {
            OrderId = orderId,
            Number = number,
            Token = NewToken(),
            Type = type,
            PaymentMethod = payment,
            ChangeFor = payment == FoodPaymentMethod.CashOnDelivery ? changeFor : null,
            CustomerName = customerName.Trim(),
            CustomerPhone = customerPhone.Trim(),
            Address = type == FoodOrderType.Delivery ? address : null,
            AreaName = type == FoodOrderType.Delivery ? areaName : null,
            _lines = lines.ToList(),
            ItemsTotal = itemsTotal,
            DeliveryFee = deliveryFee,
            Discount = discount,
            Total = total,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            ScheduledFor = scheduledFor,
            EtaMinMinutes = etaMin,
            EtaMaxMinutes = etaMax,
            PlacedAt = now,
        };

        // Pix online espera a confirmação; pagamento na entrega já entra em "Novos".
        order.Status = payment == FoodPaymentMethod.OnlinePix ? FoodOrderStatus.AwaitingPayment : FoodOrderStatus.New;
        order._history.Add(new FoodOrderStatusChange(order.Status, now, null));
        if (order.Status == FoodOrderStatus.New)
        {
            order.ReceivedAt = now;
        }

        return order;
    }

    public void SetClientKey(string? key) => ClientKey = key;

    public void AttachPix(Guid chargeId, string pixCode)
    {
        ChargeId = chargeId;
        PixCode = pixCode;
    }

    /// <summary>Pix confirmado pelo PSP: entra em "Novos" (CA-FOOD-03). Idempotente.</summary>
    public bool MarkPaid(DateTimeOffset now)
    {
        if (Paid)
        {
            return false;
        }

        Paid = true;
        if (Status == FoodOrderStatus.AwaitingPayment)
        {
            Status = FoodOrderStatus.New;
            ReceivedAt = now;
            _history.Add(new FoodOrderStatusChange(FoodOrderStatus.New, now, "Pagamento confirmado"));
        }

        return true;
    }

    public Result Accept(DateTimeOffset now) => Move(FoodOrderStatus.New, FoodOrderStatus.Preparing, now, null, () => AcceptedAt = now);

    public Result MarkReady(DateTimeOffset now) => Move(FoodOrderStatus.Preparing, FoodOrderStatus.Ready, now, null, () => ReadyAt = now);

    public Result Dispatch(DateTimeOffset now)
    {
        if (Type != FoodOrderType.Delivery)
        {
            return FoodserviceErrors.NotDelivery;
        }

        if (CourierId is null)
        {
            return FoodserviceErrors.CourierRequired;
        }

        return Move(FoodOrderStatus.Ready, FoodOrderStatus.OutForDelivery, now, CourierName, () => DispatchedAt = now);
    }

    /// <summary>Entregue (delivery) ou retirado (balcão). Pagamento na entrega passa a contar como recebido.</summary>
    public Result Complete(DateTimeOffset now)
    {
        var from = Type == FoodOrderType.Delivery ? FoodOrderStatus.OutForDelivery : FoodOrderStatus.Ready;
        return Move(from, FoodOrderStatus.Completed, now, null, () =>
        {
            CompletedAt = now;
            Paid = true;
        });
    }

    public Result AssignCourier(Guid courierId, string courierName)
    {
        if (Type != FoodOrderType.Delivery)
        {
            return FoodserviceErrors.NotDelivery;
        }

        if (Status is FoodOrderStatus.Completed or FoodOrderStatus.Canceled or FoodOrderStatus.Rejected or FoodOrderStatus.OutForDelivery)
        {
            return FoodserviceErrors.InvalidTransition;
        }

        CourierId = courierId;
        CourierName = courierName;
        return Result.Success();
    }

    /// <summary>Recusar pedido novo (loja lotada, item em falta) com motivo.</summary>
    public Result Reject(string reason, DateTimeOffset now)
    {
        if (Status is not (FoodOrderStatus.New or FoodOrderStatus.AwaitingPayment))
        {
            return FoodserviceErrors.InvalidTransition;
        }

        return Close(FoodOrderStatus.Rejected, reason, now);
    }

    public Result Cancel(string reason, DateTimeOffset now)
    {
        if (Status is FoodOrderStatus.Completed or FoodOrderStatus.Canceled or FoodOrderStatus.Rejected)
        {
            return FoodserviceErrors.InvalidTransition;
        }

        return Close(FoodOrderStatus.Canceled, reason, now);
    }

    public void MarkAlerted(DateTimeOffset now) => AlertSentAt = now;

    public void MarkSettled(Guid settlementId) => SettlementId = settlementId;

    /// <summary>RN-FOOD-03: em "Novos" há mais de X minutos sem aceite.</summary>
    public bool IsLate(DateTimeOffset now, int alertMinutes) =>
        Status == FoodOrderStatus.New && ReceivedAt is { } received && now - received >= TimeSpan.FromMinutes(alertMinutes);

    private Result Close(FoodOrderStatus status, string reason, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return FoodserviceErrors.ReasonRequired;
        }

        CancelReason = reason.Trim()[..Math.Min(reason.Trim().Length, 300)];
        Status = status;
        _history.Add(new FoodOrderStatusChange(status, now, CancelReason));
        return Result.Success();
    }

    private Result Move(FoodOrderStatus from, FoodOrderStatus to, DateTimeOffset now, string? note, Action apply)
    {
        if (Status != from)
        {
            return FoodserviceErrors.InvalidTransition;
        }

        Status = to;
        apply();
        _history.Add(new FoodOrderStatusChange(to, now, note));
        return Result.Success();
    }

    private static string NewToken() => Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
}

/// <summary>
/// Índice global de pedidos aguardando aceite (sem RLS, ADR-008): só ids e o horário do aviso, para o
/// serviço de alertas achar os pedidos atrasados de todas as empresas sem ler dados de negócio.
/// </summary>
[TenantExempt]
public sealed class PendingAcceptance
{
    private PendingAcceptance()
    {
    }

    public PendingAcceptance(Guid orderId, Guid tenantId, DateTimeOffset dueAt)
    {
        FoodOrderId = orderId;
        TenantId = tenantId;
        DueAt = dueAt;
    }

    public Guid FoodOrderId { get; private set; }

    public Guid TenantId { get; private set; }

    public DateTimeOffset DueAt { get; private set; }
}

// ============================================================
// Entregadores e acerto (F5-BE-08).
// ============================================================

public sealed class Courier : AggregateRoot<Guid>
{
    private Courier()
    {
    }

    private Courier(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public string Name { get; private set; } = string.Empty;

    public string Phone { get; private set; } = string.Empty;

    public string? Vehicle { get; private set; }

    /// <summary>Usuário da equipe (papel Entregador) que usa o app do entregador.</summary>
    public Guid? UserId { get; private set; }

    public bool IsActive { get; private set; } = true;

    public static Result<Courier> Create(Guid tenantId, string name, string phone, string? vehicle, Guid? userId, bool isActive)
    {
        var courier = new Courier(tenantId);
        var result = courier.Update(name, phone, vehicle, userId, isActive);
        return result.IsFailure ? result.Error : courier;
    }

    public Result Update(string name, string phone, string? vehicle, Guid? userId, bool isActive)
    {
        var digits = new string((phone ?? string.Empty).Where(char.IsDigit).ToArray());
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 80)
        {
            return FoodserviceErrors.InvalidName;
        }

        if (digits.Length is < 10 or > 13)
        {
            return FoodserviceErrors.InvalidPhone;
        }

        Name = name.Trim();
        Phone = digits;
        Vehicle = string.IsNullOrWhiteSpace(vehicle) ? null : vehicle.Trim()[..Math.Min(vehicle.Trim().Length, 60)];
        UserId = userId;
        IsActive = isActive;
        return Result.Success();
    }
}

/// <summary>
/// Acerto do entregador: entregas concluídas ainda não acertadas. O entregador fica com as taxas de entrega
/// e devolve o dinheiro recebido nas entregas pagas em espécie (saldo = dinheiro − taxas).
/// </summary>
public sealed class CourierSettlement : AggregateRoot<Guid>
{
    private List<Guid> _orderIds = [];

    private CourierSettlement()
    {
    }

    private CourierSettlement(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public Guid CourierId { get; private set; }

    public string CourierName { get; private set; } = string.Empty;

    public DateTimeOffset SettledAt { get; private set; }

    public int Deliveries { get; private set; }

    public decimal FeesTotal { get; private set; }

    public decimal CashCollected { get; private set; }

    /// <summary>Positivo: o entregador devolve à loja; negativo: a loja paga ao entregador.</summary>
    public decimal Balance { get; private set; }

    public string? Notes { get; private set; }

    public IReadOnlyList<Guid> OrderIds => _orderIds;

    public static Result<CourierSettlement> Create(Guid tenantId, Courier courier, IReadOnlyList<FoodOrder> orders, string? notes, DateTimeOffset now)
    {
        if (orders.Count == 0)
        {
            return FoodserviceErrors.NothingToSettle;
        }

        var settlement = new CourierSettlement(tenantId)
        {
            CourierId = courier.Id,
            CourierName = courier.Name,
            SettledAt = now,
            Deliveries = orders.Count,
            FeesTotal = orders.Sum(o => o.DeliveryFee),
            CashCollected = orders.Where(o => o.PaymentMethod == FoodPaymentMethod.CashOnDelivery).Sum(o => o.Total),
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim(),
            _orderIds = orders.Select(o => o.Id).ToList(),
        };
        settlement.Balance = settlement.CashCollected - settlement.FeesTotal;
        foreach (var order in orders)
        {
            order.MarkSettled(settlement.Id);
        }

        return settlement;
    }
}

public static class FoodserviceErrors
{
    public static readonly Error InvalidName = Error.Validation("foodservice.invalid_name", "Informe o nome (até 80 caracteres).");
    public static readonly Error InvalidTimes = Error.Validation("foodservice.invalid_times", "Tempo de preparo inválido: o mínimo deve ser menor ou igual ao máximo.");
    public static readonly Error InvalidSettings = Error.Validation("foodservice.invalid_settings", "Confira pedido mínimo, dias de agendamento e tempo do alerta.");
    public static readonly Error NoServiceType = Error.Validation("foodservice.no_service_type", "Ative a entrega, a retirada ou as duas.");
    public static readonly Error EmailRequired = Error.Validation("foodservice.email_required", "Informe um e-mail válido para pagar com Pix.");
    public static readonly Error NoPaymentMethod = Error.Validation("foodservice.no_payment_method", "Ative pelo menos uma forma de pagamento.");
    public static readonly Error InvalidCoordinates = Error.Validation("foodservice.invalid_coordinates", "Localização da unidade inválida.");
    public static readonly Error InvalidHours = Error.Validation("foodservice.invalid_hours", "Horário de funcionamento inválido.");
    public static readonly Error InvalidPeriod = Error.Validation("foodservice.invalid_period", "Escolha os dias, o horário e as categorias do período.");
    public static readonly Error InvalidArea = Error.Validation("foodservice.invalid_area", "Área de entrega inválida: confira taxa, tempo e bairros/raio/polígono.");
    public static readonly Error InvalidPhone = Error.Validation("foodservice.invalid_phone", "Informe um celular com DDD.");
    public static readonly Error InvalidTransition = Error.Conflict("foodservice.invalid_transition", "O pedido não está na etapa certa para essa ação.");
    public static readonly Error ReasonRequired = Error.Validation("foodservice.reason_required", "Informe o motivo.");
    public static readonly Error NotDelivery = Error.Validation("foodservice.not_delivery", "Este pedido é para retirada.");
    public static readonly Error CourierRequired = Error.Validation("foodservice.courier_required", "Escolha o entregador antes de sair para a entrega.");
    public static readonly Error NothingToSettle = Error.Validation("foodservice.nothing_to_settle", "Nenhuma entrega concluída para acertar.");
    public static readonly Error NotFound = Error.NotFound("foodservice.not_found", "Registro não encontrado.");
    public static readonly Error OrderNotFound = Error.NotFound("foodservice.order_not_found", "Pedido não encontrado.");
    public static readonly Error CourierNotFound = Error.NotFound("foodservice.courier_not_found", "Entregador não encontrado.");
    public static readonly Error StoreClosed = Error.Validation("foodservice.store_closed", "A loja está fechada agora. Agende o pedido para um horário de funcionamento.");
    public static readonly Error StorePaused = Error.Validation("foodservice.store_paused", "A loja pausou os pedidos no momento.");
    public static readonly Error DeliveryUnavailable = Error.Validation("foodservice.delivery_unavailable", "Entrega indisponível no momento. Escolha retirada.");
    public static readonly Error PickupUnavailable = Error.Validation("foodservice.pickup_unavailable", "Retirada indisponível nesta loja.");
    public static readonly Error OutOfArea = Error.Validation("foodservice.out_of_area", "Não entregamos nesse endereço. Escolha retirada.");
    public static readonly Error AddressRequired = Error.Validation("foodservice.address_required", "Informe o endereço de entrega (CEP, rua, número e bairro).");
    public static readonly Error PaymentUnavailable = Error.Validation("foodservice.payment_unavailable", "Forma de pagamento indisponível.");
    public static readonly Error InvalidChange = Error.Validation("foodservice.invalid_change", "O troco deve ser para um valor maior que o total do pedido.");
    public static readonly Error SchedulingUnavailable = Error.Validation("foodservice.scheduling_unavailable", "Esta loja não aceita pedidos agendados.");
    public static readonly Error InvalidSchedule = Error.Validation("foodservice.invalid_schedule", "Escolha um horário futuro dentro do horário de funcionamento e do prazo de agendamento.");
    public static readonly Error CustomerRequired = Error.Validation("foodservice.customer_required", "Informe nome e celular com DDD.");
    public static readonly Error Empty = Error.Validation("foodservice.empty", "Adicione itens ao pedido.");
    public static readonly Error ItemUnavailable = Error.Validation("foodservice.item_unavailable", "Um item do pedido não está disponível no cardápio agora.");

    public static readonly Error InvalidTable = Error.Validation("foodservice.invalid_table", "Informe o número da mesa (até 20 caracteres) e de 1 a 100 lugares.");
    public static readonly Error InvalidTab = Error.Validation("foodservice.invalid_tab", "Informe a mesa ou o número da comanda e de 1 a 100 pessoas.");
    public static readonly Error TableBusy = Error.Conflict("foodservice.table_busy", "Esta mesa já tem uma conta aberta.");
    public static readonly Error TabClosed = Error.Conflict("foodservice.tab_closed", "Esta conta já foi fechada.");
    public static readonly Error TabNotEmpty = Error.Conflict("foodservice.tab_not_empty", "A conta tem itens enviados ou pagamentos: feche a conta em vez de cancelar.");
    public static readonly Error CancelSentForbidden = Error.Forbidden("foodservice.cancel_sent_forbidden", "Item já foi para a cozinha: só quem tem permissão pode cancelar, com motivo.");
    public static readonly Error InvalidPayment = Error.Validation("foodservice.invalid_payment", "Valor inválido: maior que zero e até o saldo da conta (troco só em dinheiro).");
    public static readonly Error BalanceOpen = Error.Conflict("foodservice.balance_open", "A mesa ainda tem saldo em aberto.");
    public static readonly Error PendingItems = Error.Conflict("foodservice.pending_items", "Há itens lançados que não foram enviados à cozinha nem aprovados.");
    public static readonly Error StationOutput = Error.Validation("foodservice.station_output", "A praça precisa aparecer no KDS ou imprimir em algum caixa.");

    public static readonly Error InvalidPreorderProduct = Error.Validation("foodservice.invalid_preorder_product", "Antecedência (até 60 dias), capacidade diária e sinal (0 a 100%) inválidos.");
    public static readonly Error NotPreorderable = Error.Validation("foodservice.not_preorderable", "Este item não é vendido por encomenda.");
    public static readonly Error PreorderTooSoon = Error.Validation("foodservice.preorder_too_soon", "Esta data não respeita a antecedência mínima da encomenda.");
    public static readonly Error PreorderFull = Error.Conflict("foodservice.preorder_full", "A produção desta data já está completa. Escolha outra data.");

    public static readonly Error InvalidRecipe = Error.Validation("foodservice.invalid_recipe", "Ficha técnica inválida: rendimento maior que zero e insumos diferentes do prato, com quantidade e perda de 0 a 90%.");

    public static Error BelowMinimum(decimal minimum) =>
        Error.Validation("foodservice.below_minimum", $"Pedido mínimo de {minimum.ToString("C", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))}.");
}
