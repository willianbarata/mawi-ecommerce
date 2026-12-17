using FluentValidation;
using Mawi.Application.Abstractions;
using Mawi.Application.Messaging;
using Mawi.Modules.Audit.Contracts;
using Mawi.Modules.Identity.Application.Abstractions;
using Mawi.Modules.Identity.Domain.Access;
using Mawi.Modules.Identity.Domain.Users;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.Time;
using Mawi.SharedKernel.ValueObjects;

namespace Mawi.Modules.Identity.Application.Auth;

/// <summary>Converte o texto digitado no login em e-mail ou celular normalizados.</summary>
internal static class LoginParser
{
    public static (string? Email, string? Phone) Parse(string login)
    {
        if (login.Contains('@', StringComparison.Ordinal))
        {
            var email = Email.Create(login);
            return (email.IsSuccess ? email.Value.Value : null, null);
        }

        var phone = Phone.Create(login);
        return (null, phone.IsSuccess ? phone.Value.Value : null);
    }
}

// ---------- Login ----------

public sealed record LoginCommand(string Login, string Password, Guid? TenantId = null, string? Device = null, string? MfaCode = null) : ICommand<SessionResult>;

internal sealed class LoginValidator : AbstractValidator<LoginCommand>
{
    public LoginValidator()
    {
        RuleFor(x => x.Login).NotEmpty().WithMessage("Informe e-mail ou celular.");
        RuleFor(x => x.Password).NotEmpty().WithMessage("Informe a senha.");
    }
}

internal sealed class LoginHandler(IIdentityRepository repository, IPasswordHasher hasher, IClock clock, SessionIssuer sessions)
    : ICommandHandler<LoginCommand, SessionResult>
{
    // Hash fixo para gastar o mesmo tempo quando o usuário não existe (evita enumeração por tempo de resposta).
    private static string? _dummyHash;

    public async Task<Result<SessionResult>> Handle(LoginCommand request, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var (email, phone) = LoginParser.Parse(request.Login.Trim());
        var user = email is null && phone is null ? null : await repository.FindUserByLoginAsync(email, phone, cancellationToken);

        if (user is null)
        {
            _dummyHash ??= hasher.Hash("dummy-password-0");
            hasher.Verify(_dummyHash, request.Password);
            return UserErrors.InvalidCredentials;
        }

        if (user.Status == UserStatus.Disabled)
        {
            return UserErrors.Disabled;
        }

        if (user.IsLocked(now))
        {
            return UserErrors.Locked;
        }

        if (!hasher.Verify(user.PasswordHash, request.Password))
        {
            user.RegisterFailedLogin(now);
            await repository.SaveChangesAsync(cancellationToken);
            return user.IsLocked(now) ? UserErrors.Locked : UserErrors.InvalidCredentials;
        }

        if (user.MfaEnabled)
        {
            if (string.IsNullOrWhiteSpace(request.MfaCode))
            {
                return UserErrors.MfaRequired;
            }

            if (!user.VerifyMfaCode(request.MfaCode, now))
            {
                user.RegisterFailedLogin(now);
                await repository.SaveChangesAsync(cancellationToken);
                return user.IsLocked(now) ? UserErrors.Locked : UserErrors.MfaCodeInvalid;
            }
        }

        user.RegisterSuccessfulLogin(now);
        await repository.SaveChangesAsync(cancellationToken);

        var links = await repository.GetUserTenantsAsync(user.Id, cancellationToken);
        if (links.Count == 0)
        {
            return UserErrors.NoTenant;
        }

        var tenantId = request.TenantId is { } wanted
            ? links.Any(l => l.TenantId == wanted) ? wanted : Guid.Empty
            : links.OrderByDescending(l => l.LastUsedAt ?? l.JoinedAt).First().TenantId;
        if (tenantId == Guid.Empty)
        {
            return UserErrors.TenantNotAllowed;
        }

        return await sessions.IssueAsync(user.Id, tenantId, null, request.Device, cancellationToken);
    }
}

// ---------- Refresh (rotativo com detecção de reuso) ----------

public sealed record RefreshSessionCommand(string RefreshToken, string? Device = null) : ICommand<SessionResult>;

