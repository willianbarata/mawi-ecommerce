using System.Security.Cryptography;
using Mawi.SharedKernel.Domain;
using Mawi.SharedKernel.Results;

namespace Mawi.Modules.Scheduling.Domain;

public sealed record WorkingHours(DayOfWeek Day, TimeOnly Start, TimeOnly End);

public sealed record ServiceDuration(Guid ProfessionalId, int Minutes);

/// <summary>Duração por variação do serviço (RN-SCH-06): porte do pet, tamanho do veículo.</summary>
public sealed record VariantDuration(Guid VariantId, int Minutes);

public sealed record AppointmentStatusChange(AppointmentStatus Status, DateTimeOffset At, string? Note);

public enum AppointmentStatus
{
    /// <summary>Reserva online esperando o sinal (RN-SCH-04: expira em 15 min).</summary>
    Pending = 0,
    Scheduled = 1,
    Confirmed = 2,
    CheckedIn = 3,
    InService = 4,
    Completed = 5,
    Canceled = 6,
    NoShow = 7,
    Expired = 8,
}

/// <summary>Configurações da agenda (uma por empresa).</summary>
public sealed class SchedulingSettings : AggregateRoot<Guid>
{
    public const string TimeZoneId = "America/Sao_Paulo";

    private SchedulingSettings()
    {
    }

    private SchedulingSettings(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    /// <summary>Grade dos horários oferecidos (a cada 10 min, 15 min...).</summary>
    public int SlotStepMinutes { get; private set; } = 10;

    /// <summary>Antecedência mínima para agendar online.</summary>
    public int MinAdvanceMinutes { get; private set; } = 60;

    /// <summary>Janela máxima (até quantos dias à frente).</summary>
    public int MaxDays { get; private set; } = 30;

    /// <summary>RN-SCH-04: minutos para pagar o sinal antes de a reserva expirar.</summary>
    public int PendingMinutes { get; private set; } = 15;

    /// <summary>Cancelamento sem perder o sinal até N horas antes (RN-SCH-07).</summary>
    public int CancelHours { get; private set; } = 4;

    /// <summary>RN-SCH-05: com N faltas, o cliente passa a pagar sinal.</summary>
    public int NoShowLimit { get; private set; } = 2;

    public static SchedulingSettings Default(Guid tenantId) => new(tenantId);

    public static DateTime ToLocal(DateTimeOffset utc) => TimeZoneInfo.ConvertTime(utc, TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId)).DateTime;

    public static DateTimeOffset FromLocal(DateTime local)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId);
        return new DateTimeOffset(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), zone.GetUtcOffset(local)).ToUniversalTime();
    }

    public Result Update(int slotStep, int minAdvance, int maxDays, int pendingMinutes, int cancelHours, int noShowLimit)
    {
        if (slotStep is < 5 or > 120 || minAdvance is < 0 or > 10080 || maxDays is < 1 or > 365 || pendingMinutes is < 5 or > 120 || cancelHours is < 0 or > 168 || noShowLimit is < 0 or > 20)
        {
            return SchedulingErrors.InvalidSettings;
        }

        SlotStepMinutes = slotStep;
        MinAdvanceMinutes = minAdvance;
        MaxDays = maxDays;
        PendingMinutes = pendingMinutes;
        CancelHours = cancelHours;
        NoShowLimit = noShowLimit;
        return Result.Success();
    }
}

public sealed class Professional : AggregateRoot<Guid>
{
    private List<WorkingHours> _hours = [];
    private List<Guid> _serviceIds = [];

    private List<ServiceCommission> _serviceCommissions = [];

    private Professional()
    {
    }

    private Professional(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public string Name { get; private set; } = string.Empty;

    /// <summary>Usuário da equipe (app do profissional), opcional.</summary>
    public Guid? UserId { get; private set; }

    public string? Color { get; private set; }

    public bool IsActive { get; private set; } = true;

    /// <summary>CA-SCH-06: % de comissão sobre o serviço concluído e pago.</summary>
    public decimal CommissionPercent { get; private set; }

    public IReadOnlyList<WorkingHours> Hours => _hours;

    /// <summary>Serviços que atende (vazio = todos).</summary>
    public IReadOnlyList<Guid> ServiceIds => _serviceIds;

    /// <summary>Comissão diferente por serviço (F9-BE-08), ex.: 50% na pigmentação; os demais usam <see cref="CommissionPercent"/>.</summary>
    public IReadOnlyList<ServiceCommission> ServiceCommissions => _serviceCommissions;

    public decimal CommissionFor(Guid serviceItemId) => _serviceCommissions.FirstOrDefault(c => c.ServiceItemId == serviceItemId)?.Percent ?? CommissionPercent;

    public Result SetServiceCommissions(IEnumerable<ServiceCommission> rules)
    {
        var list = rules.DistinctBy(r => r.ServiceItemId).ToList();
        if (list.Any(r => r.Percent is < 0 or > 100))
        {
            return SchedulingErrors.InvalidCommission;
        }

        _serviceCommissions = list.Select(r => r with { Percent = decimal.Round(r.Percent, 2) }).ToList();
        return Result.Success();
    }

    public static Result<Professional> Create(Guid tenantId, string name, Guid? userId, string? color, decimal commission, IReadOnlyList<WorkingHours> hours, IReadOnlyList<Guid> serviceIds, bool isActive)
    {
        var p = new Professional(tenantId);
        var r = p.Update(name, userId, color, commission, hours, serviceIds, isActive);
        return r.IsFailure ? r.Error : p;
    }

    public Result Update(string name, Guid? userId, string? color, decimal commission, IReadOnlyList<WorkingHours> hours, IReadOnlyList<Guid> serviceIds, bool isActive)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 80 || commission is < 0 or > 100)
        {
            return SchedulingErrors.InvalidProfessional;
        }

