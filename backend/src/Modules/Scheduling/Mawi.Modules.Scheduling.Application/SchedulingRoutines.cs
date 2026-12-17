using Mawi.Application.Abstractions;
using Mawi.Application.Messaging;
using Mawi.Modules.Scheduling.Domain;
using Mawi.SharedKernel.Time;

namespace Mawi.Modules.Scheduling.Application;

/// <summary>Lembrete na véspera (F9-BE-09): agendamentos de amanhã ainda sem lembrete recebem o WhatsApp.</summary>
internal sealed class AppointmentRemindersRoutine(IDispatcher dispatcher, IClock clock) : ITenantRoutine
{
    public string Name => "scheduling.reminders";

    public TimeSpan Interval => TimeSpan.FromMinutes(30);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var tomorrow = DateOnly.FromDateTime(SchedulingSettings.ToLocal(clock.UtcNow)).AddDays(1);
        await dispatcher.Send(new SendRemindersCommand(tomorrow), cancellationToken);
    }
}
