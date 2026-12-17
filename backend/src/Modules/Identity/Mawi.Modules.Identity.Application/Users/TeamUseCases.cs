using FluentValidation;
using Mawi.Application.Abstractions;
using Mawi.Application.Events;
using Mawi.Application.Messaging;
using Mawi.Modules.Audit.Contracts;
using Mawi.Modules.Identity.Application.Abstractions;
using Mawi.Modules.Identity.Application.Auth;
using Mawi.Modules.Identity.Contracts;
using Mawi.Modules.Identity.Domain.Access;
using Mawi.Modules.Identity.Domain.Users;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.Time;

namespace Mawi.Modules.Identity.Application.Users;

// ---------- Equipe (membros do tenant) ----------

public sealed record MemberDto(
    Guid Id,
    Guid UserId,
    string Name,
    string? Email,
    string? Phone,
    bool IsOwner,
    string Status,
    IReadOnlyList<Guid> RoleIds,
    IReadOnlyList<Guid> EstablishmentIds,
    bool HasPin,
    DateTimeOffset? LastLoginAt);

public sealed record ListMembersQuery : IQuery<IReadOnlyList<MemberDto>>;

internal sealed class ListMembersHandler(IIdentityRepository repository) : IQueryHandler<ListMembersQuery, IReadOnlyList<MemberDto>>
{
    public async Task<Result<IReadOnlyList<MemberDto>>> Handle(ListMembersQuery request, CancellationToken cancellationToken)
    {
        var memberships = await repository.GetMembershipsAsync(cancellationToken);
        var users = await repository.GetUsersAsync(memberships.Select(m => m.UserId), cancellationToken);
        IReadOnlyList<MemberDto> result = memberships
            .Select(m => ToDto(m, users.GetValueOrDefault(m.UserId)))
            .OrderByDescending(m => m.IsOwner)
            .ThenBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        return Result.Success(result);
    }

    internal static MemberDto ToDto(Membership m, User? u) => new(
        m.Id.Value,
        m.UserId.Value,
        u?.Name ?? m.DisplayName,
        u?.Email,
        u?.Phone,
        m.IsOwner,
        m.Status.ToString(),
        m.RoleIds,
        m.EstablishmentIds,
        m.PinHash is not null,
        u?.LastLoginAt);
}

public sealed record AddMemberCommand(string Name, string? Email, string? Phone, string Password, IReadOnlyList<Guid> RoleIds) : ICommand<Guid>;

internal sealed class AddMemberValidator : AbstractValidator<AddMemberCommand>
{
    public AddMemberValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Informe o nome.").MaximumLength(120);
        RuleFor(x => x).Must(x => !string.IsNullOrWhiteSpace(x.Email) || !string.IsNullOrWhiteSpace(x.Phone))
            .WithName("email").WithMessage("Informe e-mail ou celular.");
        RuleFor(x => x.RoleIds).NotEmpty().WithMessage("Escolha pelo menos um papel.");
    }
}

/// <summary>
/// Adiciona uma pessoa à equipe. Se o e-mail/celular já tem conta na plataforma (trabalha em outro
/// negócio), reaproveita o usuário e só cria o vínculo — a senha informada é ignorada nesse caso.
/// </summary>
internal sealed class AddMemberHandler(
    ITenantContext tenant,
    IIdentityRepository repository,
    IPasswordHasher hasher,
    IClock clock,
    IEventBus bus,
    IAuditLog audit) : ICommandHandler<AddMemberCommand, Guid>
{
    public async Task<Result<Guid>> Handle(AddMemberCommand request, CancellationToken cancellationToken)
    {
        var result = await MemberFactory.AddAsync(tenant.RequireTenantId(), request.Name, request.Email, request.Phone, request.Password, request.RoleIds.Select(r => new RoleId(r)), false, repository, hasher, clock, bus, cancellationToken);
        if (result.IsSuccess)
        {
            await audit.RecordAsync(AuditActions.MemberAdded, "membership", result.Value.ToString(), $"{request.Name} adicionado(a) à equipe", new { request.RoleIds }, cancellationToken);
        }

        return result;
    }
}