        if (hours.Any(h => h.End <= h.Start))
        {
            return SchedulingErrors.InvalidHours;
        }

        Name = name.Trim();
        UserId = userId;
        Color = string.IsNullOrWhiteSpace(color) ? null : color.Trim()[..Math.Min(color.Trim().Length, 20)];
        CommissionPercent = decimal.Round(commission, 2);
        _hours = hours.OrderBy(h => h.Day).ThenBy(h => h.Start).ToList();
        _serviceIds = serviceIds.Distinct().ToList();
        IsActive = isActive;
        return Result.Success();
    }

    public bool Performs(Guid serviceItemId) => IsActive && (_serviceIds.Count == 0 || _serviceIds.Contains(serviceItemId));
}

/// <summary>Serviço do catálogo com as regras de agenda: duração, buffer, duração por profissional, sinal (RN-SCH-06).</summary>
public sealed class BookableService : AggregateRoot<Guid>
{
    private List<ServiceDuration> _durations = [];

    private List<Guid> _resourceIds = [];

    private List<VariantDuration> _variantDurations = [];

    private BookableService()
    {
    }

    private BookableService(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public Guid ItemId { get; private set; }

    public int DurationMinutes { get; private set; }

    public int BufferMinutes { get; private set; }

    /// <summary>Sinal na reserva online (0 = sem sinal).</summary>
    public decimal DepositPercent { get; private set; }

    public bool OnlineBooking { get; private set; } = true;

    /// <summary>Atendimento a domicílio (F9-BE-06): exige endereço e reserva o deslocamento depois do atendimento.</summary>
    public bool AtHome { get; private set; }

    public int TravelMinutes { get; private set; }

    /// <summary>Intervalo reservado depois do atendimento: buffer + deslocamento (domicílio).</summary>
    public int GapMinutes => BufferMinutes + (AtHome ? TravelMinutes : 0);

    public IReadOnlyList<ServiceDuration> Durations => _durations;

    /// <summary>Salas/equipamentos aceitos (F9-BE-01): o atendimento ocupa um deles, o que estiver livre. Vazio = não usa recurso.</summary>
    public IReadOnlyList<Guid> ResourceIds => _resourceIds;

    public void SetResources(IEnumerable<Guid> resourceIds) => _resourceIds = resourceIds.Distinct().ToList();

    public static Result<BookableService> Create(Guid tenantId, Guid itemId, int duration, int buffer, decimal deposit, bool online, IReadOnlyList<ServiceDuration> durations, bool atHome = false, int travel = 0)
    {
        var s = new BookableService(tenantId) { ItemId = itemId };
        var r = s.Update(duration, buffer, deposit, online, durations, atHome, travel);
        return r.IsFailure ? r.Error : s;
    }

    public Result Update(int duration, int buffer, decimal deposit, bool online, IReadOnlyList<ServiceDuration> durations, bool atHome = false, int travel = 0)
    {
        if (duration is < 5 or > 1440 || buffer is < 0 or > 240 || deposit is < 0 or > 100 || travel is < 0 or > 240 || durations.Any(d => d.Minutes is < 5 or > 1440))
        {
            return SchedulingErrors.InvalidService;
        }

        AtHome = atHome;
        TravelMinutes = atHome ? travel : 0;

        DurationMinutes = duration;
        BufferMinutes = buffer;
        DepositPercent = decimal.Round(deposit, 2);
        OnlineBooking = online;
        _durations = durations.DistinctBy(d => d.ProfessionalId).ToList();
        return Result.Success();
    }

    /// <summary>RN-SCH-06: júnior 45 min, sênior 30 min.</summary>
    public IReadOnlyList<VariantDuration> VariantDurations => _variantDurations;

    /// <summary>Duração: a da variação (porte/tamanho) vale primeiro; senão a do profissional; senão a do serviço.</summary>
    public int DurationFor(Guid professionalId, Guid? variantId = null) =>
        (variantId is { } v ? _variantDurations.FirstOrDefault(d => d.VariantId == v)?.Minutes : null)
        ?? _durations.FirstOrDefault(d => d.ProfessionalId == professionalId)?.Minutes
        ?? DurationMinutes;

    public Result SetVariantDurations(IEnumerable<VariantDuration> durations)
    {
        var list = durations.DistinctBy(d => d.VariantId).ToList();
        if (list.Any(d => d.Minutes is < 5 or > 1440))
        {
            return SchedulingErrors.InvalidService;
        }

        _variantDurations = list;
        return Result.Success();
    }
}

public enum ResourceKind
{
    Room = 0,
    Equipment = 1,
}

/// <summary>Sala ou equipamento de uso exclusivo (F9-BE-01): um atendimento por vez, garantido pelo banco.</summary>
public sealed class Resource : AggregateRoot<Guid>
{
    private Resource()
    {
    }

    private Resource(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public string Name { get; private set; } = string.Empty;

    public ResourceKind Kind { get; private set; }

    public bool IsActive { get; private set; } = true;

    public static Result<Resource> Create(Guid tenantId, string name, ResourceKind kind)
    {
        var r = new Resource(tenantId);
        var updated = r.Update(name, kind, true);
        return updated.IsFailure ? updated.Error : r;
    }

    public Result Update(string name, ResourceKind kind, bool active)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 80)
        {
            return SchedulingErrors.InvalidResource;
        }