internal sealed class RefreshSessionHandler(IIdentityRepository repository, ITokenIssuer tokens, IClock clock, SessionIssuer sessions)
    : ICommandHandler<RefreshSessionCommand, SessionResult>
{
    public async Task<Result<SessionResult>> Handle(RefreshSessionCommand request, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var stored = string.IsNullOrWhiteSpace(request.RefreshToken)
            ? null
            : await repository.GetRefreshTokenAsync(tokens.HashRefreshToken(request.RefreshToken), cancellationToken);
        if (stored is null)
        {
            return UserErrors.InvalidRefreshToken;
        }

        if (stored.RevokedAt is not null && stored.ReplacedById is not null)
        {
            // Token já trocado sendo reutilizado: possível roubo. Revoga toda a família (todas as sessões derivadas).
            await repository.RevokeFamilyAsync(stored.FamilyId, now, cancellationToken);
            return UserErrors.InvalidRefreshToken;
        }

        if (!stored.IsActive(now))
        {
            return UserErrors.InvalidRefreshToken;
        }

        var session = await sessions.IssueAsync(stored.UserId, stored.TenantId, stored.FamilyId, request.Device ?? stored.Device, cancellationToken);
        if (session.IsFailure)
        {
            return session.Error;
        }

        var replacement = await repository.GetRefreshTokenAsync(tokens.HashRefreshToken(session.Value.RefreshToken), cancellationToken);
        stored.Revoke(now, replacement?.Id);
        await repository.SaveChangesAsync(cancellationToken);
        return session;
    }
}

// ---------- Logout ----------

public sealed record LogoutCommand(string RefreshToken) : ICommand;

internal sealed class LogoutHandler(IIdentityRepository repository, ITokenIssuer tokens, IClock clock) : ICommandHandler<LogoutCommand>
{
    public async Task<Result> Handle(LogoutCommand request, CancellationToken cancellationToken)
    {
        var stored = await repository.GetRefreshTokenAsync(tokens.HashRefreshToken(request.RefreshToken ?? string.Empty), cancellationToken);
        if (stored is not null)
        {
            await repository.RevokeFamilyAsync(stored.FamilyId, clock.UtcNow, cancellationToken);
        }

        return Result.Success();
    }
}

// ---------- Troca de empresa ----------

public sealed record SwitchTenantCommand(Guid TenantId, string? Device = null) : ICommand<SessionResult>;

internal sealed class SwitchTenantHandler(ICurrentUser currentUser, SessionIssuer sessions) : ICommandHandler<SwitchTenantCommand, SessionResult>
{
    public async Task<Result<SessionResult>> Handle(SwitchTenantCommand request, CancellationToken cancellationToken) =>
        currentUser.UserId is { } userId
            ? await sessions.IssueAsync(new UserId(userId), request.TenantId, null, request.Device, cancellationToken)
            : UserErrors.InvalidCredentials;
}

// ---------- Contexto do usuário (/me/context) ----------

public sealed record MeContextDto(
    Guid UserId,
    string Name,
    string? Email,
    string? Phone,
    Guid TenantId,
    string? TenantName,
    bool IsOwner,
    IReadOnlyCollection<string> Permissions,
    IReadOnlyCollection<string> Modules,
    IReadOnlyList<Guid> EstablishmentIds,
    bool HasPin,
    IReadOnlyList<TenantOption> Tenants,
    bool MfaEnabled = false);

public sealed record GetMeContextQuery : IQuery<MeContextDto>;

