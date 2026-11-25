using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Orbe.Application.Abstractions;
using Orbe.Application.Events;
using Orbe.Application.Messaging;
using Orbe.Application.Pagination;
using Orbe.Modules.Audit.Contracts;
using Orbe.Modules.Identity.Contracts;
using Orbe.Modules.Platform.Contracts;
using Orbe.Modules.Platform.Domain.Catalog;
using Orbe.Modules.Platform.Domain.Tenants;
using Orbe.SharedKernel.Domain;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.Time;

namespace Orbe.Modules.Platform.Application.Tenants;

// ---------- Portas ----------

public interface ITenantRepository
{
    Task<Tenant?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> SlugExistsAsync(string slug, CancellationToken cancellationToken);

    Task<bool> HostInUseAsync(string host, CancellationToken cancellationToken);

    Task<PagedResult<Tenant>> SearchAsync(string? search, TenantStatus? status, PageRequest page, CancellationToken cancellationToken);

    Task<IReadOnlyList<Tenant>> GetForDunningAsync(CancellationToken cancellationToken);

    void Add(Tenant tenant);

    void Remove(Tenant tenant);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

/// <summary>Verificação do registro TXT de domínio próprio (implementação real com cliente DNS; fake em dev/testes).</summary>
public interface IDnsVerifier
{
    Task<bool> HasTxtRecordAsync(string name, string expectedValue, CancellationToken cancellationToken);
}

/// <summary>Cache de status e módulos por tenant; invalidado quando algo muda.</summary>
public interface ITenantCache
{
    void Invalidate(Guid tenantId);
}

// ---------- Catálogo público ----------

public sealed record ProfileDto(string Code, string Name, string Description, string[] DefaultModules, IReadOnlyDictionary<string, string> Terminology);

public sealed record SegmentDto(string Name, string ProfileCode, string ProfileName);

public sealed record PlanDto(string Code, string Name, decimal MonthlyPrice, int MaxCommercialModules, int MaxUsers, int MaxEstablishments);

public sealed record GetCatalogQuery : IQuery<CatalogDto>;

public sealed record CatalogDto(IReadOnlyList<ProfileDto> Profiles, IReadOnlyList<PlanDto> Plans, IReadOnlyList<string> CommercialModules);

internal sealed class GetCatalogHandler : IQueryHandler<GetCatalogQuery, CatalogDto>
{
    public Task<Result<CatalogDto>> Handle(GetCatalogQuery request, CancellationToken cancellationToken) =>
        Task.FromResult<Result<CatalogDto>>(new CatalogDto(
            BusinessCatalog.Profiles.Select(p => new ProfileDto(p.Code, p.Name, p.Description, p.DefaultModules, p.Terminology)).ToList(),
            BusinessCatalog.Plans.Select(p => new PlanDto(p.Code, p.Name, p.MonthlyPrice, p.MaxCommercialModules, p.MaxUsers, p.MaxEstablishments)).ToList(),
            ModuleCodes.Commercial));
}

public sealed record SearchSegmentsQuery(string? Query) : IQuery<IReadOnlyList<SegmentDto>>;

internal sealed class SearchSegmentsHandler : IQueryHandler<SearchSegmentsQuery, IReadOnlyList<SegmentDto>>
{
    public Task<Result<IReadOnlyList<SegmentDto>>> Handle(SearchSegmentsQuery request, CancellationToken cancellationToken)
    {
        IReadOnlyList<SegmentDto> result = BusinessCatalog.SearchSegments(request.Query)
            .Select(s => new SegmentDto(s.Name, s.ProfileCode, BusinessCatalog.FindProfile(s.ProfileCode)!.Name))
            .ToList();
        return Task.FromResult(Result.Success(result));
    }
}

// ---------- Cadastro público (onboarding) ----------

public sealed record SignupResult(Guid TenantId, string Slug, DateTimeOffset? TrialEndsAt);

public sealed record SignupCommand(
    string BusinessName,
    string ProfileCode,
    string OwnerName,
    string? Email,
    string? Phone,
    string Password,
    string? Document = null,
    string? Slug = null) : ICommand<SignupResult>;

internal sealed class SignupValidator : AbstractValidator<SignupCommand>
{
    public SignupValidator()
    {
        RuleFor(x => x.BusinessName).NotEmpty().WithMessage("Informe o nome do negócio.").MaximumLength(120);
        RuleFor(x => x.OwnerName).NotEmpty().WithMessage("Informe seu nome.").MaximumLength(120);
        RuleFor(x => x.ProfileCode).NotEmpty().WithMessage("Escolha o segmento do negócio.");
        RuleFor(x => x.Password).NotEmpty().WithMessage("Crie uma senha.");
        RuleFor(x => x).Must(x => !string.IsNullOrWhiteSpace(x.Email) || !string.IsNullOrWhiteSpace(x.Phone))
            .WithName("email").WithMessage("Informe e-mail ou celular.");
    }
}

/// <summary>
/// Cadastro self-service (docs/20 §20.1, passos 1–2): cria o tenant em trial com os módulos do perfil
/// e o proprietário. Se a criação do proprietário falhar, o tenant é removido (sem conta órfã).
/// </summary>
internal sealed class SignupHandler(
    ITenantRepository tenants,
    IServiceScopeFactory scopeFactory,
    IEventBus bus,
    IClock clock) : ICommandHandler<SignupCommand, SignupResult>
{
    public async Task<Result<SignupResult>> Handle(SignupCommand request, CancellationToken cancellationToken)
    {
        var profile = BusinessCatalog.FindProfile(request.ProfileCode);
        if (profile is null)
        {
            return TenantErrors.UnknownProfile;
        }

        var slug = request.Slug?.Trim().ToLowerInvariant();
        if (!string.IsNullOrEmpty(slug))
        {
            if (!Tenant.IsValidSlug(slug))
            {
                return TenantErrors.InvalidSlug;
            }

            if (await tenants.SlugExistsAsync(slug, cancellationToken))
            {
                return TenantErrors.SlugTaken;
            }
        }
        else
        {
            slug = await UniqueSlugAsync(Tenant.SlugFrom(request.BusinessName), cancellationToken);
        }

        var now = clock.UtcNow;
        var created = Tenant.Create(Ids.New(), request.BusinessName, slug, profile.Code, BusinessCatalog.TrialPlan, request.Document, now);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var tenant = created.Value;
        var plan = BusinessCatalog.FindPlan(tenant.PlanCode)!;
        foreach (var module in profile.DefaultModules.Take(plan.MaxCommercialModules))
        {
            tenant.EnableModule(module, "perfil", now);
        }

        tenants.Add(tenant);
        await tenants.SaveChangesAsync(cancellationToken);

        // O proprietário é criado no escopo do novo tenant (filtro global e RLS valem).
        Result<Guid> owner;
        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(tenant.Id);
            owner = await scope.ServiceProvider.GetRequiredService<IIdentityModule>()
                .CreateOwnerAsync(request.OwnerName, request.Email, request.Phone, request.Password, cancellationToken);
        }

        if (owner.IsFailure)
        {
            tenants.Remove(tenant);
            await tenants.SaveChangesAsync(cancellationToken);
            return owner.Error;
        }

        bus.Publish(new TenantCreatedIntegrationEvent(tenant.Id, tenant.Name, tenant.ProfileCode, tenant.Slug));
        foreach (var module in tenant.Modules)
        {
            bus.Publish(new ModuleEnabledIntegrationEvent(tenant.Id, module.Code));
        }

        await tenants.SaveChangesAsync(cancellationToken);
        return new SignupResult(tenant.Id, tenant.Slug, tenant.TrialEndsAt);
    }