        Name = name.Trim();
        Kind = kind;
        IsActive = active;
        return Result.Success();
    }
}

/// <summary>Bloqueio/folga do profissional (férias, médico, almoço extra).</summary>
public sealed class ScheduleBlock : AggregateRoot<Guid>
{
    private ScheduleBlock()
    {
    }

    private ScheduleBlock(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public Guid ProfessionalId { get; private set; }

    public DateTimeOffset StartAt { get; private set; }

    public DateTimeOffset EndAt { get; private set; }

    public string? Reason { get; private set; }

    public static Result<ScheduleBlock> Create(Guid tenantId, Guid professionalId, DateTimeOffset start, DateTimeOffset end, string? reason) =>
        end <= start
            ? SchedulingErrors.InvalidHours
            : new ScheduleBlock(tenantId) { ProfessionalId = professionalId, StartAt = start, EndAt = end, Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim()[..Math.Min(reason.Trim().Length, 200)] };
}

public sealed class Appointment : AggregateRoot<Guid>
{
    private List<AppointmentStatusChange> _history = [];

    private Appointment()
    {
    }

    private Appointment(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    /// <summary>Link público do cliente (ver, confirmar, cancelar) — 128 bits aleatórios.</summary>
    public string Token { get; private set; } = string.Empty;

    public Guid? CustomerId { get; private set; }

    public string CustomerName { get; private set; } = string.Empty;

    public string CustomerPhone { get; private set; } = string.Empty;

    public Guid ProfessionalId { get; private set; }

    public Guid ServiceItemId { get; private set; }

    /// <summary>Variação escolhida (porte/tamanho): define duração e preço.</summary>
    public Guid? VariantId { get; private set; }

    public string ServiceName { get; private set; } = string.Empty;

    public DateTimeOffset StartAt { get; private set; }

    /// <summary>Fim do serviço (o cliente vê).</summary>
    public DateTimeOffset EndAt { get; private set; }

    /// <summary>Fim com o buffer (o que a agenda ocupa — RN-SCH-03).</summary>
    public DateTimeOffset BlockedUntil { get; private set; }

    public decimal Price { get; private set; }

    public decimal Deposit { get; private set; }

    public bool DepositPaid { get; private set; }

    public DateTimeOffset? ExpiresAt { get; private set; }

    /// <summary>Encaixe autorizado: não entra na restrição de sobreposição.</summary>
    public bool Overbooked { get; private set; }

    public AppointmentStatus Status { get; private set; }

    public string Source { get; private set; } = "panel";

    public string? Notes { get; private set; }

    /// <summary>Endereço do atendimento a domicílio.</summary>
    public string? Address { get; private set; }

    /// <summary>Sala/equipamento ocupado pelo atendimento (F9-BE-01).</summary>
    public Guid? ResourceId { get; private set; }

    /// <summary>Quando o lembrete foi enviado (F9-BE-09): não manda duas vezes.</summary>
    public DateTimeOffset? ReminderSentAt { get; private set; }

    public void MarkReminded(DateTimeOffset now) => ReminderSentAt = now;

    public Guid? OrderId { get; private set; }

    public Guid? PackageBalanceId { get; private set; }

    public IReadOnlyList<AppointmentStatusChange> History => _history;

    public bool Active => Status is not (AppointmentStatus.Canceled or AppointmentStatus.NoShow or AppointmentStatus.Expired);

    public static Result<Appointment> Book(
        Guid tenantId, string customerName, string customerPhone, Guid? customerId, Guid professionalId, Guid serviceItemId, string serviceName,
        DateTimeOffset start, int durationMinutes, int bufferMinutes, decimal price, decimal deposit, int pendingMinutes, bool overbook, string source, string? notes, DateTimeOffset now, string? address = null, Guid? resourceId = null, Guid? variantId = null)
    {
        var phone = new string((customerPhone ?? string.Empty).Where(char.IsDigit).ToArray());
        if (string.IsNullOrWhiteSpace(customerName) || customerName.Trim().Length > 120 || phone.Length is < 10 or > 13)
        {
            return SchedulingErrors.CustomerRequired;
        }

        var pending = deposit > 0;
        var a = new Appointment(tenantId)
        {
            Token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant(),
            CustomerId = customerId,
            CustomerName = customerName.Trim(),
            CustomerPhone = phone,
            ProfessionalId = professionalId,
            ServiceItemId = serviceItemId,
            ServiceName = serviceName,
            StartAt = start,
            EndAt = start.AddMinutes(durationMinutes),
            BlockedUntil = start.AddMinutes(durationMinutes + bufferMinutes),
            Price = price,
            Deposit = deposit,
            ExpiresAt = pending ? now.AddMinutes(pendingMinutes) : null,
            Overbooked = overbook,
            Status = pending ? AppointmentStatus.Pending : AppointmentStatus.Scheduled,
            Source = source,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim()[..Math.Min(notes.Trim().Length, 500)],
            Address = string.IsNullOrWhiteSpace(address) ? null : address.Trim()[..Math.Min(address.Trim().Length, 300)],
            ResourceId = resourceId,
            VariantId = variantId,
        };
        a._history = [new AppointmentStatusChange(a.Status, now, null)];
        return a;
    }

    private void Set(AppointmentStatus status, DateTimeOffset now, string? note)
    {
        Status = status;
        _history = [.. _history, new AppointmentStatusChange(status, now, note)];
    }

    public Result PayDeposit(DateTimeOffset now)
    {
        if (Status != AppointmentStatus.Pending)
        {
            return SchedulingErrors.InvalidTransition;
        }

        DepositPaid = true;
        ExpiresAt = null;
        Set(AppointmentStatus.Scheduled, now, "Sinal pago");
        return Result.Success();
    }

    /// <summary>CA-SCH-05: cliente confirmou (link/WhatsApp).</summary>
    public Result Confirm(DateTimeOffset now) => Move([AppointmentStatus.Scheduled], AppointmentStatus.Confirmed, now, null);

    public Result CheckIn(DateTimeOffset now) => Move([AppointmentStatus.Scheduled, AppointmentStatus.Confirmed], AppointmentStatus.CheckedIn, now, null);

    public Result Start(DateTimeOffset now) => Move([AppointmentStatus.Scheduled, AppointmentStatus.Confirmed, AppointmentStatus.CheckedIn], AppointmentStatus.InService, now, null);

    public Result MarkNoShow(DateTimeOffset now) => Move([AppointmentStatus.Scheduled, AppointmentStatus.Confirmed], AppointmentStatus.NoShow, now, null);

    public Result Cancel(string? reason, DateTimeOffset now) =>
        Move([AppointmentStatus.Pending, AppointmentStatus.Scheduled, AppointmentStatus.Confirmed, AppointmentStatus.CheckedIn], AppointmentStatus.Canceled, now, reason);

    public void Expire(DateTimeOffset now) => Set(AppointmentStatus.Expired, now, "Sinal não pago a tempo");

    public Result Complete(Guid? orderId, Guid? packageBalanceId, DateTimeOffset now)
    {
        var moved = Move([AppointmentStatus.Scheduled, AppointmentStatus.Confirmed, AppointmentStatus.CheckedIn, AppointmentStatus.InService], AppointmentStatus.Completed, now, null);
        if (moved.IsSuccess)
        {
            OrderId = orderId;
            PackageBalanceId = packageBalanceId;
        }

        return moved;
    }

    /// <summary>Remarcar mantém o link, o sinal e o histórico.</summary>
    public Result Reschedule(Guid professionalId, DateTimeOffset start, int durationMinutes, int bufferMinutes, DateTimeOffset now, Guid? resourceId = null)
    {
        if (!Active || Status is AppointmentStatus.Completed or AppointmentStatus.InService)
        {
            return SchedulingErrors.InvalidTransition;
        }

        ProfessionalId = professionalId;
        ResourceId = resourceId;
        StartAt = start;
        EndAt = start.AddMinutes(durationMinutes);
        BlockedUntil = start.AddMinutes(durationMinutes + bufferMinutes);
        _history = [.. _history, new AppointmentStatusChange(Status, now, $"Remarcado para {SchedulingSettings.ToLocal(start):dd/MM HH:mm}")];
        return Result.Success();
    }

    private Result Move(AppointmentStatus[] from, AppointmentStatus to, DateTimeOffset now, string? note)
    {
        if (!from.Contains(Status))
        {
            return SchedulingErrors.InvalidTransition;
        }

        Set(to, now, note);
        return Result.Success();
    }
}

/// <summary>Saldo de pacote de sessões do cliente (CA-SCH-04).</summary>
public sealed class PackageBalance : AggregateRoot<Guid>
{
    private PackageBalance()
    {
    }

