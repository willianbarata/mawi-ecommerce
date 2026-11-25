namespace Orbe.Web.Auth;

/// <summary>Nomes de claims emitidas pelo módulo Identity.</summary>
public static class OrbeClaims
{
    public const string UserId = "sub";
    public const string TenantId = "tenant_id";
    public const string Permission = "perm";
    public const string DeviceId = "device_id";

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
