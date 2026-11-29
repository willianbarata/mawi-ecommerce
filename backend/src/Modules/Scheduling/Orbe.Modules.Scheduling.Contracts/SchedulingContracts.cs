namespace Orbe.Modules.Scheduling.Contracts;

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