    private PackageBalance(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public string CustomerPhone { get; private set; } = string.Empty;

    public string CustomerName { get; private set; } = string.Empty;

    public Guid ServiceItemId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public int Total { get; private set; }

    public int Used { get; private set; }

    public DateOnly? ExpiresOn { get; private set; }

    public int Remaining => Total - Used;

    public static Result<PackageBalance> Create(Guid tenantId, string customerName, string customerPhone, Guid serviceItemId, string name, int total, int used, DateOnly? expiresOn)
    {
        var phone = new string((customerPhone ?? string.Empty).Where(char.IsDigit).ToArray());
        if (phone.Length is < 10 or > 13 || string.IsNullOrWhiteSpace(customerName) || total is < 1 or > 1000 || used < 0 || used > total || string.IsNullOrWhiteSpace(name))
        {
            return SchedulingErrors.InvalidPackage;
        }

        return new PackageBalance(tenantId) { CustomerName = customerName.Trim(), CustomerPhone = phone, ServiceItemId = serviceItemId, Name = name.Trim(), Total = total, Used = used, ExpiresOn = expiresOn };
    }

    public bool Covers(Guid serviceItemId, DateOnly today) => ServiceItemId == serviceItemId && Remaining > 0 && (ExpiresOn is null || ExpiresOn >= today);

    public void Consume() => Used++;
}

/// <summary>Comissão do profissional por atendimento concluído e pago (CA-SCH-06).</summary>
/// <summary>Regra de comissão de um serviço para o profissional.</summary>
public sealed record ServiceCommission(Guid ServiceItemId, decimal Percent);

/// <summary>Fechamento das comissões de um profissional num período (F9-BE-08): vira conta a pagar no Financeiro.</summary>
public sealed class CommissionClosing : AggregateRoot<Guid>
{
    private CommissionClosing()
    {
    }