    private async Task<string> UniqueSlugAsync(string baseSlug, CancellationToken cancellationToken)
    {
        var candidate = Tenant.IsValidSlug(baseSlug) ? baseSlug : $"{baseSlug}-loja";
        for (var i = 2; await tenants.SlugExistsAsync(candidate, cancellationToken); i++)
        {
            var suffix = $"-{i}";
            candidate = (baseSlug.Length + suffix.Length > 40 ? baseSlug[..(40 - suffix.Length)] : baseSlug) + suffix;
        }

        return candidate;
    }
}

// ---------- Conta atual (tenant) ----------

public sealed record DomainDto(Guid Id, string Host, string Status, bool IsPrimary, string VerificationRecordName, string VerificationRecordValue, string CnameTarget);

public sealed record TenantSummaryDto(
    Guid Id,
    string Name,
    string Slug,
    string ProfileCode,
    string PlanCode,
    string Status,
    DateTimeOffset? TrialEndsAt,
    bool AllowsWrites,
    IReadOnlyList<string> EnabledModules,
    IReadOnlyList<DomainDto> Domains);

public sealed record GetCurrentTenantQuery : IQuery<TenantSummaryDto>;

internal sealed class GetCurrentTenantHandler(ITenantContext context, ITenantRepository tenants) : IQueryHandler<GetCurrentTenantQuery, TenantSummaryDto>
{
    public async Task<Result<TenantSummaryDto>> Handle(GetCurrentTenantQuery request, CancellationToken cancellationToken)
    {
        var tenant = await tenants.GetAsync(context.RequireTenantId(), cancellationToken);
        return tenant is null ? TenantErrors.NotFound : ToDto(tenant);
    }

