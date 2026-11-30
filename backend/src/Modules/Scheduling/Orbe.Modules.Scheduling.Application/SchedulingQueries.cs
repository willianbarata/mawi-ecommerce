using Orbe.Modules.Scheduling.Contracts;

namespace Orbe.Modules.Scheduling.Application;

internal sealed class SchedulingQueries(ISchedulingRepository repository) : ISchedulingQueries
{
    public async Task<IReadOnlyList<AppointmentBrief>> ListByCustomerAsync(Guid customerId, string? phone, CancellationToken cancellationToken) =>
        (await repository.ListByCustomerAsync(customerId, string.IsNullOrWhiteSpace(phone) ? null : phone, 100, cancellationToken))
            .Select(a => new AppointmentBrief(a.Id, a.StartAt, a.ServiceName, a.Status.ToString(), a.Price)).ToList();
}