    private CommissionClosing(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public Guid ProfessionalId { get; private set; }

    public string ProfessionalName { get; private set; } = string.Empty;

    public DateOnly From { get; private set; }

    public DateOnly To { get; private set; }

    public decimal Total { get; private set; }

    public int EntryCount { get; private set; }

    public DateOnly DueDate { get; private set; }

    public DateTimeOffset ClosedAt { get; private set; }

    public static CommissionClosing Create(Guid tenantId, Professional professional, DateOnly from, DateOnly to, IReadOnlyList<CommissionEntry> entries, DateOnly dueDate, DateTimeOffset now)
    {
        var closing = new CommissionClosing(tenantId)
        {
            ProfessionalId = professional.Id,
            ProfessionalName = professional.Name,
            From = from,
            To = to,
            Total = entries.Sum(e => e.Amount),
            EntryCount = entries.Count,
            DueDate = dueDate,
            ClosedAt = now,
        };
        foreach (var entry in entries)
        {
            entry.Close(closing.Id);
        }

        return closing;
    }
}

public sealed class CommissionEntry : AggregateRoot<Guid>
{
    private CommissionEntry()
    {
    }

    private CommissionEntry(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public Guid ProfessionalId { get; private set; }

    public Guid AppointmentId { get; private set; }

    public string Description { get; private set; } = string.Empty;

    public decimal BaseAmount { get; private set; }

    public decimal Percent { get; private set; }

    public decimal Amount { get; private set; }

    public DateTimeOffset At { get; private set; }

    public static CommissionEntry Create(Guid tenantId, Guid professionalId, Guid appointmentId, string description, decimal baseAmount, decimal percent, DateTimeOffset at) =>
        new(tenantId)
        {
            ProfessionalId = professionalId,
            AppointmentId = appointmentId,
            Description = description,
            BaseAmount = baseAmount,
            Percent = percent,
            Amount = decimal.Round(baseAmount * percent / 100m, 2, MidpointRounding.AwayFromZero),
            At = at,
        };

    /// <summary>Fechamento em que a comissão entrou (não entra em outro).</summary>
    public Guid? ClosingId { get; private set; }

    public void Close(Guid closingId) => ClosingId = closingId;
}

/// <summary>
/// Motor de disponibilidade (F9-BE-03 / RN-SCH-03 / CA-SCH-01): horários de início na grade que cabem inteiros (serviço + buffer)
/// dentro do expediente, sem cruzar agendamentos/bloqueios e depois da antecedência mínima.
/// </summary>
public static class SlotEngine
{
    public static IReadOnlyList<DateTimeOffset> Slots(
        DateOnly date,
        IReadOnlyList<WorkingHours> hours,
        IReadOnlyList<(DateTimeOffset Start, DateTimeOffset End)> busy,
        int occupyMinutes,
        int stepMinutes,
        DateTimeOffset earliest)
    {
        var result = new List<DateTimeOffset>();
        foreach (var shift in hours.Where(h => h.Day == date.DayOfWeek))
        {
            var shiftStart = SchedulingSettings.FromLocal(date.ToDateTime(shift.Start));
            var shiftEnd = SchedulingSettings.FromLocal(date.ToDateTime(shift.End));
            for (var start = shiftStart; start.AddMinutes(occupyMinutes) <= shiftEnd; start = start.AddMinutes(stepMinutes))
            {
                var end = start.AddMinutes(occupyMinutes);
                if (start >= earliest && !busy.Any(b => b.Start < end && start < b.End))
                {
                    result.Add(start);
                }
            }
        }

        return result.Distinct().OrderBy(s => s).ToList();
    }
}

public enum WaitlistStatus
{
    Waiting = 0,
    Notified = 1,
    Removed = 2,
}

/// <summary>Cliente que quer um horário num dia lotado: avisado quando abrir vaga (F9-BE-06).</summary>
public sealed class WaitlistEntry : AggregateRoot<Guid>
{
    private WaitlistEntry()
    {
    }

    private WaitlistEntry(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public string CustomerName { get; private set; } = string.Empty;

    public string CustomerPhone { get; private set; } = string.Empty;

    public Guid ServiceItemId { get; private set; }

    public Guid? ProfessionalId { get; private set; }

    public DateOnly Date { get; private set; }

    public WaitlistStatus Status { get; private set; }

    public DateTimeOffset RequestedAt { get; private set; }

    public DateTimeOffset? NotifiedAt { get; private set; }

    public static Result<WaitlistEntry> Create(Guid tenantId, string customerName, string customerPhone, Guid serviceItemId, Guid? professionalId, DateOnly date, DateTimeOffset now)
    {
        var phone = new string((customerPhone ?? string.Empty).Where(char.IsDigit).ToArray());
        if (string.IsNullOrWhiteSpace(customerName) || customerName.Trim().Length > 120 || phone.Length is < 10 or > 13)
        {
            return SchedulingErrors.CustomerRequired;
        }

        return new WaitlistEntry(tenantId) { CustomerName = customerName.Trim(), CustomerPhone = phone, ServiceItemId = serviceItemId, ProfessionalId = professionalId, Date = date, Status = WaitlistStatus.Waiting, RequestedAt = now };
    }

    public void Notify(DateTimeOffset now)
    {
        Status = WaitlistStatus.Notified;
        NotifiedAt = now;
    }

    public void Remove() => Status = WaitlistStatus.Removed;
}

public enum ClassSessionStatus
{
    Scheduled = 0,
    Canceled = 1,
}

public enum ClassBookingStatus
{
    Booked = 0,
    Waitlisted = 1,
    CheckedIn = 2,
    Canceled = 3,
}

/// <summary>
/// Aula coletiva (F9-BE-11): horário com instrutor e capacidade. <see cref="BookedCount"/> é o contador de vagas
/// ocupadas; a concorrência otimista (xmin) da própria aula impede passar da capacidade com reservas simultâneas.
/// </summary>
public sealed class ClassSession : AggregateRoot<Guid>
{
    private ClassSession()
    {
    }

