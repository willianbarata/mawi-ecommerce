using Orbe.Application.Abstractions;
using Orbe.Application.Messaging;

namespace Orbe.Modules.ServiceOrders.Application;

/// <summary>Contratos de manutenção (F10-BE-10): gera as OS preventivas que entraram na antecedência.</summary>
internal sealed class ContractOrdersRoutine(IDispatcher dispatcher) : ITenantRoutine
{
    public string Name => "serviceorders.contracts";

    public TimeSpan Interval => TimeSpan.FromHours(6);

    public async Task RunAsync(CancellationToken cancellationToken) => await dispatcher.Send(new GenerateContractOrdersCommand(), cancellationToken);
}

/// <summary>Armazenagem (F10-BE-07): avisa quem não retirou no dia da carência e semanalmente depois.</summary>
internal sealed class StorageNoticesRoutine(IDispatcher dispatcher) : ITenantRoutine
{
    public string Name => "serviceorders.storage";

    public TimeSpan Interval => TimeSpan.FromHours(23);

    public async Task RunAsync(CancellationToken cancellationToken) => await dispatcher.Send(new SendStorageNoticesCommand(OnlyDue: true), cancellationToken);
}
