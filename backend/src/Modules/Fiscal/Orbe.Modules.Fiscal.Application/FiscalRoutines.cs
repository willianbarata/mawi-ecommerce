using Orbe.Application.Abstractions;
using Orbe.Application.Messaging;

namespace Orbe.Modules.Fiscal.Application;

/// <summary>Checagem diária do certificado A1 (F6-BE-10); o próprio comando limita o e-mail a 1 a cada 7 dias.</summary>
internal sealed class CertificateCheckRoutine(IDispatcher dispatcher) : ITenantRoutine
{
    public string Name => "fiscal.certificate";

    public TimeSpan Interval => TimeSpan.FromHours(23);

    public Task RunAsync(CancellationToken cancellationToken) => dispatcher.Send(new CheckCertificateExpiryCommand(), cancellationToken);
}

/// <summary>Fechamento do mês anterior enviado ao contador uma vez por mês (F6-BE-08).</summary>
internal sealed class AccountantMonthRoutine(IDispatcher dispatcher) : ITenantRoutine
{
    public string Name => "fiscal.accountant";

    public TimeSpan Interval => TimeSpan.FromHours(12);

    public Task RunAsync(CancellationToken cancellationToken) => dispatcher.Send(new SendPreviousMonthToAccountantCommand(), cancellationToken);
}

/// <summary>Transmite as NFC-e emitidas em contingência assim que a SEFAZ volta (F6-BE-09).</summary>
internal sealed class ContingencyTransmitRoutine(IDispatcher dispatcher) : ITenantRoutine
{
    public string Name => "fiscal.contingency";

    public TimeSpan Interval => TimeSpan.FromMinutes(15);

    public Task RunAsync(CancellationToken cancellationToken) => dispatcher.Send(new TransmitContingencyCommand(), cancellationToken);
}