    private ClassSession(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public Guid ServiceItemId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public Guid ProfessionalId { get; private set; }

    public Guid? ResourceId { get; private set; }

    public DateTimeOffset StartAt { get; private set; }

    public DateTimeOffset EndAt { get; private set; }

    public int Capacity { get; private set; }

    public int BookedCount { get; private set; }

    public ClassSessionStatus Status { get; private set; }

    public int SpotsLeft => Math.Max(0, Capacity - BookedCount);

    public static Result<ClassSession> Create(Guid tenantId, Guid serviceItemId, string name, Guid professionalId, Guid? resourceId, DateTimeOffset start, int durationMinutes, int capacity)
    {
        if (capacity is < 1 or > 500 || durationMinutes is < 10 or > 600 || string.IsNullOrWhiteSpace(name))
        {
            return SchedulingErrors.InvalidClass;
        }

        return new ClassSession(tenantId)
        {
            ServiceItemId = serviceItemId,
            Name = name.Trim()[..Math.Min(name.Trim().Length, 200)],
            ProfessionalId = professionalId,
            ResourceId = resourceId,
            StartAt = start,
            EndAt = start.AddMinutes(durationMinutes),
            Capacity = capacity,
            Status = ClassSessionStatus.Scheduled,
        };
    }

    /// <summary>Ocupa uma vaga se houver; false = lotada (vai para a lista de espera).</summary>
    public bool TakeSpot()
    {
        if (Status != ClassSessionStatus.Scheduled || BookedCount >= Capacity)
        {
            return false;
        }

        BookedCount++;
        return true;
    }

    public void ReleaseSpot() => BookedCount = Math.Max(0, BookedCount - 1);

    public Result Cancel()
    {
        if (Status == ClassSessionStatus.Canceled)
        {
            return SchedulingErrors.InvalidTransition;
        }

        Status = ClassSessionStatus.Canceled;
        return Result.Success();
    }
}

/// <summary>Vaga do cliente numa aula (ou lugar na lista de espera dela).</summary>
public sealed class ClassBooking : AggregateRoot<Guid>
{
    private ClassBooking()
    {
    }

    private ClassBooking(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public Guid ClassSessionId { get; private set; }

    public string CustomerName { get; private set; } = string.Empty;

    public string CustomerPhone { get; private set; } = string.Empty;

    public ClassBookingStatus Status { get; private set; }

    public DateTimeOffset BookedAt { get; private set; }

    public DateTimeOffset? CheckedInAt { get; private set; }

    /// <summary>Pacote do qual saiu o crédito da aula no check-in.</summary>
    public Guid? PackageBalanceId { get; private set; }

    public string Source { get; private set; } = "panel";

    public bool Holds => Status is ClassBookingStatus.Booked or ClassBookingStatus.CheckedIn;

    public static string Digits(string? phone) => new((phone ?? string.Empty).Where(char.IsDigit).ToArray());

    public static Result<ClassBooking> Create(Guid tenantId, Guid sessionId, string customerName, string customerPhone, bool gotSpot, string source, DateTimeOffset now)
    {
        var phone = Digits(customerPhone);
        if (string.IsNullOrWhiteSpace(customerName) || customerName.Trim().Length > 120 || phone.Length is < 10 or > 13)
        {
            return SchedulingErrors.CustomerRequired;
        }

        return new ClassBooking(tenantId)
        {
            ClassSessionId = sessionId,
            CustomerName = customerName.Trim(),
            CustomerPhone = phone,
            Status = gotSpot ? ClassBookingStatus.Booked : ClassBookingStatus.Waitlisted,
            BookedAt = now,
            Source = source,
        };
    }

    public Result CheckIn(DateTimeOffset now, Guid? packageBalanceId)
    {
        if (Status != ClassBookingStatus.Booked)
        {
            return SchedulingErrors.InvalidTransition;
        }

        Status = ClassBookingStatus.CheckedIn;
        CheckedInAt = now;
        PackageBalanceId = packageBalanceId;
        return Result.Success();
    }

    public Result Cancel()
    {
        if (Status is not (ClassBookingStatus.Booked or ClassBookingStatus.Waitlisted))
        {
            return SchedulingErrors.InvalidTransition;
        }

        Status = ClassBookingStatus.Canceled;
        return Result.Success();
    }

    /// <summary>Sai da lista de espera e ocupa a vaga liberada.</summary>
    public void Promote() => Status = ClassBookingStatus.Booked;
}

/// <summary>Pergunta de ficha: text, yesno, choice (Options), scale (0 a 10) ou signature (nome digitado como assinatura).</summary>
public sealed record FormQuestion(string Id, string Label, string Type, IReadOnlyList<string>? Options, bool Required);

/// <summary>
/// Ficha/anamnese configurável (F9-BE-10) vinculada a serviços: anamnese de estética, termo de tatuagem, avaliação física.
/// Ficha sensível (saúde) exige texto de consentimento, aceito pelo cliente ao responder.
/// </summary>
public sealed class FormTemplate : AggregateRoot<Guid>
{
    public static readonly string[] QuestionTypes = ["text", "yesno", "choice", "scale", "signature"];

