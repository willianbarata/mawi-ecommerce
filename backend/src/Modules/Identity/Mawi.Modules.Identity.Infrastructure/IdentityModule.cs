using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Mawi.Application;
using Mawi.Application.Messaging;
using Mawi.Infrastructure.Persistence;
using Mawi.Modules.Identity.Application.Abstractions;
using Mawi.Modules.Identity.Application.Auth;
using Mawi.Modules.Identity.Application.Users;
using Mawi.Modules.Identity.Contracts;
using Mawi.Modules.Identity.Infrastructure.Persistence;
using Mawi.Modules.Identity.Infrastructure.Security;
using Mawi.Web;
using Mawi.Web.Auth;
using Mawi.Web.Http;
using Mawi.Web.Modules;

namespace Mawi.Modules.Identity.Infrastructure;

public sealed class IdentityModule : IModule, IModuleMigrator
{
    public string Code => IdentityModuleInfo.Code;

    public bool IsCore => true;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<IdentityDbContext>(
            IdentityModuleInfo.Schema,
            sp => sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString);
        services.AddScoped<IIdentityRepository, IdentityRepository>();
        services.AddSingleton<IPasswordHasher, AspNetPasswordHasher>();
        services.AddScoped<ITokenIssuer, JwtTokenIssuer>();
        services.AddScoped<ISupervisorApprovals, SupervisorApprovals>();
        services.AddScoped<SessionIssuer>();
        services.AddScoped<IIdentityModule, IdentityModuleApi>();
        services.AddHandlersFromAssembly(typeof(SessionIssuer).Assembly);
    }

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        // ---------- Autenticação (anônimo, limite de taxa por IP) ----------
        var auth = api.MapGroup("/auth").WithTags("Auth").RequireRateLimiting(WebComposition.PublicRateLimit);

        auth.MapPost("/login", async (LoginRequest body, HttpContext http, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new LoginCommand(body.Login, body.Password, body.TenantId, Device(http), body.MfaCode), ct)).ToHttp())
            .AllowAnonymous()
            .Produces<SessionResult>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .WithName("Login");

        auth.MapPost("/refresh", async (RefreshRequest body, HttpContext http, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new RefreshSessionCommand(body.RefreshToken, Device(http)), ct)).ToHttp())
            .AllowAnonymous()
            .Produces<SessionResult>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .WithName("RefreshSession");

        auth.MapPost("/logout", async (RefreshRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new LogoutCommand(body.RefreshToken), ct)).ToHttp())
            .AllowAnonymous()
            .Produces(StatusCodes.Status204NoContent)
            .WithName("Logout");

        auth.MapPost("/switch-tenant", async (SwitchTenantRequest body, HttpContext http, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new SwitchTenantCommand(body.TenantId, Device(http)), ct)).ToHttp())
            .RequireAuthorization()
            .Produces<SessionResult>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithName("SwitchTenant");

        // ---------- Minha conta ----------
        var me = api.MapGroup("/me").WithTags("Me").RequireAuthorization();

        me.MapGet("/context", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new GetMeContextQuery(), ct)).ToHttp())
            .Produces<MeContextDto>()
            .WithName("GetMeContext");

        me.MapPut("/password", async (ChangePasswordRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ChangePasswordCommand(body.CurrentPassword, body.NewPassword), ct)).ToHttp())
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .WithName("ChangePassword");

        me.MapPut("/pin", async (SetPinRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new SetPinCommand(body.CurrentPassword, body.Pin), ct)).ToHttp())
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .WithName("SetPin");

        me.MapPost("/mfa/setup", async (BeginMfaSetupRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new BeginMfaSetupCommand(body.CurrentPassword), ct)).ToHttp())
            .Produces<MfaSetupResult>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .WithName("BeginMfaSetup");

        me.MapPost("/mfa/confirm", async (ConfirmMfaSetupRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ConfirmMfaSetupCommand(body.Code), ct)).ToHttp())
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .WithName("ConfirmMfaSetup");

        me.MapPost("/mfa/disable", async (DisableMfaRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DisableMfaCommand(body.CurrentPassword, body.Code), ct)).ToHttp())
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("DisableMfa");

        // ---------- Equipe, papéis e autorização de supervisor ----------
        var identity = api.MapGroup("/identity").WithTags("Identity");

        identity.MapGet("/members", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListMembersQuery(), ct)).ToHttp())
            .RequirePermission(IdentityPermissions.UsersRead)
            .Produces<IReadOnlyList<MemberDto>>()
            .WithName("ListMembers");

        identity.MapPost("/members", async (AddMemberRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new AddMemberCommand(body.Name, body.Email, body.Phone, body.Password, body.RoleIds), ct))
                    .ToCreated(id => $"/api/v1/identity/members/{id}"))
            .RequirePermission(IdentityPermissions.UsersWrite)
            .Produces<Guid>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("AddMember");

        identity.MapPut("/members/{id:guid}", async (Guid id, UpdateMemberRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UpdateMemberCommand(id, body.RoleIds, body.EstablishmentIds ?? []), ct)).ToHttp())
            .RequirePermission(IdentityPermissions.UsersWrite)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("UpdateMember");

        identity.MapPost("/members/{id:guid}/suspend", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new SetMemberStatusCommand(id, false), ct)).ToHttp())
            .RequirePermission(IdentityPermissions.UsersWrite)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("SuspendMember");

        identity.MapPost("/members/{id:guid}/activate", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new SetMemberStatusCommand(id, true), ct)).ToHttp())
            .RequirePermission(IdentityPermissions.UsersWrite)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("ActivateMember");

        identity.MapGet("/roles", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListRolesQuery(), ct)).ToHttp())
            .RequirePermission(IdentityPermissions.RolesRead)
            .Produces<IReadOnlyList<RoleDto>>()
            .WithName("ListRoles");

        identity.MapPost("/roles", async (SaveRoleRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new SaveRoleCommand(null, body.Name, body.Permissions), ct)).ToCreated(id => $"/api/v1/identity/roles/{id}"))
            .RequirePermission(IdentityPermissions.RolesWrite)
            .Produces<Guid>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .WithName("CreateRole");

        identity.MapPut("/roles/{id:guid}", async (Guid id, SaveRoleRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new SaveRoleCommand(id, body.Name, body.Permissions), ct)).ToHttp())
            .RequirePermission(IdentityPermissions.RolesWrite)
            .Produces<Guid>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("UpdateRole");

        identity.MapDelete("/roles/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DeleteRoleCommand(id), ct)).ToHttp())
            .RequirePermission(IdentityPermissions.RolesWrite)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("DeleteRole");

        identity.MapGet("/permissions", (EndpointDataSource endpoints) =>
                TypedResults.Ok(endpoints.Endpoints
                    .SelectMany(e => e.Metadata.GetOrderedMetadata<RequiredPermissionMetadata>())
                    .Select(m => m.Permission)
                    .Distinct()
                    .Order(StringComparer.Ordinal)
                    .ToList()))
            .RequirePermission(IdentityPermissions.RolesRead)
            .Produces<List<string>>()
            .WithName("ListPermissions");

        identity.MapPost("/step-up", async (StepUpRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new StepUpCommand(body.Pin, body.Permission), ct)).ToHttp())
            .RequireAuthorization()
            .RequireRateLimiting(WebComposition.PublicRateLimit)
            .Produces<StepUpResult>()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithName("StepUp");
    }

    public async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        await services.GetRequiredService<IdentityDbContext>().Database.MigrateAsync(cancellationToken);

    private static string? Device(HttpContext http)
    {
        var agent = http.Request.Headers.UserAgent.ToString();
        return string.IsNullOrEmpty(agent) ? null : agent[..Math.Min(200, agent.Length)];
    }
}

public sealed record LoginRequest(string Login, string Password, Guid? TenantId, string? MfaCode = null);

public sealed record RefreshRequest(string RefreshToken);

public sealed record SwitchTenantRequest(Guid TenantId);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record SetPinRequest(string CurrentPassword, string Pin);

public sealed record BeginMfaSetupRequest(string CurrentPassword);

public sealed record ConfirmMfaSetupRequest(string Code);

public sealed record DisableMfaRequest(string CurrentPassword, string Code);

public sealed record AddMemberRequest(string Name, string? Email, string? Phone, string Password, IReadOnlyList<Guid> RoleIds);

public sealed record UpdateMemberRequest(IReadOnlyList<Guid> RoleIds, IReadOnlyList<Guid>? EstablishmentIds);

public sealed record SaveRoleRequest(string Name, IReadOnlyList<string> Permissions);

public sealed record StepUpRequest(string Pin, string Permission);
