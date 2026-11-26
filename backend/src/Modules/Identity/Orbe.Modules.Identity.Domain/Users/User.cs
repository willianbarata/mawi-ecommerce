using Orbe.SharedKernel.Domain;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.ValueObjects;

namespace Orbe.Modules.Identity.Domain.Users;

public readonly record struct UserId(Guid Value)
{
    public static UserId New() => new(Ids.New());

    public override string ToString() => Value.ToString();
}

public enum UserStatus
{
    Active = 0,
    Disabled = 1,
}

/// <summary>
/// Pessoa que acessa a plataforma. Global (não pertence a um tenant): a mesma pessoa pode
/// trabalhar em vários negócios (docs/20 §20.2). O vínculo com cada tenant é a <see cref="Access.Membership"/>.
/// </summary>
[TenantExempt]
public sealed class User : Entity<UserId>
{
    public const int MaxFailedAttempts = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    private User()
    {
    }

    private User(UserId id, string name, string? email, string? phone, string passwordHash, DateTimeOffset now)
        : base(id)
    {
        Name = name;
        Email = email;
        Phone = phone;
        PasswordHash = passwordHash;
        Status = UserStatus.Active;
        CreatedAt = now;
    }

    public string Name { get; private set; } = string.Empty;

    /// <summary>Normalizado em minúsculas.</summary>
    public string? Email { get; private set; }

    /// <summary>Somente dígitos com DDI 55.</summary>
    public string? Phone { get; private set; }

    public string PasswordHash { get; private set; } = string.Empty;

    public UserStatus Status { get; private set; }

    public int FailedAttempts { get; private set; }

    public DateTimeOffset? LockedUntil { get; private set; }

    public DateTimeOffset? LastLoginAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public bool MfaEnabled { get; private set; }

    public string? MfaSecret { get; private set; }

    public string? MfaPendingSecret { get; private set; }

    public DateTimeOffset? MfaEnabledAt { get; private set; }

    public static Result<User> Create(string name, string? email, string? phone, string passwordHash, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 120)
        {
            return UserErrors.InvalidName;
        }

        string? normalizedEmail = null;
        if (!string.IsNullOrWhiteSpace(email))
        {
            var parsed = Orbe.SharedKernel.ValueObjects.Email.Create(email);
            if (parsed.IsFailure)
            {
                return parsed.Error;
            }

            normalizedEmail = parsed.Value.Value;
        }

        string? normalizedPhone = null;
        if (!string.IsNullOrWhiteSpace(phone))
        {
            var parsed = Orbe.SharedKernel.ValueObjects.Phone.Create(phone);
            if (parsed.IsFailure)
            {
                return parsed.Error;
            }

            normalizedPhone = parsed.Value.Value;
        }

        if (normalizedEmail is null && normalizedPhone is null)
        {
            return UserErrors.LoginRequired;
        }

        return new User(UserId.New(), name.Trim(), normalizedEmail, normalizedPhone, passwordHash, now);
    }

    public bool IsLocked(DateTimeOffset now) => LockedUntil.HasValue && LockedUntil > now;

    /// <summary>RN-IAM-02: 5 tentativas erradas → bloqueio de 15 minutos.</summary>
    public void RegisterFailedLogin(DateTimeOffset now)
    {
        FailedAttempts++;
        if (FailedAttempts >= MaxFailedAttempts)
        {
            LockedUntil = now.Add(LockoutDuration);
            FailedAttempts = 0;
        }
    }

    public void RegisterSuccessfulLogin(DateTimeOffset now)
    {
        FailedAttempts = 0;
        LockedUntil = null;
        LastLoginAt = now;
    }

    public void ChangePassword(string newHash) => PasswordHash = newHash;

    public void Rename(string name)
    {
        if (!string.IsNullOrWhiteSpace(name))
        {
            Name = name.Trim();
        }
    }

    public void Disable() => Status = UserStatus.Disabled;

    /// <summary>Inicia a configuração do MFA TOTP gerando um segredo pendente de confirmação.</summary>
    public string BeginMfaSetup()
    {
        var secret = TotpAuthenticator.GenerateSecret();
        MfaPendingSecret = secret;
        return secret;
    }

    /// <summary>Confirma a ativação do MFA TOTP validando um código de 6 dígitos do aplicativo autenticador.</summary>
    public Result ConfirmMfaSetup(string code, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(MfaPendingSecret))
        {
            return UserErrors.MfaSetupNotStarted;
        }

        if (!TotpAuthenticator.VerifyCode(MfaPendingSecret, code, now))
        {
            return UserErrors.MfaCodeInvalid;
        }

        MfaSecret = MfaPendingSecret;
        MfaPendingSecret = null;
        MfaEnabled = true;
        MfaEnabledAt = now;
        return Result.Success();
    }

    /// <summary>Valida o código TOTP de um usuário que já possui MFA ativo.</summary>
    public bool VerifyMfaCode(string? code, DateTimeOffset now) =>
        MfaEnabled && TotpAuthenticator.VerifyCode(MfaSecret, code, now);

    /// <summary>Desativa o MFA TOTP do usuário.</summary>
    public void DisableMfa()
    {
        MfaEnabled = false;
        MfaSecret = null;
        MfaPendingSecret = null;
        MfaEnabledAt = null;
    }
}

