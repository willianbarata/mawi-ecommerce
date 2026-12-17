using Mawi.SharedKernel.Events;

namespace Mawi.Modules.Scheduling.Contracts;

public sealed record AppointmentBrief(Guid Id, DateTimeOffset StartAt, string ServiceName, string Status, decimal Price);

/// <summary>Usado pelo CRM: agendamentos do cliente para a linha do tempo (ficha 360).</summary>
public interface ISchedulingQueries
{
    Task<IReadOnlyList<AppointmentBrief>> ListByCustomerAsync(Guid customerId, string? phone, CancellationToken cancellationToken);
}

public static class SchedulingModuleInfo
{
    public const string Code = "scheduling";
    public const string Schema = "scheduling";
}

/// <summary>Permissões da agenda (Atendente: scheduling.appointments.*; Profissional: scheduling.own.*).</summary>
public static class SchedulingPermissions
{
    public const string AppointmentsRead = "scheduling.appointments.read";
    public const string AppointmentsWrite = "scheduling.appointments.write";

    /// <summary>Encaixe: agendar por cima de outro horário (RN-SCH-01).</summary>
    public const string AppointmentsOverbook = "scheduling.appointments.overbook";

    /// <summary>Profissionais, serviços agendáveis, bloqueios, pacotes e configurações.</summary>
    public const string SettingsManage = "scheduling.settings.manage";

    public const string CommissionsRead = "scheduling.commissions.read";

    /// <summary>Ler fichas/anamnese e evolução (dados sensíveis; toda leitura vai para a auditoria).</summary>
    public const string RecordsRead = "scheduling.records.read";

    /// <summary>Preencher ficha pelo painel e registrar evolução do atendimento.</summary>
    public const string RecordsWrite = "scheduling.records.write";

    /// <summary>App do profissional: a própria agenda e as próprias comissões (papel Profissional: scheduling.own.*).</summary>
    public const string OwnRead = "scheduling.own.read";

    /// <summary>App do profissional: ficha e evolução só dos próprios atendimentos.</summary>
    public const string OwnRecords = "scheduling.own.records";
}

/// <summary>
/// Fechamento de comissões (F9-BE-08): o Financeiro cria a conta a pagar ao profissional (idempotente pelo fechamento).
/// Publicado pelo outbox na mesma transação do fechamento.
/// </summary>
public sealed record CommissionsClosedIntegrationEvent(Guid TenantId, Guid ClosingId, Guid ProfessionalId, string ProfessionalName, decimal Total, DateOnly From, DateOnly To, DateOnly DueDate) : IntegrationEvent(TenantId);