    internal static TenantSummaryDto ToDto(Tenant t) => new(
        t.Id,
        t.Name,
        t.Slug,
        t.ProfileCode,
        t.PlanCode,
        t.Status.ToString(),
        t.TrialEndsAt,
        t.AllowsWrites,
        t.Modules.Where(m => m.Enabled).Select(m => m.Code).Order(StringComparer.Ordinal).ToList(),
        t.Domains.Select(d => new DomainDto(d.Id, d.Host, d.Status.ToString(), d.IsPrimary, $"_orbe-verify.{d.Host}", d.VerificationToken, "lojas.orbe.app")).ToList());
}

public sealed record SetModuleCommand(string ModuleCode, bool Enabled) : ICommand;

internal sealed class SetModuleHandler(ITenantContext context, ITenantRepository tenants, ITenantCache cache, IEventBus bus, IClock clock, IAuditLog audit)
    : ICommandHandler<SetModuleCommand>
{
    public static readonly Error PlanLimit = Error.Conflict("platform.module.plan_limit", "Seu plano atingiu o limite de módulos. Faça upgrade para ativar mais.");

    public async Task<Result> Handle(SetModuleCommand request, CancellationToken cancellationToken)
    {
        if (ModuleCodes.Core.Contains(request.ModuleCode))
        {
            return TenantErrors.CoreModule;
        }

        if (!ModuleCodes.Commercial.Contains(request.ModuleCode))
        {
            return TenantErrors.UnknownModule;
        }

        var tenant = await tenants.GetAsync(context.RequireTenantId(), cancellationToken);
        if (tenant is null)
        {
            return TenantErrors.NotFound;
        }

        var now = clock.UtcNow;
        if (request.Enabled)
        {
            var plan = BusinessCatalog.FindPlan(tenant.PlanCode)!;
            if (!tenant.HasModule(request.ModuleCode) && tenant.Modules.Count(m => m.Enabled) >= plan.MaxCommercialModules)
            {
                return PlanLimit;
            }

            if (tenant.EnableModule(request.ModuleCode, "adicional", now))
            {
                bus.Publish(new ModuleEnabledIntegrationEvent(tenant.Id, request.ModuleCode));
            }
        }
        else if (tenant.DisableModule(request.ModuleCode, now))
        {
            bus.Publish(new ModuleDisabledIntegrationEvent(tenant.Id, request.ModuleCode));
        }

        await tenants.SaveChangesAsync(cancellationToken);
        cache.Invalidate(tenant.Id);
        var state = request.Enabled ? "ativado" : "desativado";
        await audit.RecordAsync(AuditActions.ModuleToggled, "module", request.ModuleCode, $"Módulo {request.ModuleCode} {state}", null, cancellationToken);
        return Result.Success();
    }
}

public sealed record AddDomainCommand(string Host) : ICommand<DomainDto>;

internal sealed class AddDomainHandler(ITenantContext context, ITenantRepository tenants, IClock clock) : ICommandHandler<AddDomainCommand, DomainDto>
{
    public async Task<Result<DomainDto>> Handle(AddDomainCommand request, CancellationToken cancellationToken)
    {
        var tenant = await tenants.GetAsync(context.RequireTenantId(), cancellationToken);
        if (tenant is null)
        {
            return TenantErrors.NotFound;
        }

        var added = tenant.AddCustomDomain(request.Host ?? string.Empty, clock.UtcNow);
        if (added.IsFailure)
        {
            return added.Error;
        }

        if (await tenants.HostInUseAsync(added.Value.Host, cancellationToken))
        {
            return TenantErrors.DomainTaken;
        }

        await tenants.SaveChangesAsync(cancellationToken);
        return GetCurrentTenantHandler.ToDto(tenant).Domains.Single(d => d.Id == added.Value.Id);
    }
}

public sealed record VerifyDomainCommand(Guid DomainId) : ICommand<DomainDto>;