internal static class MemberFactory
{
    public static async Task<Result<Guid>> AddAsync(
        Guid tenantId,
        string name,
        string? email,
        string? phone,
        string password,
        IEnumerable<RoleId> roleIds,
        bool isOwner,
        IIdentityRepository repository,
        IPasswordHasher hasher,
        IClock clock,
        IEventBus bus,
        CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var roles = roleIds.ToList();
        var existingRoles = (await repository.GetRolesAsync(cancellationToken)).Select(r => r.Id).ToHashSet();
        if (roles.Any(r => !existingRoles.Contains(r)))
        {
            return RoleErrors.NotFound;
        }

        var probe = User.Create(name, email, phone, "x", now);
        if (probe.IsFailure)
        {
            return probe.Error;
        }

        var user = await repository.FindUserByLoginAsync(probe.Value.Email, probe.Value.Phone, cancellationToken);
        if (user is null)
        {
            if (!PasswordPolicy.IsAcceptable(password))
            {
                return UserErrors.WeakPassword;
            }

            user = User.Create(name, email, phone, hasher.Hash(password), now).Value;
            repository.AddUser(user);
        }
        else if ((await repository.GetUserTenantsAsync(user.Id, cancellationToken)).Any(l => l.TenantId == tenantId))
        {
            return UserErrors.AlreadyMember;
        }

        repository.AddUserTenant(new UserTenant(user.Id, tenantId, now));
        var membership = Membership.Create(tenantId, user.Id, user.Name, isOwner, roles);
        repository.AddMembership(membership);
        bus.Publish(new UserJoinedTenantIntegrationEvent(tenantId, user.Id.Value, user.Name, isOwner));
        await repository.SaveChangesAsync(cancellationToken);
        return membership.Id.Value;
    }
}

public sealed record UpdateMemberCommand(Guid MembershipId, IReadOnlyList<Guid> RoleIds, IReadOnlyList<Guid> EstablishmentIds) : ICommand;

internal sealed class UpdateMemberHandler(IIdentityRepository repository, IAuditLog audit) : ICommandHandler<UpdateMemberCommand>
{
    public async Task<Result> Handle(UpdateMemberCommand request, CancellationToken cancellationToken)
    {
        var membership = await repository.GetMembershipAsync(new MembershipId(request.MembershipId), cancellationToken);
        if (membership is null)
        {
            return UserErrors.MemberNotFound;
        }

        var existingRoles = (await repository.GetRolesAsync(cancellationToken)).Select(r => r.Id.Value).ToHashSet();
        if (request.RoleIds.Any(r => !existingRoles.Contains(r)))
        {
            return RoleErrors.NotFound;
        }

        var before = membership.RoleIds.ToList();
        membership.SetRoles(request.RoleIds.Select(r => new RoleId(r)));
        membership.SetEstablishments(request.EstablishmentIds);
        await repository.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(AuditActions.MemberRolesChanged, "membership", membership.Id.Value.ToString(), $"Papéis de {membership.DisplayName} alterados", new { before, after = request.RoleIds }, cancellationToken);
        return Result.Success();
    }
}

public sealed record SetMemberStatusCommand(Guid MembershipId, bool Active) : ICommand;

internal sealed class SetMemberStatusHandler(IIdentityRepository repository, IAuditLog audit) : ICommandHandler<SetMemberStatusCommand>
{
    public async Task<Result> Handle(SetMemberStatusCommand request, CancellationToken cancellationToken)
    {
        var memberships = await repository.GetMembershipsAsync(cancellationToken);
        var membership = memberships.FirstOrDefault(m => m.Id.Value == request.MembershipId);
        if (membership is null)
        {
            return UserErrors.MemberNotFound;
        }

        if (!request.Active)
        {
            // RN-IAM-05: o último proprietário ativo não pode ser suspenso.
            if (membership.IsOwner && memberships.Count(m => m.IsOwner && m.Status == MembershipStatus.Active) <= 1)
            {
                return UserErrors.LastOwner;
            }

            membership.Suspend();
        }
        else
        {
            membership.Activate();
        }

        await repository.SaveChangesAsync(cancellationToken);
        var what = request.Active ? "acesso reativado" : "acesso suspenso";
        await audit.RecordAsync(AuditActions.MemberStatusChanged, "membership", membership.Id.Value.ToString(), $"{membership.DisplayName}: {what}", null, cancellationToken);
        return Result.Success();
    }
}

// ---------- Papéis ----------

public sealed record RoleDto(Guid Id, string Name, string? SystemCode, IReadOnlyList<string> Permissions);