/// <summary>Índice global "usuário ↔ tenants" (sem RLS) usado no login para listar as empresas do usuário.</summary>
[TenantExempt]
public sealed class UserTenant
{
    private UserTenant()
    {
    }

    public UserTenant(UserId userId, Guid tenantId, DateTimeOffset now)
    {
        UserId = userId;
        TenantId = tenantId;
        JoinedAt = now;
    }

    public UserId UserId { get; private set; }

    public Guid TenantId { get; private set; }

    public DateTimeOffset JoinedAt { get; private set; }

    public DateTimeOffset? LastUsedAt { get; private set; }

    public void Touch(DateTimeOffset now) => LastUsedAt = now;
}

/// <summary>Refresh token rotativo com detecção de reuso por família (docs/10 §9).</summary>
[TenantExempt]
public sealed class RefreshToken
{
    private RefreshToken()
    {
    }

    public RefreshToken(UserId userId, Guid tenantId, string tokenHash, Guid familyId, DateTimeOffset now, TimeSpan lifetime, string? device)
    {
        Id = Ids.New();
        UserId = userId;
        TenantId = tenantId;
        TokenHash = tokenHash;
        FamilyId = familyId;
        CreatedAt = now;
        ExpiresAt = now.Add(lifetime);
        Device = device;
    }

    public Guid Id { get; private set; }

    public UserId UserId { get; private set; }

    public Guid TenantId { get; private set; }

    public string TokenHash { get; private set; } = string.Empty;

    public Guid FamilyId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public Guid? ReplacedById { get; private set; }

    public string? Device { get; private set; }

    public bool IsActive(DateTimeOffset now) => RevokedAt is null && ExpiresAt > now;

    public void Revoke(DateTimeOffset now, Guid? replacedBy = null)
    {
        RevokedAt ??= now;
        ReplacedById ??= replacedBy;
    }
}

public static class UserErrors
{
    public static readonly Error InvalidName = Error.Validation("identity.user.invalid_name", "Informe o nome (até 120 caracteres).");
    public static readonly Error LoginRequired = Error.Validation("identity.user.login_required", "Informe e-mail ou celular.");
    public static readonly Error InvalidCredentials = Error.Unauthorized("identity.auth.invalid_credentials", "E-mail/celular ou senha incorretos.");
    public static readonly Error Locked = Error.Unauthorized("identity.auth.locked", "Muitas tentativas. Tente de novo em alguns minutos.");
    public static readonly Error Disabled = Error.Unauthorized("identity.auth.disabled", "Usuário desativado.");
    public static readonly Error NoTenant = Error.Forbidden("identity.auth.no_tenant", "Este usuário não está vinculado a nenhuma empresa.");
    public static readonly Error TenantNotAllowed = Error.Forbidden("identity.auth.tenant_not_allowed", "Você não tem acesso a esta empresa.");
    public static readonly Error InvalidRefreshToken = Error.Unauthorized("identity.auth.invalid_refresh_token", "Sessão expirada. Entre novamente.");
    public static readonly Error WeakPassword = Error.Validation("identity.user.weak_password", "A senha deve ter pelo menos 8 caracteres, com letras e números.");
    public static readonly Error AlreadyMember = Error.Conflict("identity.member.already_member", "Esta pessoa já faz parte da equipe.");
    public static readonly Error MemberNotFound = Error.NotFound("identity.member.not_found", "Membro da equipe não encontrado.");
    public static readonly Error LastOwner = Error.Conflict("identity.member.last_owner", "A empresa precisa de pelo menos um proprietário.");
    public static readonly Error MfaRequired = Error.Unauthorized("identity.auth.mfa_required", "Informe o código de 6 dígitos do seu aplicativo autenticador (MFA).");
    public static readonly Error MfaCodeInvalid = Error.Unauthorized("identity.auth.mfa_invalid_code", "Código de verificação MFA inválido ou expirado.");
    public static readonly Error MfaSetupNotStarted = Error.Validation("identity.mfa.setup_not_started", "Inicie a configuração do MFA antes de confirmar o código.");
    public static readonly Error MfaNotEnabled = Error.Conflict("identity.mfa.not_enabled", "A verificação em duas etapas (MFA) não está ativa nesta conta.");
}

/// <summary>Política de senha mínima (docs/10 §9).</summary>
public static class PasswordPolicy
{
    public static bool IsAcceptable(string? password) =>
        password is { Length: >= 8 and <= 128 } && password.Any(char.IsLetter) && password.Any(char.IsDigit);
}
