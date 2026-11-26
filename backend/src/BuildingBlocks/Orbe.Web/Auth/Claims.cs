namespace Orbe.Web.Auth;

/// <summary>Nomes de claims emitidas pelo módulo Identity.</summary>
public static class OrbeClaims
{
    public const string UserId = "sub";
    public const string TenantId = "tenant_id";
    public const string Permission = "perm";
    public const string DeviceId = "device_id";

    /// <summary>Escopo do token: "platform" para a equipe da plataforma (console).</summary>
    public const string Scope = "scope";

    /// <summary>Method of Authentication Reference: "mfa" quando autenticado com TOTP.</summary>
    public const string AuthenticationMethod = "amr";
    public const string MfaAuthenticationMethod = "mfa";

    /// <summary>Permissão curinga do proprietário.</summary>
    public const string AllPermissions = "*";
}

public sealed class JwtOptions
{
    public const string Section = "Jwt";

    public string Issuer { get; set; } = "orbe";

    public string Audience { get; set; } = "orbe-api";

    /// <summary>Chave simétrica (mín. 32 bytes). Em produção vem do cofre de segredos.</summary>
    public string SigningKey { get; set; } = string.Empty;

    public int AccessTokenMinutes { get; set; } = 15;
}

/// <summary>
/// Acesso da equipe da plataforma (console). Separado das permissões de tenant:
/// o "*" do proprietário de uma conta NUNCA dá acesso ao console.
/// </summary>
public static class PlatformAdmin
{
    public const string Policy = "platform-admin";
    public const string Scope = "platform";

    public static TBuilder RequirePlatformAdmin<TBuilder>(this TBuilder builder)
        where TBuilder : Microsoft.AspNetCore.Builder.IEndpointConventionBuilder =>
        Microsoft.AspNetCore.Builder.AuthorizationEndpointConventionBuilderExtensions.RequireAuthorization(builder, Policy);
}