public sealed record ListRolesQuery : IQuery<IReadOnlyList<RoleDto>>;

internal sealed class ListRolesHandler(IIdentityRepository repository) : IQueryHandler<ListRolesQuery, IReadOnlyList<RoleDto>>
{
    public async Task<Result<IReadOnlyList<RoleDto>>> Handle(ListRolesQuery request, CancellationToken cancellationToken)
    {
        IReadOnlyList<RoleDto> roles = (await repository.GetRolesAsync(cancellationToken))
            .OrderBy(r => r.SystemCode is null)
            .ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(r => new RoleDto(r.Id.Value, r.Name, r.SystemCode, r.Permissions))
            .ToList();
        return Result.Success(roles);
    }
}

public sealed record SaveRoleCommand(Guid? Id, string Name, IReadOnlyList<string> Permissions) : ICommand<Guid>;

internal sealed class SaveRoleHandler(ITenantContext tenant, IIdentityRepository repository, IAuditLog audit) : ICommandHandler<SaveRoleCommand, Guid>
{
    public async Task<Result<Guid>> Handle(SaveRoleCommand request, CancellationToken cancellationToken)
    {
        if (request.Id is { } id)
        {
            var role = await repository.GetRoleAsync(new RoleId(id), cancellationToken);
            if (role is null)
            {
                return RoleErrors.NotFound;
            }

            var updated = role.Update(request.Name, request.Permissions);
            if (updated.IsFailure)
            {
                return updated.Error;
            }

            await repository.SaveChangesAsync(cancellationToken);
            await audit.RecordAsync(AuditActions.RoleChanged, "role", role.Id.Value.ToString(), $"Papel {role.Name} alterado", new { request.Permissions }, cancellationToken);
            return role.Id.Value;
        }

        var created = Role.Create(tenant.RequireTenantId(), request.Name, request.Permissions);
        if (created.IsFailure)
        {
            return created.Error;
        }

        repository.AddRole(created.Value);
        await repository.SaveChangesAsync(cancellationToken);
        return created.Value.Id.Value;
    }
}

public sealed record DeleteRoleCommand(Guid Id) : ICommand;

internal sealed class DeleteRoleHandler(IIdentityRepository repository) : ICommandHandler<DeleteRoleCommand>
{
    public async Task<Result> Handle(DeleteRoleCommand request, CancellationToken cancellationToken)
    {
        var role = await repository.GetRoleAsync(new RoleId(request.Id), cancellationToken);
        if (role is null)
        {
            return RoleErrors.NotFound;
        }

        if (role.IsSystem)
        {
            return RoleErrors.SystemRole;
        }

        if (await repository.RoleInUseAsync(role.Id, cancellationToken))
        {
            return RoleErrors.InUse;
        }

        repository.RemoveRole(role);
        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

// ---------- API pública para outros módulos ----------

/// <summary>Implementação de <see cref="IIdentityModule"/>: cria papéis padrão e o proprietário.</summary>
internal sealed class IdentityModuleApi(
    ITenantContext tenant,
    IIdentityRepository repository,
    IPasswordHasher hasher,
    IClock clock,
    IEventBus bus) : IIdentityModule
{
    public async Task<Result<Guid>> CreateOwnerAsync(string name, string? email, string? phone, string password, CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequireTenantId();
        await SystemRolesSeeder.EnsureAsync(tenantId, repository, cancellationToken);
        var ownerRole = (await repository.GetRolesAsync(cancellationToken)).Single(r => r.SystemCode == SystemRoles.Owner);
        return await MemberFactory.AddAsync(tenantId, name, email, phone, password, [ownerRole.Id], true, repository, hasher, clock, bus, cancellationToken);
    }
}

public static class SystemRolesSeeder
{
    /// <summary>Cria os papéis padrão que ainda não existem no tenant (idempotente).</summary>
    public static async Task EnsureAsync(Guid tenantId, IIdentityRepository repository, CancellationToken cancellationToken)
    {
        var existing = (await repository.GetRolesAsync(cancellationToken)).Select(r => r.SystemCode).ToHashSet();
        foreach (var definition in SystemRoleCatalog.Defaults.Where(d => !existing.Contains(d.Code)))
        {
            repository.AddRole(Role.Create(tenantId, definition.Name, definition.Permissions, definition.Code).Value);
        }

        await repository.SaveChangesAsync(cancellationToken);
    }
}
