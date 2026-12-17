namespace Mawi.Modules.Storefront.Contracts;

/// <summary>Aparência, páginas, menus, banners, políticas e domínio da loja.</summary>
public static class StorefrontPermissions
{
    public const string Manage = "ecommerce.storefront.manage";
}

public record StorefrontResolution(
    Guid TenantId,
    Guid StorefrontId,
    string Name,
    string Type,
    string Status,
    bool IsPublished,
    string PrimaryDomain,
    string? CustomDomain,
    Guid? EstablishmentId,
    string DefaultLanguage,
    string Currency,
    string? WhatsAppNumber);

public interface IStorefrontHostResolver
{
    Task<StorefrontResolution?> ResolveByHostAsync(string host, CancellationToken ct = default);
}

/// <summary>Endereço público da loja da empresa atual (links em mensagens: reserva, pedido). Null sem loja/domínio.</summary>
public interface IStorefrontLinks
{
    Task<string?> GetPublicBaseUrlAsync(CancellationToken ct = default);
}

public record StorefrontPublicDto(
    Guid Id,
    string Name,
    string? Description,
    string Type,
    string Status,
    string PrimaryDomain,
    string? CustomDomain,
    string DefaultLanguage,
    string Currency,
    string? DefaultSeoTitle,
    string? DefaultSeoDescription,
    string? MetaPixelId,
    string? GoogleAnalyticsId,
    string? GoogleAdsId,
    string? TikTokPixelId,
    string? WhatsAppNumber,
    string? MaintenanceMessage,
    StorefrontThemeDto? Theme,
    IReadOnlyList<StorefrontMenuDto> Menus,
    IReadOnlyList<StorefrontBannerDto> Banners,
    StorefrontCompanyDto? Company = null);

/// <summary>Identificação do vendedor exigida no comércio eletrônico (Decreto 7.962/2013, art. 2º): razão social, CNPJ, endereço e contato.</summary>
public record StorefrontCompanyDto(string Name, string? Document, string? AddressLine, string? Email, string? Phone);

public record StorefrontThemeDto(
    Guid Id,
    string Preset,
    string PrimaryColor,
    string SecondaryColor,
    string AccentColor,
    string BackgroundColor,
    string TextColor,
    string FontFamily,
    string BorderRadius,
    string CardStyle,
    string? LogoUrl,
    string? FaviconUrl,
    string? CustomCss);

public record StorefrontMenuDto(
    Guid Id,
    string Location,
    string Name,
    string ItemsJson);

public record StorefrontBannerDto(
    Guid Id,
    string Title,
    string? Subtitle,
    string ImageUrl,
    string? MobileImageUrl,
    string? LinkUrl,
    string? ButtonText,
    string Position,
    int SortOrder);

public record StorefrontBlockDto(
    Guid Id,
    string Type,
    string? Title,
    string? Subtitle,
    string SettingsJson,
    int SortOrder,
    bool IsVisible);

public record StorefrontPagePublicDto(
    Guid Id,
    string Slug,
    string Title,
    string? SeoTitle,
    string? SeoDescription,
    IReadOnlyList<StorefrontBlockDto> Blocks);

public record StorefrontPolicyPublicDto(
    string Type,
    string Title,
    string Content,
    DateTimeOffset LastUpdated);

public record StorefrontRedirectDto(
    string SourcePath,
    string TargetPath,
    bool IsPermanent);