    private List<FormQuestion> _questions = [];

    private List<Guid> _serviceItemIds = [];

    private FormTemplate()
    {
    }

    private FormTemplate(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public string Name { get; private set; } = string.Empty;

    public bool Sensitive { get; private set; }

    public string? ConsentText { get; private set; }

    public bool IsActive { get; private set; } = true;

    public IReadOnlyList<FormQuestion> Questions => _questions;

    public IReadOnlyList<Guid> ServiceItemIds => _serviceItemIds;

    public static Result<FormTemplate> Create(Guid tenantId, string name, bool sensitive, string? consentText, IReadOnlyList<FormQuestion> questions, IReadOnlyList<Guid> serviceItemIds)
    {
        var t = new FormTemplate(tenantId);
        var r = t.Update(name, sensitive, consentText, questions, serviceItemIds, true);
        return r.IsFailure ? r.Error : t;
    }

    public Result Update(string name, bool sensitive, string? consentText, IReadOnlyList<FormQuestion> questions, IReadOnlyList<Guid> serviceItemIds, bool active)
    {
        var valid = !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= 120
            && questions.Count is > 0 and <= 50
            && questions.Select(q => q.Id).Distinct().Count() == questions.Count
            && questions.All(q => !string.IsNullOrWhiteSpace(q.Id) && q.Id.Length <= 40 && !string.IsNullOrWhiteSpace(q.Label) && q.Label.Length <= 300
                && QuestionTypes.Contains(q.Type) && (q.Type != "choice" || (q.Options is { Count: >= 2 and <= 20 } && q.Options.All(o => !string.IsNullOrWhiteSpace(o) && o.Length <= 100))))
            && (!sensitive || !string.IsNullOrWhiteSpace(consentText));
        if (!valid)
        {
            return SchedulingErrors.InvalidForm;
        }

        Name = name.Trim();
        Sensitive = sensitive;
        ConsentText = string.IsNullOrWhiteSpace(consentText) ? null : consentText.Trim()[..Math.Min(consentText.Trim().Length, 2000)];
        _questions = questions.Select(q => q with { Label = q.Label.Trim(), Options = q.Type == "choice" ? q.Options!.Select(o => o.Trim()).ToList() : null }).ToList();
        _serviceItemIds = serviceItemIds.Distinct().ToList();
        IsActive = active;
        return Result.Success();
    }

    public bool AppliesTo(Guid serviceItemId) => IsActive && _serviceItemIds.Contains(serviceItemId);

    /// <summary>Confere as respostas com as perguntas: obrigatórias preenchidas, sim/não, opção existente, escala 0–10.</summary>
    public Result<Dictionary<string, string>> Validate(IReadOnlyDictionary<string, string>? answers)
    {
        var clean = new Dictionary<string, string>();
        foreach (var q in _questions)
        {
            var value = answers is not null && answers.TryGetValue(q.Id, out var v) ? v?.Trim() ?? string.Empty : string.Empty;
            if (value.Length == 0)
            {
                if (q.Required)
                {
                    return SchedulingErrors.InvalidAnswers;
                }

                continue;
            }

            var ok = q.Type switch
            {
                "yesno" => value is "yes" or "no",
                "choice" => q.Options!.Contains(value),
                "scale" => int.TryParse(value, out var n) && n is >= 0 and <= 10,
                "signature" => value.Length <= 120,
                _ => value.Length <= 2000,
            };
            if (!ok)
            {
                return SchedulingErrors.InvalidAnswers;
            }

            clean[q.Id] = value;
        }

        return clean;
    }
}

/// <summary>Ficha respondida. As respostas ficam SEMPRE cifradas em coluna (<see cref="AnswersProtected"/>); o domínio não as decifra.</summary>
public sealed class FormResponse : AggregateRoot<Guid>
{
    private FormResponse()
    {
    }

    private FormResponse(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public Guid TemplateId { get; private set; }

    public string TemplateName { get; private set; } = string.Empty;

    public Guid? AppointmentId { get; private set; }

    public string CustomerName { get; private set; } = string.Empty;

    public string CustomerPhone { get; private set; } = string.Empty;

    public string AnswersProtected { get; private set; } = string.Empty;

    public bool Sensitive { get; private set; }

    /// <summary>Texto de consentimento aceito (cópia do momento da resposta) — LGPD, dado sensível.</summary>
    public string? ConsentText { get; private set; }

    public DateTimeOffset? ConsentAt { get; private set; }

    public DateTimeOffset SubmittedAt { get; private set; }

    public string Source { get; private set; } = "panel";

    public static FormResponse Create(Guid tenantId, FormTemplate template, Guid? appointmentId, string customerName, string customerPhone, string answersProtected, bool consented, string source, DateTimeOffset now) =>
        new(tenantId)
        {
            TemplateId = template.Id,
            TemplateName = template.Name,
            AppointmentId = appointmentId,
            CustomerName = customerName,
            CustomerPhone = customerPhone,
            AnswersProtected = answersProtected,
            Sensitive = template.Sensitive,
            ConsentText = template.Sensitive && consented ? template.ConsentText : null,
            ConsentAt = template.Sensitive && consented ? now : null,
            SubmittedAt = now,
            Source = source,
        };

    /// <summary>Nova versão das respostas (o cliente corrigiu a ficha antes do atendimento).</summary>
    public void Replace(FormTemplate template, string answersProtected, bool consented, string source, DateTimeOffset now)
    {
        TemplateName = template.Name;
        AnswersProtected = answersProtected;
        Sensitive = template.Sensitive;
        ConsentText = template.Sensitive && consented ? template.ConsentText : null;
        ConsentAt = template.Sensitive && consented ? now : null;
        SubmittedAt = now;
        Source = source;
    }
}

/// <summary>Evolução/registro do atendimento (F9-BE-10): anotações do profissional, cifradas em coluna, e fotos antes/depois.</summary>
public sealed class ServiceRecord : AggregateRoot<Guid>
{
    private List<Guid> _photoFileIds = [];

