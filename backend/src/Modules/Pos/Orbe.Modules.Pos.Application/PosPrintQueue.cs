using Orbe.Application.Abstractions;
using Orbe.Modules.Pos.Contracts;
using Orbe.Modules.Pos.Domain;
using Orbe.SharedKernel.Time;

namespace Orbe.Modules.Pos.Application;

internal sealed class PosPrintQueue(IPosRepository repository, ITenantContext tenant, IClock clock) : IPosPrintQueue
{
    public async Task<bool> EnqueueAsync(Guid terminalId, string title, IReadOnlyList<PosPrintLine> lines, CancellationToken cancellationToken)
    {
        if (await repository.GetTerminalAsync(terminalId, cancellationToken) is null)
        {
            return false;
        }

        repository.Add(new PrintJob(tenant.RequireTenantId(), terminalId, PrintJobKind.Kitchen, title,
            lines.Select(l => new PrintLine(l.Type, l.Text, l.Align, l.Bold, l.Size)), false, clock.UtcNow));
        await repository.SaveChangesAsync(cancellationToken);
        return true;
    }
}
