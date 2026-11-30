using Orbe.Application.Abstractions;
using Orbe.Application.Messaging;
using Orbe.Modules.Catalog.Contracts;
using Orbe.Modules.Sales.Contracts;
using Orbe.Modules.Scheduling.Contracts;
using Orbe.Modules.Scheduling.Domain;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.Time;

namespace Orbe.Modules.Scheduling.Application;

// ============================================================
// Porta
// ============================================================

public interface ISchedulingRepository
{
    Task<SchedulingSettings?> GetSettingsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<Professional>> ListProfessionalsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<BookableService>> ListServicesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<Resource>> ListResourcesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<ScheduleBlock>> ListBlocksAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    Task<ScheduleBlock?> GetBlockAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Appointment>> ListAppointmentsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    Task<IReadOnlyList<Appointment>> ListByCustomerAsync(Guid customerId, string? phone, int take, CancellationToken cancellationToken);

    Task<Appointment?> GetAppointmentAsync(Guid id, CancellationToken cancellationToken);

    Task<Appointment?> GetAppointmentByTokenAsync(string token, CancellationToken cancellationToken);

    /// <summary>RN-SCH-04: reservas com sinal vencido viram "Expirado" e liberam o horário.</summary>
    Task ExpirePendingAsync(DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Grava; false quando o banco recusou por sobreposição (RN-SCH-02, EXCLUDE USING gist).</summary>
    Task<bool> TrySaveAsync(CancellationToken cancellationToken);

    Task<int> CountNoShowsAsync(string phone, CancellationToken cancellationToken);

    Task<IReadOnlyList<PackageBalance>> ListPackagesAsync(string? phone, CancellationToken cancellationToken);

    Task<IReadOnlyList<CommissionEntry>> ListCommissionsAsync(Guid? professionalId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    Task<IReadOnlyList<CommissionClosing>> ListClosingsAsync(Guid? professionalId, CancellationToken cancellationToken);

    void Add<T>(T entity)
        where T : class;

    void Remove<T>(T entity)
        where T : class;

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

// ============================================================
// DTOs
// ============================================================

public sealed record SchedulingSettingsDto(int SlotStepMinutes, int MinAdvanceMinutes, int MaxDays, int PendingMinutes, int CancelHours, int NoShowLimit);

public sealed record WorkingHoursDto(int Day, string Start, string End);

public sealed record ServiceCommissionDto(Guid ServiceItemId, decimal Percent);

public sealed record ProfessionalDto(Guid Id, string Name, Guid? UserId, string? Color, decimal CommissionPercent, bool IsActive, IReadOnlyList<WorkingHoursDto> Hours, IReadOnlyList<Guid> ServiceIds, IReadOnlyList<ServiceCommissionDto> ServiceCommissions);

public sealed record ServiceDurationDto(Guid ProfessionalId, int Minutes);

public sealed record BookableServiceDto(Guid Id, Guid ItemId, string Name, decimal Price, int DurationMinutes, int BufferMinutes, decimal DepositPercent, bool OnlineBooking, IReadOnlyList<ServiceDurationDto> Durations, bool AtHome, int TravelMinutes, IReadOnlyList<Guid> ResourceIds, IReadOnlyList<ServiceVariantDto> Variants);

/// <summary>Variação do serviço com preço do catálogo e duração na agenda.</summary>
public sealed record ServiceVariantDto(Guid VariantId, string Label, decimal Price, int DurationMinutes);

public sealed record VariantDurationDto(Guid VariantId, int Minutes);

public sealed record ResourceDto(Guid Id, string Name, string Kind, bool IsActive);

public sealed record ScheduleBlockDto(Guid Id, Guid ProfessionalId, DateTimeOffset StartAt, DateTimeOffset EndAt, string? Reason);

public sealed record AppointmentDto(
    Guid Id,
    string Token,
    string CustomerName,
    string CustomerPhone,
    Guid ProfessionalId,
    Guid ServiceItemId,
    string ServiceName,
    DateTimeOffset StartAt,
    DateTimeOffset EndAt,
    DateTimeOffset BlockedUntil,
    decimal Price,
    decimal Deposit,
    bool DepositPaid,
    DateTimeOffset? ExpiresAt,
    bool Overbooked,
    string Status,
    string Source,
    string? Notes,
    Guid? OrderId,
    Guid? PackageBalanceId,
    string? Address,
    Guid? ResourceId,
    Guid? VariantId);

public sealed record SlotDto(DateTimeOffset Start, IReadOnlyList<Guid> ProfessionalIds);

public sealed record PackageBalanceDto(Guid Id, string CustomerName, string CustomerPhone, Guid ServiceItemId, string Name, int Total, int Used, int Remaining, DateOnly? ExpiresOn);

public sealed record CommissionEntryDto(Guid Id, Guid ProfessionalId, Guid AppointmentId, string Description, decimal BaseAmount, decimal Percent, decimal Amount, DateTimeOffset At, Guid? ClosingId);

public sealed record CommissionClosingDto(Guid Id, Guid ProfessionalId, string ProfessionalName, DateOnly From, DateOnly To, decimal Total, int EntryCount, DateOnly DueDate, DateTimeOffset ClosedAt);

public sealed record CommissionStatementDto(DateOnly From, DateOnly To, decimal Total, IReadOnlyList<CommissionEntryDto> Entries);

public sealed record PublicBookingServiceDto(Guid ItemId, string Name, decimal Price, int DurationMinutes, decimal DepositPercent, bool AtHome, IReadOnlyList<ServiceVariantDto> Variants);

public sealed record PublicProfessionalDto(Guid Id, string Name);

public sealed record PublicAppointmentDto(string Token, string ServiceName, string ProfessionalName, DateTimeOffset StartAt, DateTimeOffset EndAt, decimal Price, decimal Deposit, bool DepositPaid, DateTimeOffset? ExpiresAt, string Status, bool CanCancel, string? Address, Guid ServiceItemId, Guid ProfessionalId);

internal static class SchedulingMapping
{
    public static SchedulingSettingsDto ToDto(SchedulingSettings s) => new(s.SlotStepMinutes, s.MinAdvanceMinutes, s.MaxDays, s.PendingMinutes, s.CancelHours, s.NoShowLimit);

    public static ProfessionalDto ToDto(Professional p) =>
        new(p.Id, p.Name, p.UserId, p.Color, p.CommissionPercent, p.IsActive, p.Hours.Select(h => new WorkingHoursDto((int)h.Day, h.Start.ToString("HH:mm"), h.End.ToString("HH:mm"))).ToList(), p.ServiceIds, p.ServiceCommissions.Select(c => new ServiceCommissionDto(c.ServiceItemId, c.Percent)).ToList());

    public static AppointmentDto ToDto(Appointment a) =>
        new(a.Id, a.Token, a.CustomerName, a.CustomerPhone, a.ProfessionalId, a.ServiceItemId, a.ServiceName, a.StartAt, a.EndAt, a.BlockedUntil, a.Price, a.Deposit, a.DepositPaid, a.ExpiresAt, a.Overbooked, a.Status.ToString(), a.Source, a.Notes, a.OrderId, a.PackageBalanceId, a.Address, a.ResourceId, a.VariantId);

    public static ResourceDto ToDto(Resource r) => new(r.Id, r.Name, r.Kind.ToString(), r.IsActive);

    public static PackageBalanceDto ToDto(PackageBalance p) => new(p.Id, p.CustomerName, p.CustomerPhone, p.ServiceItemId, p.Name, p.Total, p.Used, p.Remaining, p.ExpiresOn);

    public static CommissionEntryDto ToDto(CommissionEntry c) => new(c.Id, c.ProfessionalId, c.AppointmentId, c.Description, c.BaseAmount, c.Percent, c.Amount, c.At, c.ClosingId);

    public static CommissionClosingDto ToDto(CommissionClosing c) => new(c.Id, c.ProfessionalId, c.ProfessionalName, c.From, c.To, c.Total, c.EntryCount, c.DueDate, c.ClosedAt);

    public static List<WorkingHours> Hours(IReadOnlyList<WorkingHoursDto>? hours) =>
        (hours ?? []).Select(h => new WorkingHours((DayOfWeek)Math.Clamp(h.Day, 0, 6), TimeOnly.Parse(h.Start, System.Globalization.CultureInfo.InvariantCulture), TimeOnly.Parse(h.End, System.Globalization.CultureInfo.InvariantCulture))).ToList();
}

// ============================================================
// Serviços de apoio
// ============================================================

internal sealed class SchedulingSettingsProvider(ISchedulingRepository repository, ITenantContext tenant)
{
    public async Task<SchedulingSettings> GetAsync(CancellationToken cancellationToken)
    {
        var settings = await repository.GetSettingsAsync(cancellationToken);
        if (settings is not null)
        {
            return settings;
        }

        // Padrão só em memória: gravar na leitura disputaria o índice único quando duas reservas chegam juntas.
        return SchedulingSettings.Default(tenant.RequireTenantId());
    }
}

/// <summary>Nome e preço do serviço pelo catálogo (canal "scheduling", promoções inclusas).</summary>
internal sealed class ServicePricing(ISalesTableService sales, ICatalogQueries catalog)
{
    public async Task<Result<(string Name, decimal Price)>> PriceAsync(Guid itemId, CancellationToken cancellationToken, Guid? variantId = null)
    {
        var priced = await sales.PriceAsync([new StorefrontOrderLineDraft(itemId, variantId, 1m)], cancellationToken, SalesChannels.Scheduling);
        if (priced.IsSuccess && priced.Value.Count == 1)
        {
            return (priced.Value[0].Name, priced.Value[0].Total);
        }

        if (variantId is not null)
        {
            return SchedulingErrors.ServiceUnavailable; // variação inexistente/inativa: sem preço de reserva.
        }

        var item = (await catalog.GetCostsAsync([itemId], cancellationToken)).FirstOrDefault();
        return item is null ? SchedulingErrors.ServiceUnavailable : (item.Name, item.Price);
    }
}

/// <summary>Escolhe a sala/equipamento livre para o atendimento (F9-BE-01). O banco ainda recusa sobreposição por recurso.</summary>
internal static class ResourcePicker
{
    public static bool Needs(BookableService service) => service.ResourceIds.Count > 0;

    /// <summary>Primeiro recurso aceito pelo serviço, ativo e sem atendimento ativo cruzando [start, end); null = nenhum livre.</summary>
    public static Guid? Pick(BookableService service, IReadOnlyList<Resource> resources, IEnumerable<Appointment> appointments, DateTimeOffset start, DateTimeOffset end, Guid? ignoreAppointmentId = null)
    {
        foreach (var id in service.ResourceIds)
        {
            var usable = resources.Any(r => r.Id == id && r.IsActive);
            var busy = appointments.Any(a => a.Active && a.ResourceId == id && a.Id != ignoreAppointmentId && a.StartAt < end && a.BlockedUntil > start);
            if (usable && !busy)
            {
                return id;
            }
        }

        return null;
    }
}

/// <summary>Disponibilidade por profissional (motor de slots + agenda + bloqueios + agendamentos ativos).</summary>
internal sealed class SlotFinder(ISchedulingRepository repository, IClassRepository classes, SchedulingSettingsProvider settingsProvider, IClock clock)
{
    public async Task<IReadOnlyList<SlotDto>> FindAsync(BookableService service, Guid? professionalId, DateOnly date, bool online, CancellationToken cancellationToken, Guid? ignoreAppointmentId = null, Guid? variantId = null)
    {
        var settings = await settingsProvider.GetAsync(cancellationToken);
        var now = clock.UtcNow;
        await repository.ExpirePendingAsync(now, cancellationToken);
        var today = DateOnly.FromDateTime(SchedulingSettings.ToLocal(now));
        if (online && (date < today || date > today.AddDays(settings.MaxDays)))
        {
            return [];
        }

        var dayStart = SchedulingSettings.FromLocal(date.ToDateTime(TimeOnly.MinValue));
        var dayEnd = dayStart.AddDays(1);
        var appointments = (await repository.ListAppointmentsAsync(dayStart.AddHours(-12), dayEnd, cancellationToken)).Where(a => a.Active && a.Id != ignoreAppointmentId).ToList();
        var blocks = await repository.ListBlocksAsync(dayStart, dayEnd, cancellationToken);
        // Aula coletiva ocupa o instrutor (F9-BE-11).
        var lessons = (await classes.ListSessionsAsync(dayStart.AddHours(-12), dayEnd, cancellationToken)).Where(c => c.Status == ClassSessionStatus.Scheduled).ToList();
        var earliest = online ? now.AddMinutes(settings.MinAdvanceMinutes) : now.AddMinutes(-60 * 24 * 365);
        var professionals = (await repository.ListProfessionalsAsync(cancellationToken))
            .Where(p => p.Performs(service.ItemId) && (professionalId is null || p.Id == professionalId)).ToList();
        var resources = ResourcePicker.Needs(service) ? await repository.ListResourcesAsync(cancellationToken) : [];

        var byTime = new SortedDictionary<DateTimeOffset, List<Guid>>();
        foreach (var p in professionals)
        {
            var busy = appointments.Where(a => a.ProfessionalId == p.Id).Select(a => (a.StartAt, a.BlockedUntil))
                .Concat(blocks.Where(b => b.ProfessionalId == p.Id).Select(b => (b.StartAt, b.EndAt)))
                .Concat(lessons.Where(c => c.ProfessionalId == p.Id).Select(c => (c.StartAt, c.EndAt))).ToList();
            var span = service.DurationFor(p.Id, variantId) + service.GapMinutes;
            foreach (var slot in SlotEngine.Slots(date, p.Hours, busy, span, settings.SlotStepMinutes, earliest))
            {
                if (ResourcePicker.Needs(service) && ResourcePicker.Pick(service, resources, appointments, slot, slot.AddMinutes(span)) is null)
                {
                    continue;
                }

                if (!byTime.TryGetValue(slot, out var list))
                {
                    byTime[slot] = list = [];
                }

                list.Add(p.Id);
            }
        }

        return byTime.Select(kv => new SlotDto(kv.Key, kv.Value)).ToList();
    }
}

/// <summary>Reserva o horário: confere a agenda, grava e traduz a recusa do banco em "horário acabou de ser reservado" (CA-SCH-02).</summary>
internal sealed class Booker(ISchedulingRepository repository, SlotFinder slots, ServicePricing pricing, SchedulingSettingsProvider settingsProvider, ITenantContext tenant, IClock clock)
{
    public async Task<Result<Appointment>> BookAsync(
        Guid serviceItemId, Guid? professionalId, DateTimeOffset start, string customerName, string customerPhone, Guid? customerId,
        string? notes, bool online, bool overbook, CancellationToken cancellationToken, string? address = null, Guid? variantId = null)
    {
        var service = (await repository.ListServicesAsync(cancellationToken)).FirstOrDefault(s => s.ItemId == serviceItemId);
        if (service is null || (online && !service.OnlineBooking))
        {
            return SchedulingErrors.ServiceUnavailable;
        }

        if (service.AtHome && string.IsNullOrWhiteSpace(address))
        {
            return SchedulingErrors.AddressRequired;
        }

        var settings = await settingsProvider.GetAsync(cancellationToken);
        var date = DateOnly.FromDateTime(SchedulingSettings.ToLocal(start));
        Guid chosen;
        if (overbook && professionalId is { } forced)
        {
            chosen = forced;
        }
        else
        {
            var free = (await slots.FindAsync(service, professionalId, date, online, cancellationToken, null, variantId)).FirstOrDefault(s => s.Start == start);
            if (free is null)
            {
                return professionalId is null ? SchedulingErrors.SlotUnavailable : SchedulingErrors.SlotTaken;
            }

            chosen = free.ProfessionalIds[0];
        }

        Guid? resourceId = null;
        if (ResourcePicker.Needs(service))
        {
            var end = start.AddMinutes(service.DurationFor(chosen, variantId) + service.GapMinutes);
            var around = await repository.ListAppointmentsAsync(start.AddHours(-12), end, cancellationToken);
            resourceId = ResourcePicker.Pick(service, await repository.ListResourcesAsync(cancellationToken), around, start, end);
            if (resourceId is null)
            {
                return SchedulingErrors.ResourceBusy;
            }
        }

        var price = await pricing.PriceAsync(serviceItemId, cancellationToken, variantId);
        if (price.IsFailure)
        {
            return price.Error;
        }

        // Sinal: do serviço (online) ou obrigatório para quem já faltou N vezes (RN-SCH-05).
        var phone = new string((customerPhone ?? string.Empty).Where(char.IsDigit).ToArray());
        var depositPercent = online ? service.DepositPercent : 0m;
        if (online && depositPercent == 0 && settings.NoShowLimit > 0 && await repository.CountNoShowsAsync(phone, cancellationToken) >= settings.NoShowLimit)
        {
            depositPercent = 50m;
        }

        var deposit = decimal.Round(price.Value.Price * depositPercent / 100m, 2, MidpointRounding.AwayFromZero);
        var booked = Appointment.Book(tenant.RequireTenantId(), customerName, customerPhone ?? string.Empty, customerId, chosen, serviceItemId, price.Value.Name,
            start, service.DurationFor(chosen, variantId), service.GapMinutes, price.Value.Price, deposit, settings.PendingMinutes, overbook, online ? "online" : "panel", notes, clock.UtcNow, service.AtHome ? address : null, resourceId, variantId);
        if (booked.IsFailure)
        {
            return booked.Error;
        }

        repository.Add(booked.Value);
        return await repository.TrySaveAsync(cancellationToken) ? booked.Value : SchedulingErrors.SlotTaken;
    }
}

// ============================================================
// Configurações, profissionais, serviços e bloqueios (F9-BE-01/02)
// ============================================================

public sealed record GetSchedulingSettingsQuery : IQuery<SchedulingSettingsDto>;

internal sealed class GetSchedulingSettingsHandler(SchedulingSettingsProvider settings) : IQueryHandler<GetSchedulingSettingsQuery, SchedulingSettingsDto>
{
    public async Task<Result<SchedulingSettingsDto>> Handle(GetSchedulingSettingsQuery r, CancellationToken cancellationToken) => SchedulingMapping.ToDto(await settings.GetAsync(cancellationToken));
}

public sealed record UpdateSchedulingSettingsCommand(int SlotStepMinutes, int MinAdvanceMinutes, int MaxDays, int PendingMinutes, int CancelHours, int NoShowLimit) : ICommand<SchedulingSettingsDto>;

internal sealed class UpdateSchedulingSettingsHandler(SchedulingSettingsProvider provider, ISchedulingRepository repository) : ICommandHandler<UpdateSchedulingSettingsCommand, SchedulingSettingsDto>
{
    public async Task<Result<SchedulingSettingsDto>> Handle(UpdateSchedulingSettingsCommand r, CancellationToken cancellationToken)
    {
        var s = await repository.GetSettingsAsync(cancellationToken);
        if (s is null)
        {
            s = await provider.GetAsync(cancellationToken);
            repository.Add(s);
        }

        var updated = s.Update(r.SlotStepMinutes, r.MinAdvanceMinutes, r.MaxDays, r.PendingMinutes, r.CancelHours, r.NoShowLimit);
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return SchedulingMapping.ToDto(s);
    }
}

public sealed record ListProfessionalsQuery : IQuery<IReadOnlyList<ProfessionalDto>>;

internal sealed class ListProfessionalsHandler(ISchedulingRepository repository) : IQueryHandler<ListProfessionalsQuery, IReadOnlyList<ProfessionalDto>>
{
    public async Task<Result<IReadOnlyList<ProfessionalDto>>> Handle(ListProfessionalsQuery r, CancellationToken cancellationToken) =>
        Result.Success<IReadOnlyList<ProfessionalDto>>((await repository.ListProfessionalsAsync(cancellationToken)).OrderBy(p => p.Name).Select(SchedulingMapping.ToDto).ToList());
}

public sealed record SaveProfessionalCommand(Guid? Id, string Name, Guid? UserId, string? Color, decimal CommissionPercent, IReadOnlyList<WorkingHoursDto> Hours, IReadOnlyList<Guid>? ServiceIds, bool IsActive = true, IReadOnlyList<ServiceCommissionDto>? ServiceCommissions = null) : ICommand<ProfessionalDto>;

internal sealed class SaveProfessionalHandler(ISchedulingRepository repository, ITenantContext tenant) : ICommandHandler<SaveProfessionalCommand, ProfessionalDto>
{
    public async Task<Result<ProfessionalDto>> Handle(SaveProfessionalCommand r, CancellationToken cancellationToken)
    {
        List<WorkingHours> hours;
        try
        {
            hours = SchedulingMapping.Hours(r.Hours);
        }
        catch (FormatException)
        {
            return SchedulingErrors.InvalidHours;
        }

        Professional p;
        if (r.Id is { } id)
        {
            p = (await repository.ListProfessionalsAsync(cancellationToken)).FirstOrDefault(x => x.Id == id)!;
            if (p is null)
            {
                return SchedulingErrors.NotFound;
            }

            var updated = p.Update(r.Name, r.UserId, r.Color, r.CommissionPercent, hours, r.ServiceIds ?? [], r.IsActive);
            if (updated.IsFailure)
            {
                return updated.Error;
            }
        }
        else
        {
            var created = Professional.Create(tenant.RequireTenantId(), r.Name, r.UserId, r.Color, r.CommissionPercent, hours, r.ServiceIds ?? [], r.IsActive);
            if (created.IsFailure)
            {
                return created.Error;
            }

            p = created.Value;
            repository.Add(p);
        }

        // null mantém as regras por serviço; lista (mesmo vazia) substitui.
        if (r.ServiceCommissions is not null)
        {
            var rules = p.SetServiceCommissions(r.ServiceCommissions.Select(c => new ServiceCommission(c.ServiceItemId, c.Percent)));
            if (rules.IsFailure)
            {
                return rules.Error;
            }
        }

        await repository.SaveChangesAsync(cancellationToken);
        return SchedulingMapping.ToDto(p);
    }
}

public sealed record ListBookableServicesQuery : IQuery<IReadOnlyList<BookableServiceDto>>;

internal sealed class ListBookableServicesHandler(ISchedulingRepository repository, ICatalogQueries catalog, ICatalogMenu menu) : IQueryHandler<ListBookableServicesQuery, IReadOnlyList<BookableServiceDto>>
{
    public async Task<Result<IReadOnlyList<BookableServiceDto>>> Handle(ListBookableServicesQuery r, CancellationToken cancellationToken)
    {
        var services = await repository.ListServicesAsync(cancellationToken);
        var items = (await catalog.GetCostsAsync(services.Select(s => s.ItemId), cancellationToken)).ToDictionary(i => i.ItemId);
        var variants = (await menu.GetMenuAsync(SalesChannels.Scheduling, cancellationToken)).Items.ToDictionary(i => i.Id, i => i.Variants);
        IReadOnlyList<ServiceVariantDto> VariantsOf(BookableService s) =>
            variants.TryGetValue(s.ItemId, out var list)
                ? list.Where(v => v.Available).Select(v => new ServiceVariantDto(v.Id, v.Label, v.Price, s.VariantDurations.FirstOrDefault(d => d.VariantId == v.Id)?.Minutes ?? s.DurationMinutes)).ToList()
                : [];
        IReadOnlyList<BookableServiceDto> list = services.Where(s => items.ContainsKey(s.ItemId))
            .Select(s => new BookableServiceDto(s.Id, s.ItemId, items[s.ItemId].Name, items[s.ItemId].Price, s.DurationMinutes, s.BufferMinutes, s.DepositPercent, s.OnlineBooking, s.Durations.Select(d => new ServiceDurationDto(d.ProfessionalId, d.Minutes)).ToList(), s.AtHome, s.TravelMinutes, s.ResourceIds, VariantsOf(s)))
            .OrderBy(s => s.Name).ToList();
        return Result.Success(list);
    }
}

/// <summary>Cria ou atualiza as regras de agenda de um serviço do catálogo (upsert pelo item).</summary>
public sealed record SaveBookableServiceCommand(Guid ItemId, int DurationMinutes, int BufferMinutes, decimal DepositPercent, bool OnlineBooking, IReadOnlyList<ServiceDurationDto>? Durations, bool AtHome = false, int TravelMinutes = 0, IReadOnlyList<Guid>? ResourceIds = null, IReadOnlyList<VariantDurationDto>? VariantDurations = null) : ICommand<BookableServiceDto>;

internal sealed class SaveBookableServiceHandler(ISchedulingRepository repository, ICatalogQueries catalog, ITenantContext tenant) : ICommandHandler<SaveBookableServiceCommand, BookableServiceDto>
{
    public async Task<Result<BookableServiceDto>> Handle(SaveBookableServiceCommand r, CancellationToken cancellationToken)
    {
        var item = (await catalog.GetCostsAsync([r.ItemId], cancellationToken)).FirstOrDefault();
        if (item is null)
        {
            return SchedulingErrors.NotFound;
        }

        var durations = (r.Durations ?? []).Select(d => new ServiceDuration(d.ProfessionalId, d.Minutes)).ToList();
        if (r.ResourceIds is { Count: > 0 } wanted)
        {
            var known = (await repository.ListResourcesAsync(cancellationToken)).Select(x => x.Id).ToHashSet();
            if (wanted.Any(id => !known.Contains(id)))
            {
                return SchedulingErrors.NotFound;
            }
        }

        var service = (await repository.ListServicesAsync(cancellationToken)).FirstOrDefault(s => s.ItemId == r.ItemId);
        if (service is null)
        {
            var created = BookableService.Create(tenant.RequireTenantId(), r.ItemId, r.DurationMinutes, r.BufferMinutes, r.DepositPercent, r.OnlineBooking, durations, r.AtHome, r.TravelMinutes);
            if (created.IsFailure)
            {
                return created.Error;
            }

            service = created.Value;
            repository.Add(service);
        }
        else
        {
            var updated = service.Update(r.DurationMinutes, r.BufferMinutes, r.DepositPercent, r.OnlineBooking, durations, r.AtHome, r.TravelMinutes);
            if (updated.IsFailure)
            {
                return updated.Error;
            }
        }

        // null mantém os recursos atuais; lista (mesmo vazia) substitui.
        if (r.ResourceIds is not null)
        {
            service.SetResources(r.ResourceIds);
        }

        if (r.VariantDurations is not null)
        {
            var set = service.SetVariantDurations(r.VariantDurations.Select(d => new VariantDuration(d.VariantId, d.Minutes)));
            if (set.IsFailure)
            {
                return set.Error;
            }
        }

        await repository.SaveChangesAsync(cancellationToken);
        return new BookableServiceDto(service.Id, service.ItemId, item.Name, item.Price, service.DurationMinutes, service.BufferMinutes, service.DepositPercent, service.OnlineBooking, durations.Select(d => new ServiceDurationDto(d.ProfessionalId, d.Minutes)).ToList(), service.AtHome, service.TravelMinutes, service.ResourceIds, []);
    }
}

public sealed record ListResourcesQuery : IQuery<IReadOnlyList<ResourceDto>>;

internal sealed class ListResourcesHandler(ISchedulingRepository repository) : IQueryHandler<ListResourcesQuery, IReadOnlyList<ResourceDto>>
{
    public async Task<Result<IReadOnlyList<ResourceDto>>> Handle(ListResourcesQuery r, CancellationToken cancellationToken) =>
        Result.Success<IReadOnlyList<ResourceDto>>((await repository.ListResourcesAsync(cancellationToken)).OrderBy(x => x.Name).Select(SchedulingMapping.ToDto).ToList());
}

/// <summary>Cria (Id nulo) ou atualiza sala/equipamento.</summary>
public sealed record SaveResourceCommand(Guid? Id, string Name, string Kind, bool IsActive = true) : ICommand<ResourceDto>;

internal sealed class SaveResourceHandler(ISchedulingRepository repository, ITenantContext tenant) : ICommandHandler<SaveResourceCommand, ResourceDto>
{
    public async Task<Result<ResourceDto>> Handle(SaveResourceCommand r, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<ResourceKind>(r.Kind, ignoreCase: true, out var kind) || !Enum.IsDefined(kind))
        {
            return SchedulingErrors.InvalidResource;
        }

        Resource resource;
        if (r.Id is { } id)
        {
            var found = (await repository.ListResourcesAsync(cancellationToken)).FirstOrDefault(x => x.Id == id);
            if (found is null)
            {
                return SchedulingErrors.NotFound;
            }

            var updated = found.Update(r.Name, kind, r.IsActive);
            if (updated.IsFailure)
            {
                return updated.Error;
            }

            resource = found;
        }
        else
        {
            var created = Resource.Create(tenant.RequireTenantId(), r.Name, kind);
            if (created.IsFailure)
            {
                return created.Error;
            }

            resource = created.Value;
            repository.Add(resource);
        }

        await repository.SaveChangesAsync(cancellationToken);
        return SchedulingMapping.ToDto(resource);
    }
}

public sealed record ListBlocksQuery(DateTimeOffset From, DateTimeOffset To) : IQuery<IReadOnlyList<ScheduleBlockDto>>;

internal sealed class ListBlocksHandler(ISchedulingRepository repository) : IQueryHandler<ListBlocksQuery, IReadOnlyList<ScheduleBlockDto>>
{
    public async Task<Result<IReadOnlyList<ScheduleBlockDto>>> Handle(ListBlocksQuery r, CancellationToken cancellationToken) =>
        Result.Success<IReadOnlyList<ScheduleBlockDto>>((await repository.ListBlocksAsync(r.From, r.To, cancellationToken)).Select(b => new ScheduleBlockDto(b.Id, b.ProfessionalId, b.StartAt, b.EndAt, b.Reason)).ToList());
}

public sealed record CreateBlockCommand(Guid ProfessionalId, DateTimeOffset StartAt, DateTimeOffset EndAt, string? Reason) : ICommand<ScheduleBlockDto>;

internal sealed class CreateBlockHandler(ISchedulingRepository repository, ITenantContext tenant) : ICommandHandler<CreateBlockCommand, ScheduleBlockDto>
{
    public async Task<Result<ScheduleBlockDto>> Handle(CreateBlockCommand r, CancellationToken cancellationToken)
    {
        if ((await repository.ListProfessionalsAsync(cancellationToken)).All(p => p.Id != r.ProfessionalId))
        {
            return SchedulingErrors.NotFound;
        }

        var block = ScheduleBlock.Create(tenant.RequireTenantId(), r.ProfessionalId, r.StartAt, r.EndAt, r.Reason);
        if (block.IsFailure)
        {
            return block.Error;
        }

        repository.Add(block.Value);
        await repository.SaveChangesAsync(cancellationToken);
        return new ScheduleBlockDto(block.Value.Id, block.Value.ProfessionalId, block.Value.StartAt, block.Value.EndAt, block.Value.Reason);
    }
}

public sealed record DeleteBlockCommand(Guid Id) : ICommand;

internal sealed class DeleteBlockHandler(ISchedulingRepository repository) : ICommandHandler<DeleteBlockCommand>
{
    public async Task<Result> Handle(DeleteBlockCommand r, CancellationToken cancellationToken)
    {
        var block = await repository.GetBlockAsync(r.Id, cancellationToken);
        if (block is null)
        {
            return SchedulingErrors.NotFound;
        }

        repository.Remove(block);
        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

// ============================================================
// Agenda e agendamentos (F9-BE-03/04/05/07/08)
// ============================================================

public sealed record GetSlotsQuery(Guid ServiceItemId, Guid? ProfessionalId, DateOnly Date, bool Online, Guid? VariantId = null) : IQuery<IReadOnlyList<SlotDto>>;

internal sealed class GetSlotsHandler(ISchedulingRepository repository, SlotFinder finder) : IQueryHandler<GetSlotsQuery, IReadOnlyList<SlotDto>>
{
    public async Task<Result<IReadOnlyList<SlotDto>>> Handle(GetSlotsQuery r, CancellationToken cancellationToken)
    {
        var service = (await repository.ListServicesAsync(cancellationToken)).FirstOrDefault(s => s.ItemId == r.ServiceItemId);
        if (service is null || (r.Online && !service.OnlineBooking))
        {
            return SchedulingErrors.ServiceUnavailable;
        }

        return Result.Success(await finder.FindAsync(service, r.ProfessionalId, r.Date, r.Online, cancellationToken, null, r.VariantId));
    }
}

public sealed record GetCalendarQuery(DateTimeOffset From, DateTimeOffset To, Guid? ProfessionalId) : IQuery<IReadOnlyList<AppointmentDto>>;

internal sealed class GetCalendarHandler(ISchedulingRepository repository, IClock clock) : IQueryHandler<GetCalendarQuery, IReadOnlyList<AppointmentDto>>
{
    public async Task<Result<IReadOnlyList<AppointmentDto>>> Handle(GetCalendarQuery r, CancellationToken cancellationToken)
    {
        await repository.ExpirePendingAsync(clock.UtcNow, cancellationToken);
        var to = r.To > r.From.AddDays(62) ? r.From.AddDays(62) : r.To;
        IReadOnlyList<AppointmentDto> list = (await repository.ListAppointmentsAsync(r.From, to, cancellationToken))
            .Where(a => r.ProfessionalId is null || a.ProfessionalId == r.ProfessionalId)
            .OrderBy(a => a.StartAt).Select(SchedulingMapping.ToDto).ToList();
        return Result.Success(list);
    }
}

public sealed record GetAppointmentQuery(Guid Id) : IQuery<AppointmentDto>;

internal sealed class GetAppointmentHandler(ISchedulingRepository repository) : IQueryHandler<GetAppointmentQuery, AppointmentDto>
{
    public async Task<Result<AppointmentDto>> Handle(GetAppointmentQuery r, CancellationToken cancellationToken)
    {
        var a = await repository.GetAppointmentAsync(r.Id, cancellationToken);
        return a is null ? SchedulingErrors.NotFound : SchedulingMapping.ToDto(a);
    }
}

/// <summary>Novo agendamento pela recepção (encaixe só com permissão — RN-SCH-01).</summary>
public sealed record CreateAppointmentCommand(Guid ServiceItemId, Guid? ProfessionalId, DateTimeOffset StartAt, string CustomerName, string CustomerPhone, Guid? CustomerId, string? Notes, bool Overbook = false, string? Address = null, Guid? VariantId = null) : ICommand<AppointmentDto>;

internal sealed class CreateAppointmentHandler(Booker booker, ICurrentUser user) : ICommandHandler<CreateAppointmentCommand, AppointmentDto>
{
    public async Task<Result<AppointmentDto>> Handle(CreateAppointmentCommand r, CancellationToken cancellationToken)
    {
        if (r.Overbook && (!user.HasPermission(SchedulingPermissions.AppointmentsOverbook) || r.ProfessionalId is null))
        {
            return Error.Forbidden("scheduling.overbook_forbidden", "Encaixe precisa de permissão e de um profissional escolhido.");
        }

        var booked = await booker.BookAsync(r.ServiceItemId, r.ProfessionalId, r.StartAt, r.CustomerName, r.CustomerPhone, r.CustomerId, r.Notes, online: false, r.Overbook, cancellationToken, r.Address, r.VariantId);
        return booked.IsFailure ? booked.Error : SchedulingMapping.ToDto(booked.Value);
    }
}

public sealed record RescheduleAppointmentCommand(Guid Id, Guid? ProfessionalId, DateTimeOffset StartAt) : ICommand<AppointmentDto>;

internal sealed class RescheduleAppointmentHandler(ISchedulingRepository repository, SlotFinder finder, IClock clock) : ICommandHandler<RescheduleAppointmentCommand, AppointmentDto>
{
    public async Task<Result<AppointmentDto>> Handle(RescheduleAppointmentCommand r, CancellationToken cancellationToken)
    {
        var a = await repository.GetAppointmentAsync(r.Id, cancellationToken);
        var service = a is null ? null : (await repository.ListServicesAsync(cancellationToken)).FirstOrDefault(s => s.ItemId == a.ServiceItemId);
        if (a is null || service is null)
        {
            return SchedulingErrors.NotFound;
        }

        var professional = r.ProfessionalId ?? a.ProfessionalId;
        var date = DateOnly.FromDateTime(SchedulingSettings.ToLocal(r.StartAt));
        var free = (await finder.FindAsync(service, professional, date, online: false, cancellationToken, a.Id, a.VariantId)).Any(s => s.Start == r.StartAt && s.ProfessionalIds.Contains(professional));
        if (!free)
        {
            return SchedulingErrors.SlotTaken;
        }

        Guid? resourceId = null;
        if (ResourcePicker.Needs(service))
        {
            var end = r.StartAt.AddMinutes(service.DurationFor(professional, a.VariantId) + service.GapMinutes);
            var around = await repository.ListAppointmentsAsync(r.StartAt.AddHours(-12), end, cancellationToken);
            resourceId = ResourcePicker.Pick(service, await repository.ListResourcesAsync(cancellationToken), around, r.StartAt, end, a.Id);
            if (resourceId is null)
            {
                return SchedulingErrors.ResourceBusy;
            }
        }

        var moved = a.Reschedule(professional, r.StartAt, service.DurationFor(professional, a.VariantId), service.GapMinutes, clock.UtcNow, resourceId);
        if (moved.IsFailure)
        {
            return moved.Error;
        }

        if (!await repository.TrySaveAsync(cancellationToken))
        {
            return SchedulingErrors.SlotTaken;
        }

        return SchedulingMapping.ToDto(a);
    }
}

/// <summary>Muda a etapa: confirm, check-in, start, no-show, cancel, pay-deposit.</summary>
public sealed record ChangeAppointmentStatusCommand(Guid Id, string Action, string? Reason) : ICommand<AppointmentDto>;

internal sealed class ChangeAppointmentStatusHandler(ISchedulingRepository repository, WaitlistNotifier waitlist, IClock clock) : ICommandHandler<ChangeAppointmentStatusCommand, AppointmentDto>
{
    public async Task<Result<AppointmentDto>> Handle(ChangeAppointmentStatusCommand r, CancellationToken cancellationToken)
    {
        var a = await repository.GetAppointmentAsync(r.Id, cancellationToken);
        if (a is null)
        {
            return SchedulingErrors.NotFound;
        }

        var now = clock.UtcNow;
        var result = r.Action switch
        {
            "confirm" => a.Confirm(now),
            "check-in" => a.CheckIn(now),
            "start" => a.Start(now),
            "no-show" => a.MarkNoShow(now),
            "cancel" => a.Cancel(r.Reason, now),
            "pay-deposit" => a.PayDeposit(now),
            _ => SchedulingErrors.InvalidTransition,
        };
        if (result.IsFailure)
        {
            return result.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        if (r.Action is "cancel" or "no-show")
        {
            // F9-BE-06: horário liberado → avisa a lista de espera do dia.
            await waitlist.NotifyAsync(DateOnly.FromDateTime(SchedulingSettings.ToLocal(a.StartAt)), cancellationToken);
        }

        return SchedulingMapping.ToDto(a);
    }
}

public sealed record CompletePayment(string Method, decimal Amount, decimal? Received, string? Reference);

/// <summary>
/// Conclui (F9-BE-07): com pacote que cobre o serviço, consome 1 sessão sem cobrar (CA-SCH-04); senão gera a venda
/// (canal Agendamento) com os pagamentos e lança a comissão do profissional (CA-SCH-06). O sinal pago entra como pagamento.
/// </summary>
public sealed record CompleteAppointmentCommand(Guid Id, bool UsePackage, IReadOnlyList<CompletePayment>? Payments) : ICommand<AppointmentDto>;

internal sealed class CompleteAppointmentHandler(ISchedulingRepository repository, ISalesTableService sales, ITenantContext tenant, IClock clock) : ICommandHandler<CompleteAppointmentCommand, AppointmentDto>
{
    public async Task<Result<AppointmentDto>> Handle(CompleteAppointmentCommand r, CancellationToken cancellationToken)
    {
        var a = await repository.GetAppointmentAsync(r.Id, cancellationToken);
        if (a is null)
        {
            return SchedulingErrors.NotFound;
        }

        var now = clock.UtcNow;
        if (r.UsePackage)
        {
            var today = DateOnly.FromDateTime(SchedulingSettings.ToLocal(now));
            var package = (await repository.ListPackagesAsync(a.CustomerPhone, cancellationToken)).Where(p => p.Covers(a.ServiceItemId, today)).OrderBy(p => p.ExpiresOn ?? DateOnly.MaxValue).FirstOrDefault();
            if (package is null)
            {
                return Error.Validation("scheduling.no_package", "O cliente não tem pacote com saldo para este serviço.");
            }

            var done = a.Complete(null, package.Id, now);
            if (done.IsFailure)
            {
                return done.Error;
            }

            package.Consume();
            await repository.SaveChangesAsync(cancellationToken);
            return SchedulingMapping.ToDto(a);
        }

        var payments = (r.Payments ?? []).Select(p => new PosPaymentRequest(p.Method, p.Amount, p.Received, p.Reference)).ToList();
        if (a.DepositPaid && a.Deposit > 0)
        {
            payments.Insert(0, new PosPaymentRequest("Pix", a.Deposit, null, "Sinal da reserva"));
        }

        var professional = (await repository.ListProfessionalsAsync(cancellationToken)).FirstOrDefault(p => p.Id == a.ProfessionalId);
        var closed = await sales.CloseAsync(new TableCloseRequest(
            $"Agendamento {a.ServiceName}", a.CustomerId, a.CustomerName,
            [new StorefrontOrderLineDraft(a.ServiceItemId, a.VariantId, 1m)], 0m, 0m, payments,
            professional is null ? null : $"com {professional.Name}", "Appointment"), cancellationToken);
        if (closed.IsFailure)
        {
            return closed.Error;
        }

        var completed = a.Complete(closed.Value.OrderId, null, now);
        if (completed.IsFailure)
        {
            return completed.Error;
        }

        // Regra do serviço para o profissional, senão o percentual dele (F9-BE-08).
        if (professional is not null && professional.CommissionFor(a.ServiceItemId) is > 0 and var percent)
        {
            repository.Add(CommissionEntry.Create(tenant.RequireTenantId(), professional.Id, a.Id, $"{a.ServiceName} · {a.CustomerName}", closed.Value.Total, percent, now));
        }

        await repository.SaveChangesAsync(cancellationToken);
        return SchedulingMapping.ToDto(a);
    }
}

public sealed record ListPackagesQuery(string? Phone) : IQuery<IReadOnlyList<PackageBalanceDto>>;

internal sealed class ListPackagesHandler(ISchedulingRepository repository) : IQueryHandler<ListPackagesQuery, IReadOnlyList<PackageBalanceDto>>
{
    public async Task<Result<IReadOnlyList<PackageBalanceDto>>> Handle(ListPackagesQuery r, CancellationToken cancellationToken)
    {
        var phone = r.Phone is null ? null : new string(r.Phone.Where(char.IsDigit).ToArray());
        return Result.Success<IReadOnlyList<PackageBalanceDto>>((await repository.ListPackagesAsync(phone, cancellationToken)).Select(SchedulingMapping.ToDto).ToList());
    }
}

public sealed record CreatePackageCommand(string CustomerName, string CustomerPhone, Guid ServiceItemId, string Name, int Total, int Used, DateOnly? ExpiresOn) : ICommand<PackageBalanceDto>;

internal sealed class CreatePackageHandler(ISchedulingRepository repository, ICatalogQueries catalog, ITenantContext tenant) : ICommandHandler<CreatePackageCommand, PackageBalanceDto>
{
    public async Task<Result<PackageBalanceDto>> Handle(CreatePackageCommand r, CancellationToken cancellationToken)
    {
        if ((await catalog.GetCostsAsync([r.ServiceItemId], cancellationToken)).Count == 0)
        {
            return SchedulingErrors.NotFound;
        }

        var created = PackageBalance.Create(tenant.RequireTenantId(), r.CustomerName, r.CustomerPhone, r.ServiceItemId, r.Name, r.Total, r.Used, r.ExpiresOn);
        if (created.IsFailure)
        {
            return created.Error;
        }

        repository.Add(created.Value);
        await repository.SaveChangesAsync(cancellationToken);
        return SchedulingMapping.ToDto(created.Value);
    }
}

public sealed record GetCommissionStatementQuery(Guid? ProfessionalId, DateOnly From, DateOnly To) : IQuery<CommissionStatementDto>;

internal sealed class GetCommissionStatementHandler(ISchedulingRepository repository) : IQueryHandler<GetCommissionStatementQuery, CommissionStatementDto>
{
    public async Task<Result<CommissionStatementDto>> Handle(GetCommissionStatementQuery r, CancellationToken cancellationToken)
    {
        var from = SchedulingSettings.FromLocal(r.From.ToDateTime(TimeOnly.MinValue));
        var to = SchedulingSettings.FromLocal(r.To.AddDays(1).ToDateTime(TimeOnly.MinValue));
        var entries = (await repository.ListCommissionsAsync(r.ProfessionalId, from, to, cancellationToken)).OrderBy(e => e.At).ToList();
        return new CommissionStatementDto(r.From, r.To, entries.Sum(e => e.Amount), entries.Select(SchedulingMapping.ToDto).ToList());
    }
}

/// <summary>
/// Fecha as comissões em aberto do profissional no período (F9-BE-08): cada lançamento entra em um único fechamento e o
/// Financeiro cria a conta a pagar pelo evento de integração (outbox, mesma transação).
/// </summary>
public sealed record CloseCommissionsCommand(Guid ProfessionalId, DateOnly From, DateOnly To, DateOnly? DueDate) : ICommand<CommissionClosingDto>;

internal sealed class CloseCommissionsHandler(ISchedulingRepository repository, Orbe.Application.Events.IEventBus bus, ITenantContext tenant, IClock clock) : ICommandHandler<CloseCommissionsCommand, CommissionClosingDto>
{
    public async Task<Result<CommissionClosingDto>> Handle(CloseCommissionsCommand r, CancellationToken cancellationToken)
    {
        var professional = (await repository.ListProfessionalsAsync(cancellationToken)).FirstOrDefault(p => p.Id == r.ProfessionalId);
        if (professional is null)
        {
            return SchedulingErrors.NotFound;
        }

        if (r.To < r.From || r.To.DayNumber - r.From.DayNumber > 92)
        {
            return Error.Validation("scheduling.invalid_period", "Período de até 3 meses.");
        }

        var from = SchedulingSettings.FromLocal(r.From.ToDateTime(TimeOnly.MinValue));
        var to = SchedulingSettings.FromLocal(r.To.AddDays(1).ToDateTime(TimeOnly.MinValue));
        var open = (await repository.ListCommissionsAsync(professional.Id, from, to, cancellationToken)).Where(e => e.ClosingId is null).ToList();
        if (open.Count == 0)
        {
            return SchedulingErrors.NothingToClose;
        }

        var today = DateOnly.FromDateTime(SchedulingSettings.ToLocal(clock.UtcNow));
        var closing = CommissionClosing.Create(tenant.RequireTenantId(), professional, r.From, r.To, open, r.DueDate ?? today.AddDays(5), clock.UtcNow);
        repository.Add(closing);
        bus.Publish(new Contracts.CommissionsClosedIntegrationEvent(closing.TenantId, closing.Id, professional.Id, professional.Name, closing.Total, closing.From, closing.To, closing.DueDate));
        await repository.SaveChangesAsync(cancellationToken);
        return SchedulingMapping.ToDto(closing);
    }
}

public sealed record ListCommissionClosingsQuery(Guid? ProfessionalId) : IQuery<IReadOnlyList<CommissionClosingDto>>;

internal sealed class ListCommissionClosingsHandler(ISchedulingRepository repository) : IQueryHandler<ListCommissionClosingsQuery, IReadOnlyList<CommissionClosingDto>>
{
    public async Task<Result<IReadOnlyList<CommissionClosingDto>>> Handle(ListCommissionClosingsQuery r, CancellationToken cancellationToken) =>
        Result.Success<IReadOnlyList<CommissionClosingDto>>((await repository.ListClosingsAsync(r.ProfessionalId, cancellationToken)).OrderByDescending(c => c.ClosedAt).Select(SchedulingMapping.ToDto).ToList());
}

// ============================================================
// Agendamento online (F9-FE-04) — público, empresa pelo domínio
// ============================================================

public sealed record GetPublicBookingServicesQuery : IQuery<IReadOnlyList<PublicBookingServiceDto>>;

internal sealed class GetPublicBookingServicesHandler(IDispatcher dispatcher, ITenantContext tenant) : IQueryHandler<GetPublicBookingServicesQuery, IReadOnlyList<PublicBookingServiceDto>>
{
    public async Task<Result<IReadOnlyList<PublicBookingServiceDto>>> Handle(GetPublicBookingServicesQuery r, CancellationToken cancellationToken)
    {
        if (!tenant.HasTenant)
        {
            return SchedulingErrors.NotFound;
        }

        var all = await dispatcher.Send(new ListBookableServicesQuery(), cancellationToken);
        return all.IsFailure ? all.Error : Result.Success<IReadOnlyList<PublicBookingServiceDto>>(all.Value.Where(s => s.OnlineBooking).Select(s => new PublicBookingServiceDto(s.ItemId, s.Name, s.Price, s.DurationMinutes, s.DepositPercent, s.AtHome, s.Variants)).ToList());
    }
}

public sealed record GetPublicProfessionalsQuery(Guid ServiceItemId) : IQuery<IReadOnlyList<PublicProfessionalDto>>;

internal sealed class GetPublicProfessionalsHandler(ISchedulingRepository repository) : IQueryHandler<GetPublicProfessionalsQuery, IReadOnlyList<PublicProfessionalDto>>
{
    public async Task<Result<IReadOnlyList<PublicProfessionalDto>>> Handle(GetPublicProfessionalsQuery r, CancellationToken cancellationToken) =>
        Result.Success<IReadOnlyList<PublicProfessionalDto>>((await repository.ListProfessionalsAsync(cancellationToken)).Where(p => p.Performs(r.ServiceItemId)).OrderBy(p => p.Name).Select(p => new PublicProfessionalDto(p.Id, p.Name)).ToList());
}

public sealed record PlacePublicAppointmentCommand(Guid ServiceItemId, Guid? ProfessionalId, DateTimeOffset StartAt, string CustomerName, string CustomerPhone, string? Notes, string? Address = null, Guid? VariantId = null) : ICommand<PublicAppointmentDto>;

internal sealed class PlacePublicAppointmentHandler(Booker booker, IDispatcher dispatcher) : ICommandHandler<PlacePublicAppointmentCommand, PublicAppointmentDto>
{
    public async Task<Result<PublicAppointmentDto>> Handle(PlacePublicAppointmentCommand r, CancellationToken cancellationToken)
    {
        var booked = await booker.BookAsync(r.ServiceItemId, r.ProfessionalId, r.StartAt, r.CustomerName, r.CustomerPhone, null, r.Notes, online: true, overbook: false, cancellationToken, r.Address, r.VariantId);
        return booked.IsFailure ? booked.Error : await dispatcher.Send(new GetPublicAppointmentQuery(booked.Value.Token), cancellationToken);
    }
}

public sealed record GetPublicAppointmentQuery(string Token) : IQuery<PublicAppointmentDto>;

internal sealed class GetPublicAppointmentHandler(ISchedulingRepository repository, SchedulingSettingsProvider settings, IClock clock) : IQueryHandler<GetPublicAppointmentQuery, PublicAppointmentDto>
{
    public async Task<Result<PublicAppointmentDto>> Handle(GetPublicAppointmentQuery r, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(r.Token) || r.Token.Length != 32)
        {
            return SchedulingErrors.NotFound;
        }

        await repository.ExpirePendingAsync(clock.UtcNow, cancellationToken);
        var a = await repository.GetAppointmentByTokenAsync(r.Token.ToLowerInvariant(), cancellationToken);
        if (a is null)
        {
            return SchedulingErrors.NotFound;
        }

        var s = await settings.GetAsync(cancellationToken);
        var professional = (await repository.ListProfessionalsAsync(cancellationToken)).FirstOrDefault(p => p.Id == a.ProfessionalId)?.Name ?? string.Empty;
        var canCancel = a.Status is AppointmentStatus.Pending or AppointmentStatus.Scheduled or AppointmentStatus.Confirmed && a.StartAt - clock.UtcNow >= TimeSpan.FromHours(s.CancelHours);
        return new PublicAppointmentDto(a.Token, a.ServiceName, professional, a.StartAt, a.EndAt, a.Price, a.Deposit, a.DepositPaid, a.ExpiresAt, a.Status.ToString(), canCancel, a.Address, a.ServiceItemId, a.ProfessionalId);
    }
}

/// <summary>
/// Cliente remarca pelo link (F9-FE-04): mesmo profissional, dentro do prazo da política de cancelamento e só em
/// horário que o agendamento online ofereceria (antecedência, janela, sala); a gravação passa pela mesma regra do painel.
/// </summary>
public sealed record PublicRescheduleCommand(string Token, DateTimeOffset StartAt) : ICommand<PublicAppointmentDto>;

internal sealed class PublicRescheduleHandler(ISchedulingRepository repository, SchedulingSettingsProvider settings, SlotFinder finder, IClock clock, IDispatcher dispatcher) : ICommandHandler<PublicRescheduleCommand, PublicAppointmentDto>
{
    public async Task<Result<PublicAppointmentDto>> Handle(PublicRescheduleCommand r, CancellationToken cancellationToken)
    {
        var a = string.IsNullOrWhiteSpace(r.Token) || r.Token.Length != 32 ? null : await repository.GetAppointmentByTokenAsync(r.Token.ToLowerInvariant(), cancellationToken);
        var service = a is null ? null : (await repository.ListServicesAsync(cancellationToken)).FirstOrDefault(s => s.ItemId == a.ServiceItemId);
        if (a is null || service is null || !service.OnlineBooking)
        {
            return SchedulingErrors.NotFound;
        }

        if (a.Status is not (AppointmentStatus.Pending or AppointmentStatus.Scheduled or AppointmentStatus.Confirmed))
        {
            return SchedulingErrors.InvalidTransition;
        }

        var s = await settings.GetAsync(cancellationToken);
        if (a.StartAt - clock.UtcNow < TimeSpan.FromHours(s.CancelHours))
        {
            return SchedulingErrors.CancelTooLate;
        }

        var date = DateOnly.FromDateTime(SchedulingSettings.ToLocal(r.StartAt));
        var offered = (await finder.FindAsync(service, a.ProfessionalId, date, online: true, cancellationToken, a.Id, a.VariantId)).Any(x => x.Start == r.StartAt);
        if (!offered)
        {
            return SchedulingErrors.SlotTaken;
        }

        var moved = await dispatcher.Send(new RescheduleAppointmentCommand(a.Id, a.ProfessionalId, r.StartAt), cancellationToken);
        return moved.IsFailure ? moved.Error : await dispatcher.Send(new GetPublicAppointmentQuery(r.Token), cancellationToken);
    }
}

/// <summary>Cliente confirma (CA-SCH-05: botão do lembrete) ou cancela dentro da política (RN-SCH-07) pelo link.</summary>
public sealed record PublicAppointmentActionCommand(string Token, string Action) : ICommand<PublicAppointmentDto>;

internal sealed class PublicAppointmentActionHandler(ISchedulingRepository repository, SchedulingSettingsProvider settings, WaitlistNotifier waitlist, IClock clock, IDispatcher dispatcher) : ICommandHandler<PublicAppointmentActionCommand, PublicAppointmentDto>
{
    public async Task<Result<PublicAppointmentDto>> Handle(PublicAppointmentActionCommand r, CancellationToken cancellationToken)
    {
        var a = string.IsNullOrWhiteSpace(r.Token) || r.Token.Length != 32 ? null : await repository.GetAppointmentByTokenAsync(r.Token.ToLowerInvariant(), cancellationToken);
        if (a is null)
        {
            return SchedulingErrors.NotFound;
        }

        var now = clock.UtcNow;
        Result result;
        if (r.Action == "confirm")
        {
            result = a.Confirm(now);
        }
        else
        {
            var s = await settings.GetAsync(cancellationToken);
            result = a.StartAt - now < TimeSpan.FromHours(s.CancelHours) ? SchedulingErrors.CancelTooLate : a.Cancel("Cancelado pelo cliente", now);
        }

        if (result.IsFailure)
        {
            return result.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        if (r.Action != "confirm")
        {
            await waitlist.NotifyAsync(DateOnly.FromDateTime(SchedulingSettings.ToLocal(a.StartAt)), cancellationToken);
        }

        return await dispatcher.Send(new GetPublicAppointmentQuery(r.Token), cancellationToken);
    }
}