internal sealed class GetMeContextHandler(
    ICurrentUser currentUser,
    ITenantContext tenant,
    IIdentityRepository repository,
    IModuleAccess modules,
    ITenantDirectory directory) : IQueryHandler<GetMeContextQuery, MeContextDto>
{
    public async Task<Result<MeContextDto>> Handle(GetMeContextQuery request, CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } id || tenant.TenantId is not { } tenantId)
        {
            return UserErrors.InvalidCredentials;
        }

        var userId = new UserId(id);
        var user = await repository.GetUserAsync(userId, cancellationToken);
        var membership = await repository.GetMembershipByUserAsync(userId, cancellationToken);
        if (user is null || membership is null)
        {
            return UserErrors.TenantNotAllowed;
        }

        var permissions = await PermissionResolver.ResolveAsync(repository, membership, cancellationToken);
        var links = await repository.GetUserTenantsAsync(userId, cancellationToken);
        var names = await directory.GetNamesAsync(links.Select(l => l.TenantId), cancellationToken);

        return new MeContextDto(
            user.Id.Value,
            user.Name,
            user.Email,
            user.Phone,
            tenantId,
            names.GetValueOrDefault(tenantId),
            membership.IsOwner,
            permissions,
            await modules.GetEnabledAsync(cancellationToken),
            membership.EstablishmentIds,
            membership.PinHash is not null,
            links.Select(l => new TenantOption(l.TenantId, names.GetValueOrDefault(l.TenantId))).ToList(),
            user.MfaEnabled);
    }
}

// ---------- Minha conta: senha e PIN ----------

public sealed record ChangePasswordCommand(string CurrentPassword, string NewPassword) : ICommand;

