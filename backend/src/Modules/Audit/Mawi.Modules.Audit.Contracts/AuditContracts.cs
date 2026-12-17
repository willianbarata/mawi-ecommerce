namespace Mawi.Modules.Audit.Contracts;

public static class AuditModuleInfo
{
    public const string Code = "audit";
    public const string Schema = "audit";
}

public static class AuditPermissions
{
    public const string EntriesRead = "audit.entries.read";
}

/// <summary>Ações auditadas padronizadas (texto estável para filtros e relatórios).</summary>
public static class AuditActions
{
    public const string Login = "auth.login";
    public const string MemberAdded = "identity.member_added";
    public const string MemberRolesChanged = "identity.member_roles_changed";
    public const string MemberStatusChanged = "identity.member_status_changed";
    public const string RoleChanged = "identity.role_changed";
    public const string SupervisorAuthorized = "identity.supervisor_authorized";
    public const string MfaEnabled = "identity.mfa_enabled";
    public const string MfaDisabled = "identity.mfa_disabled";
    public const string ModuleToggled = "platform.module_toggled";
    public const string SettingsChanged = "org.settings_changed";
}
