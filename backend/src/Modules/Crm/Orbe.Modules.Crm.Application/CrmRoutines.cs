using Orbe.Application.Abstractions;
using Orbe.Application.Messaging;

namespace Orbe.Modules.Crm.Application;

/// <summary>Indicadores e RFM de todos os clientes (F11-BE-01 "via job"): a recência muda todo dia.</summary>
internal sealed class CrmMetricsRoutine(IDispatcher dispatcher) : ITenantRoutine
{
    public string Name => "crm.metrics";

    public TimeSpan Interval => TimeSpan.FromHours(6);

    public async Task RunAsync(CancellationToken cancellationToken) => await dispatcher.Send(new RefreshCustomerMetricsCommand(), cancellationToken);
}

/// <summary>Campanhas agendadas que venceram (fora do horário de silêncio).</summary>
internal sealed class CrmCampaignsRoutine(IDispatcher dispatcher) : ITenantRoutine
{
    public string Name => "crm.campaigns";

    public TimeSpan Interval => TimeSpan.FromMinutes(5);

    public async Task RunAsync(CancellationToken cancellationToken) => await dispatcher.Send(new DispatchCampaignsCommand(), cancellationToken);
}

/// <summary>Pesquisas NPS que chegaram na hora.</summary>
internal sealed class CrmSurveysRoutine(IDispatcher dispatcher) : ITenantRoutine
{
    public string Name => "crm.surveys";

    public TimeSpan Interval => TimeSpan.FromMinutes(10);

    public async Task RunAsync(CancellationToken cancellationToken) => await dispatcher.Send(new DispatchSurveysCommand(), cancellationToken);
}

/// <summary>Vencimento do saldo de cashback/pontos.</summary>
internal sealed class CrmLoyaltyExpirationRoutine(IDispatcher dispatcher) : ITenantRoutine
{
    public string Name => "crm.loyalty-expiration";

    public TimeSpan Interval => TimeSpan.FromHours(12);

    public async Task RunAsync(CancellationToken cancellationToken) => await dispatcher.Send(new ExpireLoyaltyCommand(), cancellationToken);
}