    private ServiceRecord()
    {
    }

    private ServiceRecord(Guid tenantId)
        : base(Ids.New(), tenantId)
    {
    }

    public Guid AppointmentId { get; private set; }

    public Guid ProfessionalId { get; private set; }

    public string CustomerName { get; private set; } = string.Empty;

    public string CustomerPhone { get; private set; } = string.Empty;

    public string NotesProtected { get; private set; } = string.Empty;

    public Guid? AuthorUserId { get; private set; }

    public DateTimeOffset RecordedAt { get; private set; }

    /// <summary>Fotos (arquivos privados de finalidade "clinical_photo").</summary>
    public IReadOnlyList<Guid> PhotoFileIds => _photoFileIds;

    public static ServiceRecord Create(Guid tenantId, Appointment appointment, string notesProtected, Guid? authorUserId, DateTimeOffset now, IReadOnlyList<Guid>? photoFileIds = null) =>
        new(tenantId)
        {
            _photoFileIds = (photoFileIds ?? []).Distinct().ToList(),
            AppointmentId = appointment.Id,
            ProfessionalId = appointment.ProfessionalId,
            CustomerName = appointment.CustomerName,
            CustomerPhone = appointment.CustomerPhone,
            NotesProtected = notesProtected,
            AuthorUserId = authorUserId,
            RecordedAt = now,
        };
}

public static class SchedulingErrors
{
    public static readonly Error InvalidSettings = Error.Validation("scheduling.invalid_settings", "Configuração inválida da agenda.");
    public static readonly Error InvalidProfessional = Error.Validation("scheduling.invalid_professional", "Informe o nome (até 80 caracteres) e a comissão de 0 a 100%.");
    public static readonly Error InvalidHours = Error.Validation("scheduling.invalid_hours", "Horário inválido: o fim deve ser depois do início.");
    public static readonly Error InvalidCommission = Error.Validation("scheduling.invalid_commission", "Comissão de 0 a 100%.");

    public static readonly Error NothingToClose = Error.Validation("scheduling.nothing_to_close", "Não há comissões em aberto nesse período.");

    public static readonly Error InvalidForm = Error.Validation("scheduling.invalid_form", "Ficha precisa de nome, de 1 a 50 perguntas válidas (escolha com 2 a 20 opções) e, se for sensível, do texto de consentimento.");

    public static readonly Error InvalidAnswers = Error.Validation("scheduling.invalid_answers", "Responda as perguntas obrigatórias com valores válidos.");

    public static readonly Error ConsentRequired = Error.Validation("scheduling.consent_required", "É preciso aceitar o consentimento para enviar esta ficha.");

    public static readonly Error InvalidClass = Error.Validation("scheduling.invalid_class", "Aula com capacidade de 1 a 500 e duração de 10 min a 10 h.");

    public static readonly Error ClassStarted = Error.Validation("scheduling.class_started", "Essa aula já começou ou foi cancelada.");

    public static readonly Error AlreadyBooked = Error.Conflict("scheduling.already_booked", "Esse celular já tem vaga (ou está na lista de espera) nesta aula.");

    public static readonly Error InvalidResource = Error.Validation("scheduling.invalid_resource", "Informe o nome do recurso (até 80 caracteres).");

    public static readonly Error ResourceBusy = Error.Conflict("scheduling.resource_busy", "Nenhuma sala/equipamento livre nesse horário.");

    public static readonly Error AddressRequired = Error.Validation("scheduling.address_required", "Informe o endereço do atendimento a domicílio.");

    public static readonly Error InvalidService = Error.Validation("scheduling.invalid_service", "Duração de 5 min a 24 h, buffer e deslocamento até 4 h e sinal de 0 a 100%.");
    public static readonly Error InvalidPackage = Error.Validation("scheduling.invalid_package", "Pacote inválido: cliente com celular, nome e de 1 a 1000 sessões.");
    public static readonly Error CustomerRequired = Error.Validation("scheduling.customer_required", "Informe nome e celular com DDD.");
    public static readonly Error InvalidTransition = Error.Conflict("scheduling.invalid_transition", "O agendamento não está na etapa certa para essa ação.");
    public static readonly Error SlotTaken = Error.Conflict("scheduling.slot_taken", "Esse horário acabou de ser reservado. Escolha outro.");
    public static readonly Error SlotUnavailable = Error.Validation("scheduling.slot_unavailable", "Horário fora da agenda disponível.");
    public static readonly Error NotFound = Error.NotFound("scheduling.not_found", "Registro não encontrado.");
    public static readonly Error ServiceUnavailable = Error.Validation("scheduling.service_unavailable", "Serviço não disponível para agendamento.");
    public static readonly Error PaymentMismatch = Error.Validation("scheduling.payment_mismatch", "Os pagamentos não fecham o valor do atendimento.");
    public static readonly Error CancelTooLate = Error.Validation("scheduling.cancel_too_late", "Fora do prazo de cancelamento pelo link. Fale com a recepção.");
}