internal sealed class ChangePasswordHandler(ICurrentUser currentUser, IIdentityRepository repository, IPasswordHasher hasher)
    : ICommandHandler<ChangePasswordCommand>
{
    public async Task<Result> Handle(ChangePasswordCommand request, CancellationToken cancellationToken)
    {
        var user = currentUser.UserId is { } id ? await repository.GetUserAsync(new UserId(id), cancellationToken) : null;
        if (user is null || !hasher.Verify(user.PasswordHash, request.CurrentPassword))
        {
            return UserErrors.InvalidCredentials;
        }

        if (!PasswordPolicy.IsAcceptable(request.NewPassword))
        {
            return UserErrors.WeakPassword;
        }

        user.ChangePassword(hasher.Hash(request.NewPassword));
        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed record SetPinCommand(string CurrentPassword, string Pin) : ICommand;

internal sealed class SetPinHandler(ICurrentUser currentUser, IIdentityRepository repository, IPasswordHasher hasher) : ICommandHandler<SetPinCommand>
{
    public async Task<Result> Handle(SetPinCommand request, CancellationToken cancellationToken)
    {
        if (!Membership.IsValidPin(request.Pin))
        {
            return RoleErrors.InvalidPin;
        }

        var userId = currentUser.UserId is { } id ? new UserId(id) : default;
        var user = await repository.GetUserAsync(userId, cancellationToken);
        if (user is null || !hasher.Verify(user.PasswordHash, request.CurrentPassword))
        {
            return UserErrors.InvalidCredentials;
        }

        var membership = await repository.GetMembershipByUserAsync(userId, cancellationToken);
        if (membership is null)
        {
            return UserErrors.TenantNotAllowed;
        }

        membership.SetPin(hasher.Hash(request.Pin));
        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

// ---------- MFA TOTP (F1-BE-03 — obrigatório para o console) ----------

public sealed record MfaSetupResult(string Secret, string OtpAuthUri, string Issuer, string AccountName);

public sealed record BeginMfaSetupCommand(string CurrentPassword) : ICommand<MfaSetupResult>;

internal sealed class BeginMfaSetupHandler(ICurrentUser currentUser, IIdentityRepository repository, IPasswordHasher hasher)
    : ICommandHandler<BeginMfaSetupCommand, MfaSetupResult>
{
    public const string Issuer = "MAWI";

    public async Task<Result<MfaSetupResult>> Handle(BeginMfaSetupCommand request, CancellationToken cancellationToken)
    {
        var user = currentUser.UserId is { } id ? await repository.GetUserAsync(new UserId(id), cancellationToken) : null;
        if (user is null || !hasher.Verify(user.PasswordHash, request.CurrentPassword))
        {
            return UserErrors.InvalidCredentials;
        }

        var secret = user.BeginMfaSetup();
        await repository.SaveChangesAsync(cancellationToken);
        var accountName = user.Email ?? user.Phone ?? user.Name;
        var uri = TotpAuthenticator.BuildOtpAuthUri(Issuer, accountName, secret);
        return new MfaSetupResult(secret, uri, Issuer, accountName);
    }
}

public sealed record ConfirmMfaSetupCommand(string Code) : ICommand;

internal sealed class ConfirmMfaSetupHandler(ICurrentUser currentUser, IIdentityRepository repository, IClock clock, IAuditLog audit)
    : ICommandHandler<ConfirmMfaSetupCommand>
{
    public async Task<Result> Handle(ConfirmMfaSetupCommand request, CancellationToken cancellationToken)
    {
        var user = currentUser.UserId is { } id ? await repository.GetUserAsync(new UserId(id), cancellationToken) : null;
        if (user is null)
        {
            return UserErrors.InvalidCredentials;
        }

        var result = user.ConfirmMfaSetup(request.Code, clock.UtcNow);
        if (result.IsFailure)
        {
            return result.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(AuditActions.MfaEnabled, "user", user.Id.Value.ToString(), $"MFA TOTP ativado por {user.Name}", null, cancellationToken);
        return Result.Success();
    }
}

public sealed record DisableMfaCommand(string CurrentPassword, string Code) : ICommand;

internal sealed class DisableMfaHandler(ICurrentUser currentUser, IIdentityRepository repository, IPasswordHasher hasher, IClock clock, IAuditLog audit)
    : ICommandHandler<DisableMfaCommand>
{
    public async Task<Result> Handle(DisableMfaCommand request, CancellationToken cancellationToken)
    {
        var user = currentUser.UserId is { } id ? await repository.GetUserAsync(new UserId(id), cancellationToken) : null;
        if (user is null || !hasher.Verify(user.PasswordHash, request.CurrentPassword))
        {
            return UserErrors.InvalidCredentials;
        }

        if (!user.MfaEnabled)
        {
            return UserErrors.MfaNotEnabled;
        }

        if (!user.VerifyMfaCode(request.Code, clock.UtcNow))
        {
            return UserErrors.MfaCodeInvalid;
        }

        user.DisableMfa();
        await repository.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(AuditActions.MfaDisabled, "user", user.Id.Value.ToString(), $"MFA TOTP desativado por {user.Name}", null, cancellationToken);
        return Result.Success();
    }
}

// ---------- Autorização de supervisor por PIN (RN-IAM-04) ----------

public sealed record StepUpResult(string AuthorizationToken, DateTimeOffset ExpiresAt, Guid SupervisorUserId, string SupervisorName);

public sealed record StepUpCommand(string Pin, string Permission) : ICommand<StepUpResult>;

internal sealed class StepUpHandler(ITenantContext tenant, IIdentityRepository repository, IPasswordHasher hasher, ITokenIssuer tokens, IAuditLog audit)
    : ICommandHandler<StepUpCommand, StepUpResult>
{
    public async Task<Result<StepUpResult>> Handle(StepUpCommand request, CancellationToken cancellationToken)
    {
        if (!Membership.IsValidPin(request.Pin) || !PermissionFormat.IsValid(request.Permission))
        {
            return RoleErrors.PinRejected;
        }

        var memberships = await repository.GetMembershipsAsync(cancellationToken);
        foreach (var membership in memberships.Where(m => m.Status == MembershipStatus.Active && m.PinHash is not null && !m.IsPinBlocked))
        {
            if (!hasher.Verify(membership.PinHash!, request.Pin))
            {
                continue;
            }

            var permissions = await PermissionResolver.ResolveAsync(repository, membership, cancellationToken);
            if (!PermissionFormat.Grants(permissions, request.Permission))
            {
                continue;
            }

            membership.RegisterPinSuccess();
            await repository.SaveChangesAsync(cancellationToken);
            var token = tokens.IssueStepUpToken(membership.UserId, tenant.RequireTenantId(), request.Permission);
            await audit.RecordAsync(AuditActions.SupervisorAuthorized, "membership", membership.Id.Value.ToString(), $"{membership.DisplayName} autorizou {request.Permission}", null, cancellationToken);
            return new StepUpResult(token.Token, token.ExpiresAt, membership.UserId.Value, membership.DisplayName);
        }

        return RoleErrors.PinRejected;
    }
}