/// <summary>RN-PLT-05 / CA-PLT-03: só ativa o domínio quando o TXT de verificação existe.</summary>
internal sealed class VerifyDomainHandler(ITenantContext context, ITenantRepository tenants, IDnsVerifier dns, ITenantCache cache, IClock clock)
    : ICommandHandler<VerifyDomainCommand, DomainDto>
{
    public async Task<Result<DomainDto>> Handle(VerifyDomainCommand request, CancellationToken cancellationToken)
    {
        var tenant = await tenants.GetAsync(context.RequireTenantId(), cancellationToken);
        var domain = tenant?.Domains.FirstOrDefault(d => d.Id == request.DomainId);
        if (tenant is null || domain is null)
        {
            return TenantErrors.DomainNotFound;
        }

        if (!await dns.HasTxtRecordAsync($"_orbe-verify.{domain.Host}", domain.VerificationToken, cancellationToken))
        {
            domain.MarkFailed();
            await tenants.SaveChangesAsync(cancellationToken);
            return TenantErrors.DomainNotVerified;
        }

        domain.MarkVerified(clock.UtcNow);
        await tenants.SaveChangesAsync(cancellationToken);
        cache.Invalidate(tenant.Id);
        return GetCurrentTenantHandler.ToDto(tenant).Domains.Single(d => d.Id == domain.Id);
    }
}

// ---------- Console (super admin) ----------

public sealed record ConsoleTenantDto(Guid Id, string Name, string Slug, string ProfileCode, string PlanCode, string Status, DateTimeOffset CreatedAt, DateTimeOffset? TrialEndsAt, int Modules);

public sealed record SearchTenantsQuery(string? Search, string? Status, int Page = 1, int PageSize = 25) : IQuery<PagedResult<ConsoleTenantDto>>;

internal sealed class SearchTenantsHandler(ITenantRepository tenants) : IQueryHandler<SearchTenantsQuery, PagedResult<ConsoleTenantDto>>
{
    public async Task<Result<PagedResult<ConsoleTenantDto>>> Handle(SearchTenantsQuery request, CancellationToken cancellationToken)
    {
        TenantStatus? status = Enum.TryParse<TenantStatus>(request.Status, true, out var parsed) ? parsed : null;
        var page = await tenants.SearchAsync(request.Search, status, new PageRequest(request.Page, request.PageSize), cancellationToken);
        return new PagedResult<ConsoleTenantDto>(
            page.Items.Select(t => new ConsoleTenantDto(t.Id, t.Name, t.Slug, t.ProfileCode, t.PlanCode, t.Status.ToString(), t.CreatedAt, t.TrialEndsAt, t.Modules.Count(m => m.Enabled))).ToList(),
            page.Page,
            page.PageSize,
            page.TotalCount);
    }
}

public sealed record SetTenantStatusCommand(Guid TenantId, string Action) : ICommand;

internal sealed class SetTenantStatusHandler(ITenantRepository tenants, ITenantCache cache, IEventBus bus, IClock clock) : ICommandHandler<SetTenantStatusCommand>
{
    public async Task<Result> Handle(SetTenantStatusCommand request, CancellationToken cancellationToken)
    {
        var tenant = await tenants.GetAsync(request.TenantId, cancellationToken);
        if (tenant is null)
        {
            return TenantErrors.NotFound;
        }

        var now = clock.UtcNow;
        switch (request.Action)
        {
            case "activate":
                tenant.Activate(now);
                break;
            case "cancel":
                tenant.Cancel(now);
                break;
            case "past-due":
                tenant.MarkPastDue(now);
                tenant.ApplyDunning(now);
                break;
            default:
                return Error.Validation("platform.tenant.invalid_action", "Ação inválida: use activate, cancel ou past-due.");
        }

        bus.Publish(new TenantStatusChangedIntegrationEvent(tenant.Id, tenant.Status.ToString()));
        await tenants.SaveChangesAsync(cancellationToken);
        cache.Invalidate(tenant.Id);
        return Result.Success();
    }
}

/// <summary>Executado diariamente pelo Worker: aplica a régua de inadimplência em todos os tenants.</summary>
public sealed record RunDunningCommand : ICommand<int>;

internal sealed class RunDunningHandler(ITenantRepository tenants, ITenantCache cache, IEventBus bus, IClock clock) : ICommandHandler<RunDunningCommand, int>
{
    public async Task<Result<int>> Handle(RunDunningCommand request, CancellationToken cancellationToken)
    {
        var changed = 0;
        foreach (var tenant in await tenants.GetForDunningAsync(cancellationToken))
        {
            if (tenant.ApplyDunning(clock.UtcNow))
            {
                changed++;
                bus.Publish(new TenantStatusChangedIntegrationEvent(tenant.Id, tenant.Status.ToString()));
                cache.Invalidate(tenant.Id);
            }
        }

        await tenants.SaveChangesAsync(cancellationToken);
        return changed;
    }
}
