using System.Text.RegularExpressions;
using Orbe.Modules.Platform.Contracts;
using Orbe.SharedKernel.Domain;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.ValueObjects;

namespace Orbe.Modules.Platform.Domain.Tenants;

public enum TenantStatus
{
    Trial = 0,
    Active = 1,
    PastDue = 2,
    ReadOnly = 3,
    Suspended = 4,
    Canceled = 5,
}

/// <summary>
/// Conta contratante (docs/20 §20.1). Tabela da plataforma: não pertence a um tenant
/// (é o próprio tenant) — lida pela resolução de host, diretório e console.
/// </summary>
[TenantExempt]
public sealed partial class Tenant : Entity<Guid>
{
    public static readonly TimeSpan TrialDuration = TimeSpan.FromDays(14);
    public static readonly HashSet<string> ReservedSlugs =
    [
        "app", "api", "admin", "www", "console", "pdv", "status", "docs", "mail", "static", "cdn", "loja", "suporte", "blog", "ajuda",
    ];

    private List<TenantModule> _modules = [];
    private List<TenantDomain> _domains = [];

    private Tenant()
    {
    }

    private Tenant(Guid id, string name, string slug, string profileCode, string planCode, string? document, DateTimeOffset now)
        : base(id)
    {
        Name = name;
        Slug = slug;
        ProfileCode = profileCode;
        PlanCode = planCode;
        Document = document;
        Status = TenantStatus.Trial;
        CreatedAt = now;
        TrialEndsAt = now.Add(TrialDuration);
    }

    public string Name { get; private set; } = string.Empty;

    public string? LegalName { get; private set; }

    /// <summary>CPF ou CNPJ normalizado (opcional no cadastro).</summary>
    public string? Document { get; private set; }

    /// <summary>Subdomínio padrão: {slug}.orbe.app (RN-PLT-04).</summary>
    public string Slug { get; private set; } = string.Empty;

    public string ProfileCode { get; private set; } = string.Empty;

    public string PlanCode { get; private set; } = string.Empty;

    public TenantStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? TrialEndsAt { get; private set; }

    /// <summary>Data da primeira fatura em aberto (régua de inadimplência RN-PLT-02).</summary>
    public DateTimeOffset? PastDueSince { get; private set; }

    public DateTimeOffset? CanceledAt { get; private set; }

    public IReadOnlyList<TenantModule> Modules => _modules;

    public IReadOnlyList<TenantDomain> Domains => _domains;

    public static Result<Tenant> Create(Guid id, string name, string slug, string profileCode, string planCode, string? document, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 120)
        {
            return TenantErrors.InvalidName;
        }

        if (!IsValidSlug(slug))
        {
            return TenantErrors.InvalidSlug;
        }

        string? normalizedDocument = null;
        if (!string.IsNullOrWhiteSpace(document))
        {
            if (Cnpj.IsValid(document))
            {
                normalizedDocument = Cnpj.Create(document).Value.Value;
            }
            else if (Cpf.IsValid(document))
            {
                normalizedDocument = Cpf.Create(document).Value.Value;
            }
            else
            {
                return TenantErrors.InvalidDocument;
            }
        }

        return new Tenant(id, name.Trim(), slug, profileCode, planCode, normalizedDocument, now);
    }

    public static bool IsValidSlug(string? slug) =>
        slug is not null && SlugRegex().IsMatch(slug) && !ReservedSlugs.Contains(slug) && !slug.StartsWith('-') && !slug.EndsWith('-');

    /// <summary>Gera um slug a partir do nome: "Pizzaria do João" → "pizzaria-do-joao".</summary>
    public static string SlugFrom(string name)
    {
        var slug = Orbe.SharedKernel.ValueObjects.Slug.From(name).Value;
        if (slug.Length < 3)
        {
            slug = (slug + "-loja").TrimStart('-');
        }

        return slug.Length > 40 ? slug[..40].TrimEnd('-') : slug;
    }

    // ---------- Módulos ----------

    public bool HasModule(string code) =>
        ModuleCodes.Core.Contains(code) || _modules.Any(m => m.Code == code && m.Enabled);

    /// <summary>Liga um módulo (idempotente). Retorna true se mudou.</summary>
    public bool EnableModule(string code, string origin, DateTimeOffset now)
    {
        var existing = _modules.FirstOrDefault(m => m.Code == code);
        if (existing is { Enabled: true })
        {
            return false;
        }

        if (existing is null)
        {
            _modules.Add(new TenantModule(Id, code, origin, now));
        }
        else
        {
            existing.Enable(origin, now);
        }

        return true;
    }

    /// <summary>RN-PLT-03: desligar oculta funcionalidades, mas preserva dados.</summary>
    public bool DisableModule(string code, DateTimeOffset now)
    {
        var existing = _modules.FirstOrDefault(m => m.Code == code && m.Enabled);
        if (existing is null)
        {
            return false;
        }

        existing.Disable(now);
        return true;
    }

    // ---------- Domínios ----------

    public Result<TenantDomain> AddCustomDomain(string host, DateTimeOffset now)
    {
        var normalized = host.Trim().ToLowerInvariant().TrimEnd('.');
        if (normalized.StartsWith("www.", StringComparison.Ordinal))
        {
            normalized = normalized[4..];
        }

        if (!HostRegex().IsMatch(normalized))
        {
            return TenantErrors.InvalidHost;
        }

        if (_domains.Any(d => d.Host == normalized))
        {
            return TenantErrors.DomainAlreadyAdded;
        }

        var domain = new TenantDomain(Id, normalized, now);
        _domains.Add(domain);
        return domain;
    }

    // ---------- Assinatura e régua de inadimplência ----------

    public void Activate(DateTimeOffset now)
    {
        Status = TenantStatus.Active;
        PastDueSince = null;
        TrialEndsAt = null;
        _ = now;
    }

    public void MarkPastDue(DateTimeOffset since) => PastDueSince ??= since;

    public void Cancel(DateTimeOffset now)
    {
        Status = TenantStatus.Canceled;
        CanceledAt = now;
    }

    /// <summary>
    /// Recalcula o status pela régua (RN-PLT-02): +1 dia aviso (PastDue); +10 somente leitura; +30 suspenso.
    /// Trial vencido sem pagamento entra na mesma régua a partir do fim do trial. Retorna true se mudou.
    /// </summary>
    public bool ApplyDunning(DateTimeOffset now)
    {
        if (Status == TenantStatus.Canceled)
        {
            return false;
        }

        var since = PastDueSince ?? (Status == TenantStatus.Trial && TrialEndsAt <= now ? TrialEndsAt : null);
        if (since is null)
        {
            return false;
        }

        var days = (now - since.Value).TotalDays;
        var next = days switch
        {
            >= 30 => TenantStatus.Suspended,
            >= 10 => TenantStatus.ReadOnly,
            >= 1 => TenantStatus.PastDue,
            _ => Status,
        };

        if (next == Status)
        {
            return false;
        }

        Status = next;
        return true;
    }

    public bool AllowsWrites => Status is TenantStatus.Trial or TenantStatus.Active or TenantStatus.PastDue;

    public bool IsAccessible => Status is not (TenantStatus.Suspended or TenantStatus.Canceled);

    [GeneratedRegex("^[a-z0-9-]{3,40}$", RegexOptions.CultureInvariant)]
    private static partial Regex SlugRegex();

    [GeneratedRegex(@"^(?=.{4,253}$)([a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]{2,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex HostRegex();
}

[TenantExempt]
public sealed class TenantModule
{
    private TenantModule()
    {
    }

    internal TenantModule(Guid tenantId, string code, string origin, DateTimeOffset now)
    {
        TenantRef = tenantId;
        Code = code;
        Origin = origin;
        Enabled = true;
        EnabledAt = now;
    }

    public Guid TenantRef { get; private set; }

    public string Code { get; private set; } = string.Empty;

    /// <summary>plano | adicional | cortesia | perfil.</summary>
    public string Origin { get; private set; } = string.Empty;

    public bool Enabled { get; private set; }

    public DateTimeOffset EnabledAt { get; private set; }

    public DateTimeOffset? DisabledAt { get; private set; }

    internal void Enable(string origin, DateTimeOffset now)
    {
        Enabled = true;
        Origin = origin;
        EnabledAt = now;
        DisabledAt = null;
    }

    internal void Disable(DateTimeOffset now)
    {
        Enabled = false;
        DisabledAt = now;
    }
}

public enum DomainStatus
{
    PendingVerification = 0,
    Verified = 1,
    Failed = 2,
}

/// <summary>Domínio próprio do tenant (RN-PLT-05: só ativa após verificação de DNS).</summary>
[TenantExempt]
public sealed class TenantDomain
{
    private TenantDomain()
    {
    }

    internal TenantDomain(Guid tenantId, string host, DateTimeOffset now)
    {
        Id = Ids.New();
        TenantRef = tenantId;
        Host = host;
        Status = DomainStatus.PendingVerification;
        VerificationToken = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        CreatedAt = now;
    }

    public Guid Id { get; private set; }

    public Guid TenantRef { get; private set; }

    public string Host { get; private set; } = string.Empty;

    public DomainStatus Status { get; private set; }

    /// <summary>Valor esperado no registro TXT _orbe-verify.{host}.</summary>
    public string VerificationToken { get; private set; } = string.Empty;

    public bool IsPrimary { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? VerifiedAt { get; private set; }

    public void MarkVerified(DateTimeOffset now)
    {
        Status = DomainStatus.Verified;
        VerifiedAt = now;
    }

    public void MarkFailed() => Status = DomainStatus.Failed;
}

public static class TenantErrors
{
    public static readonly Error InvalidName = Error.Validation("platform.tenant.invalid_name", "Informe o nome do negócio (até 120 caracteres).");
    public static readonly Error InvalidSlug = Error.Validation("platform.tenant.invalid_slug", "Endereço inválido: use de 3 a 40 letras minúsculas, números ou hífen.");
    public static readonly Error SlugTaken = Error.Conflict("platform.tenant.slug_taken", "Este endereço já está em uso.");
    public static readonly Error InvalidDocument = Error.Validation("platform.tenant.invalid_document", "CPF ou CNPJ inválido.");
    public static readonly Error UnknownProfile = Error.Validation("platform.tenant.unknown_profile", "Segmento de negócio não encontrado.");
    public static readonly Error UnknownModule = Error.Validation("platform.module.unknown", "Módulo inexistente.");
    public static readonly Error CoreModule = Error.Conflict("platform.module.core", "Módulos do núcleo não podem ser desligados.");
    public static readonly Error NotFound = Error.NotFound("platform.tenant.not_found", "Conta não encontrada.");
    public static readonly Error InvalidHost = Error.Validation("platform.domain.invalid_host", "Domínio inválido. Exemplo: minhaloja.com.br");
    public static readonly Error DomainAlreadyAdded = Error.Conflict("platform.domain.already_added", "Este domínio já foi adicionado.");
    public static readonly Error DomainTaken = Error.Conflict("platform.domain.taken", "Este domínio já está em uso por outra conta.");
    public static readonly Error DomainNotFound = Error.NotFound("platform.domain.not_found", "Domínio não encontrado.");
    public static readonly Error DomainNotVerified = Error.Validation("platform.domain.not_verified", "Registro DNS não encontrado. Confira as instruções e tente de novo em alguns minutos.");
    public static readonly Error ReadOnly = Error.Forbidden("tenant_read_only", "Conta em modo somente leitura por pendência financeira. Regularize em Minha assinatura.");
    public static readonly Error Suspended = Error.Forbidden("tenant_suspended", "Conta suspensa. Fale com o suporte para reativar.");
}
