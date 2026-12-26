using System.Text.Json;
using Microsoft.Extensions.Logging;
using Mawi.Application.Abstractions;
using Mawi.Application.Messaging;
using Mawi.Modules.Organization.Contracts;
using Mawi.Modules.Storefront.Contracts;
using Mawi.Modules.Storefront.Domain;
using Mawi.SharedKernel.Results;

namespace Mawi.Modules.Storefront.Application;

// ---------- Repositories and Ports ----------

public interface IStorefrontRepository
{
    Task<Domain.Storefront?> GetCurrentAsync(CancellationToken ct = default);
    Task<Domain.Storefront?> GetByDomainAsync(string domain, CancellationToken ct = default);
    void Add(Domain.Storefront storefront);
    Task SaveChangesAsync(CancellationToken ct = default);
}

/// <summary>Índice global de domínios (ADR-008). Único ponto de leitura entre empresas da vitrine.</summary>
public interface IStorefrontDomainIndex
{
    Task<Guid?> FindTenantAsync(string host, CancellationToken ct = default);

    /// <summary>true = o domínio já pertence a outra vitrine (de qualquer empresa).</summary>
    Task<bool> IsTakenAsync(string host, Guid exceptStorefrontId, CancellationToken ct = default);

    /// <summary>Atualiza os domínios da vitrine no índice (grava junto com a vitrine).</summary>
    Task SyncAsync(Domain.Storefront storefront, CancellationToken ct = default);
}

public interface IStorefrontThemeRepository
{
    Task<StorefrontTheme?> GetByStorefrontIdAsync(Guid storefrontId, CancellationToken ct = default);
    void Add(StorefrontTheme theme);
    Task SaveChangesAsync(CancellationToken ct = default);
}

public interface IStorefrontPageRepository
{
    Task<IReadOnlyList<StorefrontPage>> ListByStorefrontIdAsync(Guid storefrontId, CancellationToken ct = default);
    Task<StorefrontPage?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<StorefrontPage?> GetBySlugAsync(Guid storefrontId, string slug, CancellationToken ct = default);
    void Add(StorefrontPage page);
    void Delete(StorefrontPage page);
    Task SaveChangesAsync(CancellationToken ct = default);
}

public interface IStorefrontMenuRepository
{
    Task<IReadOnlyList<StorefrontMenu>> ListByStorefrontIdAsync(Guid storefrontId, CancellationToken ct = default);
    Task<StorefrontMenu?> GetByLocationAsync(Guid storefrontId, MenuLocation location, CancellationToken ct = default);
    Task<StorefrontMenu?> GetByIdAsync(Guid id, CancellationToken ct = default);
    void Add(StorefrontMenu menu);
    void Delete(StorefrontMenu menu);
    Task SaveChangesAsync(CancellationToken ct = default);
}

public interface IStorefrontBannerRepository
{
    Task<IReadOnlyList<StorefrontBanner>> ListByStorefrontIdAsync(Guid storefrontId, bool activeOnly, CancellationToken ct = default);
    Task<StorefrontBanner?> GetByIdAsync(Guid id, CancellationToken ct = default);
    void Add(StorefrontBanner banner);
    void Delete(StorefrontBanner banner);
    Task SaveChangesAsync(CancellationToken ct = default);
}

public interface IStorefrontRedirectRepository
{
    Task<IReadOnlyList<StorefrontRedirect>> ListByStorefrontIdAsync(Guid storefrontId, CancellationToken ct = default);
    Task<StorefrontRedirect?> GetBySourcePathAsync(Guid storefrontId, string sourcePath, CancellationToken ct = default);
    Task<StorefrontRedirect?> GetByIdAsync(Guid id, CancellationToken ct = default);
    void Add(StorefrontRedirect redirect);
    void Delete(StorefrontRedirect redirect);
    Task SaveChangesAsync(CancellationToken ct = default);
}

public interface IStorefrontPolicyRepository
{
    Task<IReadOnlyList<StorefrontPolicy>> ListByStorefrontIdAsync(Guid storefrontId, CancellationToken ct = default);
    Task<StorefrontPolicy?> GetByTypeAsync(Guid storefrontId, PolicyType type, CancellationToken ct = default);
    Task<StorefrontPolicy?> GetByIdAsync(Guid id, CancellationToken ct = default);
    void Add(StorefrontPolicy policy);
    Task SaveChangesAsync(CancellationToken ct = default);
}

public interface IStorefrontCacheService
{
    Task<T?> GetAsync<T>(string key, CancellationToken ct = default);
    Task SetAsync<T>(string key, T value, TimeSpan? ttl = null, CancellationToken ct = default);
    Task InvalidateAsync(string key, CancellationToken ct = default);
    Task InvalidateStorefrontAsync(Guid storefrontId, string primaryDomain, string? customDomain = null, CancellationToken ct = default);
}

// ---------- Links públicos ----------

/// <summary>Domínio principal da loja da empresa atual; em desenvolvimento (*.localhost) usa a porta da loja local.</summary>
public sealed class StorefrontLinks(IStorefrontRepository storefrontRepo) : IStorefrontLinks
{
    public async Task<string?> GetPublicBaseUrlAsync(CancellationToken ct = default)
    {
        var domain = (await storefrontRepo.GetCurrentAsync(ct))?.PrimaryDomain;
        if (string.IsNullOrWhiteSpace(domain))
        {
            return null;
        }

        return domain.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase) ? $"http://{domain}:3001" : $"https://{domain}";
    }
}

// ---------- Host Resolution & Caching ----------

public sealed class StorefrontHostResolver(
    IStorefrontRepository storefrontRepo,
    IStorefrontCacheService cache,
    ILogger<StorefrontHostResolver> logger) : IStorefrontHostResolver
{
    public async Task<StorefrontResolution?> ResolveByHostAsync(string host, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(host))
            return null;

        var normalizedHost = Domain.Storefront.NormalizeDomain(host);
        var cacheKey = $"storefront:host:{normalizedHost}";

        var cached = await cache.GetAsync<StorefrontResolution>(cacheKey, ct);
        if (cached is not null)
            return cached;

        var storefront = await storefrontRepo.GetByDomainAsync(normalizedHost, ct);
        if (storefront is null)
        {
            logger.LogDebug("Nenhum storefront localizado para o host '{Host}'", normalizedHost);
            return null;
        }

        var resolution = new StorefrontResolution(
            storefront.TenantId,
            storefront.Id,
            storefront.Name,
            storefront.Type.ToString(),
            storefront.Status.ToString(),
            storefront.IsPublished,
            storefront.PrimaryDomain,
            storefront.CustomDomain,
            storefront.EstablishmentId,
            storefront.DefaultLanguage,
            storefront.Currency,
            storefront.WhatsAppNumber);

        await cache.SetAsync(cacheKey, resolution, TimeSpan.FromMinutes(10), ct);
        return resolution;
    }
}

// ---------- Public DTOs & Use Cases (F4-BE-02) ----------

public sealed class GetPublicStoreQueryHandler(
    IStorefrontHostResolver hostResolver,
    IStorefrontRepository storefrontRepo,
    IStorefrontThemeRepository themeRepo,
    IStorefrontMenuRepository menuRepo,
    IStorefrontBannerRepository bannerRepo,
    IStorefrontCacheService cache,
    IOrganizationQueries organization)
{
    public async Task<Result<StorefrontPublicDto>> HandleAsync(string host, CancellationToken ct = default)
    {
        var resolution = await hostResolver.ResolveByHostAsync(host, ct);
        if (resolution is null)
            return Result.Failure<StorefrontPublicDto>(Error.NotFound("Storefront.NotFound", "Loja não encontrada para este domínio."));

        var cacheKey = $"storefront:public:{resolution.StorefrontId}";
        var cached = await cache.GetAsync<StorefrontPublicDto>(cacheKey, ct);
        if (cached is not null)
            return Result.Success(cached);

        var storefront = await storefrontRepo.GetByDomainAsync(resolution.PrimaryDomain, ct);
        if (storefront is null)
            return Result.Failure<StorefrontPublicDto>(Error.NotFound("Storefront.NotFound", "Loja não encontrada."));

        var theme = await themeRepo.GetByStorefrontIdAsync(storefront.Id, ct);
        var menus = await menuRepo.ListByStorefrontIdAsync(storefront.Id, ct);
        var banners = await bannerRepo.ListByStorefrontIdAsync(storefront.Id, activeOnly: true, ct);

        var themeDto = theme is null ? null : new StorefrontThemeDto(
            theme.Id,
            theme.Preset,
            theme.PrimaryColor,
            theme.SecondaryColor,
            theme.AccentColor,
            theme.BackgroundColor,
            theme.TextColor,
            theme.FontFamily,
            theme.BorderRadius,
            theme.CardStyle,
            theme.LogoUrl,
            theme.FaviconUrl,
            theme.CustomCss);

        var menuDtos = menus.Select(m => new StorefrontMenuDto(
            m.Id,
            m.Location.ToString(),
            m.Name,
            m.ItemsJson)).ToList();

        var bannerDtos = banners.Select(b => new StorefrontBannerDto(
            b.Id,
            b.Title,
            b.Subtitle,
            b.ImageUrl,
            b.MobileImageUrl,
            b.LinkUrl,
            b.ButtonText,
            b.Position.ToString(),
            b.SortOrder)).ToList();

        var publicDto = new StorefrontPublicDto(
            storefront.Id,
            storefront.Name,
            storefront.Description,
            storefront.Type.ToString(),
            storefront.Status.ToString(),
            storefront.PrimaryDomain,
            storefront.CustomDomain,
            storefront.DefaultLanguage,
            storefront.Currency,
            storefront.DefaultSeoTitle,
            storefront.DefaultSeoDescription,
            storefront.MetaPixelId,
            storefront.GoogleAnalyticsId,
            storefront.GoogleAdsId,
            storefront.TikTokPixelId,
            storefront.WhatsAppNumber,
            storefront.MaintenanceMessage,
            themeDto,
            menuDtos,
            bannerDtos,
            await CompanyAsync(storefront.EstablishmentId, ct));

        await cache.SetAsync(cacheKey, publicDto, TimeSpan.FromMinutes(10), ct);
        return Result.Success(publicDto);
    }

    private async Task<StorefrontCompanyDto?> CompanyAsync(Guid? establishmentId, CancellationToken ct)
    {
        var company = await organization.GetCompanyProfileAsync(establishmentId, ct);
        return company is null ? null : new StorefrontCompanyDto(company.Name, company.Document, company.AddressLine, company.Email, company.Phone);
    }
}

public sealed class GetPublicPageQueryHandler(
    IStorefrontHostResolver hostResolver,
    IStorefrontPageRepository pageRepo,
    IStorefrontCacheService cache)
{
    public async Task<Result<StorefrontPagePublicDto>> HandleAsync(string host, string slug, CancellationToken ct = default)
    {
        var resolution = await hostResolver.ResolveByHostAsync(host, ct);
        if (resolution is null)
            return Result.Failure<StorefrontPagePublicDto>(Error.NotFound("Storefront.NotFound", "Loja não encontrada."));

        var normalizedSlug = StorefrontPage.NormalizeSlug(slug);
        var cacheKey = $"storefront:page:{resolution.StorefrontId}:{normalizedSlug}";

        var cached = await cache.GetAsync<StorefrontPagePublicDto>(cacheKey, ct);
        if (cached is not null)
            return Result.Success(cached);

        var page = await pageRepo.GetBySlugAsync(resolution.StorefrontId, normalizedSlug, ct);
        if (page is null || !page.IsPublished)
            return Result.Failure<StorefrontPagePublicDto>(Error.NotFound("StorefrontPage.NotFound", "Página não encontrada ou não publicada."));

        var blocks = page.Blocks
            .Where(b => b.IsVisible)
            .OrderBy(b => b.SortOrder)
            .Select(b => new StorefrontBlockDto(
                b.Id,
                b.Type.ToString(),
                b.Title,
                b.Subtitle,
                b.SettingsJson,
                b.SortOrder,
                b.IsVisible))
            .ToList();

        var dto = new StorefrontPagePublicDto(
            page.Id,
            page.Slug,
            page.Title,
            page.SeoTitle,
            page.SeoDescription,
            blocks);

        await cache.SetAsync(cacheKey, dto, TimeSpan.FromMinutes(10), ct);
        return Result.Success(dto);
    }
}

public sealed class GetPublicPolicyQueryHandler(
    IStorefrontHostResolver hostResolver,
    IStorefrontPolicyRepository policyRepo,
    IStorefrontCacheService cache)
{
    public async Task<Result<StorefrontPolicyPublicDto>> HandleAsync(string host, string typeName, CancellationToken ct = default)
    {
        var resolution = await hostResolver.ResolveByHostAsync(host, ct);
        if (resolution is null)
            return Result.Failure<StorefrontPolicyPublicDto>(Error.NotFound("Storefront.NotFound", "Loja não encontrada."));

        if (!Enum.TryParse<PolicyType>(typeName, ignoreCase: true, out var type))
            return Result.Failure<StorefrontPolicyPublicDto>(Error.Validation("Policy.InvalidType", $"Tipo de política inválido: {typeName}"));

        var cacheKey = $"storefront:policy:{resolution.StorefrontId}:{type}";
        var cached = await cache.GetAsync<StorefrontPolicyPublicDto>(cacheKey, ct);
        if (cached is not null)
            return Result.Success(cached);

        var policy = await policyRepo.GetByTypeAsync(resolution.StorefrontId, type, ct);
        if (policy is null || !policy.IsActive)
            return Result.Failure<StorefrontPolicyPublicDto>(Error.NotFound("Policy.NotFound", "Política não encontrada ou inativa."));

        var dto = new StorefrontPolicyPublicDto(
            policy.Type.ToString(),
            policy.Title,
            policy.Content,
            policy.LastUpdated);

        await cache.SetAsync(cacheKey, dto, TimeSpan.FromMinutes(30), ct);
        return Result.Success(dto);
    }

    public async Task<Result<IReadOnlyList<StorefrontPolicyPublicDto>>> ListAsync(string host, CancellationToken ct = default)
    {
        var resolution = await hostResolver.ResolveByHostAsync(host, ct);
        if (resolution is null)
            return Result.Failure<IReadOnlyList<StorefrontPolicyPublicDto>>(Error.NotFound("Storefront.NotFound", "Loja não encontrada."));

        var policies = await policyRepo.ListByStorefrontIdAsync(resolution.StorefrontId, ct);
        var dtos = policies
            .Where(p => p.IsActive)
            .Select(p => new StorefrontPolicyPublicDto(p.Type.ToString(), p.Title, p.Content, p.LastUpdated))
            .ToList();

        return Result.Success<IReadOnlyList<StorefrontPolicyPublicDto>>(dtos);
    }
}

public sealed class GetPublicRedirectQueryHandler(
    IStorefrontHostResolver hostResolver,
    IStorefrontRedirectRepository redirectRepo)
{
    public async Task<Result<StorefrontRedirectDto?>> HandleAsync(string host, string path, CancellationToken ct = default)
    {
        var resolution = await hostResolver.ResolveByHostAsync(host, ct);
        if (resolution is null)
            return Result.Failure<StorefrontRedirectDto?>(Error.NotFound("Storefront.NotFound", "Loja não encontrada."));

        var redirect = await redirectRepo.GetBySourcePathAsync(resolution.StorefrontId, path, ct);
        if (redirect is null || !redirect.IsActive)
            return Result.Success<StorefrontRedirectDto?>(null);

        return Result.Success<StorefrontRedirectDto?>(new StorefrontRedirectDto(redirect.SourcePath, redirect.TargetPath, redirect.IsPermanent));
    }
}

// ---------- Backoffice Admin Use Cases (F4-BE-01) ----------

public record SaveStorefrontConfigRequest(
    string Name,
    string? Description,
    string Type,
    string PrimaryDomain,
    string? CustomDomain,
    Guid? EstablishmentId,
    string? WhatsAppNumber,
    string? DefaultSeoTitle,
    string? DefaultSeoDescription,
    string? MetaPixelId,
    string? GoogleAnalyticsId,
    string? GoogleAdsId,
    string? TikTokPixelId);

public sealed class SaveStorefrontConfigCommandHandler(
    IStorefrontRepository storefrontRepo,
    ITenantContext tenant,
    IStorefrontCacheService cache,
    IStorefrontDomainIndex domains)
{
    public async Task<Result<Domain.Storefront>> HandleAsync(SaveStorefrontConfigRequest request, CancellationToken ct = default)
    {
        var tenantId = tenant.RequireTenantId();
        var storefront = await storefrontRepo.GetCurrentAsync(ct);

        if (!Enum.TryParse<StorefrontType>(request.Type, ignoreCase: true, out var type))
            type = StorefrontType.Ecommerce;

        if (storefront is null)
        {
            storefront = new Domain.Storefront(
                tenantId,
                request.Name,
                request.PrimaryDomain,
                type,
                request.EstablishmentId,
                request.CustomDomain);
            // Descrição e WhatsApp também valem na criação (antes só eram gravados ao editar).
            storefront.UpdateGeneral(request.Name, request.Description, type, request.PrimaryDomain, request.CustomDomain, request.EstablishmentId, request.WhatsAppNumber);
            storefront.UpdateSeo(request.DefaultSeoTitle, request.DefaultSeoDescription);
            storefront.UpdateMarketing(request.MetaPixelId, request.GoogleAnalyticsId, request.GoogleAdsId, request.TikTokPixelId);
            storefrontRepo.Add(storefront);
        }
        else
        {
            storefront.UpdateGeneral(
                request.Name,
                request.Description,
                type,
                request.PrimaryDomain,
                request.CustomDomain,
                request.EstablishmentId,
                request.WhatsAppNumber);
            storefront.UpdateSeo(request.DefaultSeoTitle, request.DefaultSeoDescription);
            storefront.UpdateMarketing(request.MetaPixelId, request.GoogleAnalyticsId, request.GoogleAdsId, request.TikTokPixelId);
        }

        // Domínio é único na plataforma: não pode apontar para a vitrine de outra empresa.
        foreach (var host in new[] { storefront.PrimaryDomain, storefront.CustomDomain }.Where(h => !string.IsNullOrWhiteSpace(h)))
        {
            if (await domains.IsTakenAsync(host!, storefront.Id, ct))
            {
                return Error.Conflict("storefront.domain_taken", $"O domínio {host} já está em uso por outra loja.");
            }
        }

        await domains.SyncAsync(storefront, ct);
        await storefrontRepo.SaveChangesAsync(ct);
        await cache.InvalidateStorefrontAsync(storefront.Id, storefront.PrimaryDomain, storefront.CustomDomain, ct);

        return Result.Success(storefront);
    }
}

public record SetStorefrontMaintenanceRequest(string? Message);

public record GenerateDefaultPoliciesRequest(
    string CompanyName,
    string? Cnpj = null,
    string? Email = null);

public sealed class PublishStorefrontCommandHandler(
    IStorefrontRepository storefrontRepo,
    IStorefrontCacheService cache)
{
    public async Task<Result> PublishAsync(CancellationToken ct = default)
    {
        var storefront = await storefrontRepo.GetCurrentAsync(ct);
        if (storefront is null)
            return Result.Failure(Error.NotFound("Storefront.NotFound", "Loja não encontrada."));

        storefront.Publish();
        await storefrontRepo.SaveChangesAsync(ct);
        await cache.InvalidateStorefrontAsync(storefront.Id, storefront.PrimaryDomain, storefront.CustomDomain, ct);

        return Result.Success();
    }

    public async Task<Result> UnpublishAsync(CancellationToken ct = default)
    {
        var storefront = await storefrontRepo.GetCurrentAsync(ct);
        if (storefront is null)
            return Result.Failure(Error.NotFound("Storefront.NotFound", "Loja não encontrada."));

        storefront.Unpublish();
        await storefrontRepo.SaveChangesAsync(ct);
        await cache.InvalidateStorefrontAsync(storefront.Id, storefront.PrimaryDomain, storefront.CustomDomain, ct);

        return Result.Success();
    }

    public async Task<Result> SetMaintenanceAsync(string? message, CancellationToken ct = default)
    {
        var storefront = await storefrontRepo.GetCurrentAsync(ct);
        if (storefront is null)
            return Result.Failure(Error.NotFound("Storefront.NotFound", "Loja não encontrada."));

        storefront.SetMaintenance(message);
        await storefrontRepo.SaveChangesAsync(ct);
        await cache.InvalidateStorefrontAsync(storefront.Id, storefront.PrimaryDomain, storefront.CustomDomain, ct);

        return Result.Success();
    }
}

public record SaveStorefrontThemeRequest(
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

public sealed class SaveStorefrontThemeCommandHandler(
    IStorefrontRepository storefrontRepo,
    IStorefrontThemeRepository themeRepo,
    ITenantContext tenant,
    IStorefrontCacheService cache)
{
    public async Task<Result<StorefrontTheme>> HandleAsync(SaveStorefrontThemeRequest request, CancellationToken ct = default)
    {
        var storefront = await storefrontRepo.GetCurrentAsync(ct);
        if (storefront is null)
            return Result.Failure<StorefrontTheme>(Error.NotFound("Storefront.NotFound", "Configure a loja antes de definir o tema."));

        var theme = await themeRepo.GetByStorefrontIdAsync(storefront.Id, ct);
        if (theme is null)
        {
            theme = new StorefrontTheme(
                tenant.RequireTenantId(),
                storefront.Id,
                request.Preset,
                request.PrimaryColor,
                request.SecondaryColor,
                request.AccentColor,
                request.BackgroundColor,
                request.TextColor,
                request.FontFamily,
                request.BorderRadius,
                request.CardStyle);
            theme.Update(
                request.Preset,
                request.PrimaryColor,
                request.SecondaryColor,
                request.AccentColor,
                request.BackgroundColor,
                request.TextColor,
                request.FontFamily,
                request.BorderRadius,
                request.CardStyle,
                request.LogoUrl,
                request.FaviconUrl,
                request.CustomCss);
            themeRepo.Add(theme);
        }
        else
        {
            theme.Update(
                request.Preset,
                request.PrimaryColor,
                request.SecondaryColor,
                request.AccentColor,
                request.BackgroundColor,
                request.TextColor,
                request.FontFamily,
                request.BorderRadius,
                request.CardStyle,
                request.LogoUrl,
                request.FaviconUrl,
                request.CustomCss);
        }

        await themeRepo.SaveChangesAsync(ct);
        await cache.InvalidateStorefrontAsync(storefront.Id, storefront.PrimaryDomain, storefront.CustomDomain, ct);

        return Result.Success(theme);
    }
}

public record BlockInput(
    Guid? Id,
    string Type,
    string? Title,
    string? Subtitle,
    string SettingsJson,
    bool IsVisible);

public record SaveStorefrontPageRequest(
    string Slug,
    string Title,
    string? SeoTitle,
    string? SeoDescription,
    bool IsPublished,
    IReadOnlyList<BlockInput> Blocks);

public sealed class SaveStorefrontPageCommandHandler(
    IStorefrontRepository storefrontRepo,
    IStorefrontPageRepository pageRepo,
    ITenantContext tenant,
    IStorefrontCacheService cache)
{
    public async Task<Result<StorefrontPage>> HandleAsync(Guid? pageId, SaveStorefrontPageRequest request, CancellationToken ct = default)
    {
        var storefront = await storefrontRepo.GetCurrentAsync(ct);
        if (storefront is null)
            return Result.Failure<StorefrontPage>(Error.NotFound("Storefront.NotFound", "Loja não encontrada."));

        StorefrontPage? page;
        if (pageId.HasValue && pageId.Value != Guid.Empty)
        {
            page = await pageRepo.GetByIdAsync(pageId.Value, ct);
            if (page is null)
                return Result.Failure<StorefrontPage>(Error.NotFound("Page.NotFound", "Página não encontrada."));

            page.UpdateMetadata(request.Title, request.SeoTitle, request.SeoDescription, request.IsPublished);
        }
        else
        {
            if (await pageRepo.GetBySlugAsync(storefront.Id, request.Slug, ct) is not null)
                return Result.Failure<StorefrontPage>(Error.Conflict("Page.SlugTaken", $"Já existe uma página com o endereço “{StorefrontPage.NormalizeSlug(request.Slug)}”. Abra essa página na lista para editar."));

            page = new StorefrontPage(
                tenant.RequireTenantId(),
                storefront.Id,
                request.Slug,
                request.Title,
                request.SeoTitle,
                request.SeoDescription,
                request.IsPublished);
            pageRepo.Add(page);
        }

        var blocks = new List<StorefrontBlock>();
        var order = 0;
        foreach (var b in request.Blocks)
        {
            if (!Enum.TryParse<BlockType>(b.Type, ignoreCase: true, out var blockType))
                blockType = BlockType.Text;

            blocks.Add(new StorefrontBlock(
                page.Id,
                blockType,
                b.Title,
                b.Subtitle,
                b.SettingsJson,
                order++,
                b.IsVisible));
        }

        page.SetBlocks(blocks);
        await pageRepo.SaveChangesAsync(ct);
        await cache.InvalidateStorefrontAsync(storefront.Id, storefront.PrimaryDomain, storefront.CustomDomain, ct);

        return Result.Success(page);
    }
}

public record SaveStorefrontMenuRequest(
    string Location,
    string Name,
    string ItemsJson);

public sealed class SaveStorefrontMenuCommandHandler(
    IStorefrontRepository storefrontRepo,
    IStorefrontMenuRepository menuRepo,
    ITenantContext tenant,
    IStorefrontCacheService cache)
{
    public async Task<Result<StorefrontMenu>> HandleAsync(Guid? menuId, SaveStorefrontMenuRequest request, CancellationToken ct = default)
    {
        var storefront = await storefrontRepo.GetCurrentAsync(ct);
        if (storefront is null)
            return Result.Failure<StorefrontMenu>(Error.NotFound("Storefront.NotFound", "Loja não encontrada."));

        if (!Enum.TryParse<MenuLocation>(request.Location, ignoreCase: true, out var location))
            location = MenuLocation.Header;

        StorefrontMenu? menu;
        if (menuId.HasValue && menuId.Value != Guid.Empty)
        {
            menu = await menuRepo.GetByIdAsync(menuId.Value, ct);
            if (menu is null)
                return Result.Failure<StorefrontMenu>(Error.NotFound("Menu.NotFound", "Menu não encontrado."));

            menu.Update(request.Name, request.ItemsJson);
        }
        else
        {
            menu = await menuRepo.GetByLocationAsync(storefront.Id, location, ct);
            if (menu is null)
            {
                menu = new StorefrontMenu(tenant.RequireTenantId(), storefront.Id, location, request.Name, request.ItemsJson);
                menuRepo.Add(menu);
            }
            else
            {
                menu.Update(request.Name, request.ItemsJson);
            }
        }

        await menuRepo.SaveChangesAsync(ct);
        await cache.InvalidateStorefrontAsync(storefront.Id, storefront.PrimaryDomain, storefront.CustomDomain, ct);

        return Result.Success(menu);
    }
}

public record SaveStorefrontBannerRequest(
    string Title,
    string? Subtitle,
    string ImageUrl,
    string? MobileImageUrl,
    string? LinkUrl,
    string? ButtonText,
    string Position,
    int SortOrder,
    bool IsActive,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt);

public sealed class SaveStorefrontBannerCommandHandler(
    IStorefrontRepository storefrontRepo,
    IStorefrontBannerRepository bannerRepo,
    ITenantContext tenant,
    IStorefrontCacheService cache)
{
    public async Task<Result<StorefrontBanner>> HandleAsync(Guid? bannerId, SaveStorefrontBannerRequest request, CancellationToken ct = default)
    {
        var storefront = await storefrontRepo.GetCurrentAsync(ct);
        if (storefront is null)
            return Result.Failure<StorefrontBanner>(Error.NotFound("Storefront.NotFound", "Loja não encontrada."));

        if (!Enum.TryParse<BannerPosition>(request.Position, ignoreCase: true, out var position))
            position = BannerPosition.Hero;

        StorefrontBanner? banner;
        if (bannerId.HasValue && bannerId.Value != Guid.Empty)
        {
            banner = await bannerRepo.GetByIdAsync(bannerId.Value, ct);
            if (banner is null)
                return Result.Failure<StorefrontBanner>(Error.NotFound("Banner.NotFound", "Banner não encontrado."));

            banner.Update(
                request.Title,
                request.Subtitle,
                request.ImageUrl,
                request.MobileImageUrl,
                request.LinkUrl,
                request.ButtonText,
                position,
                request.SortOrder,
                request.IsActive,
                request.StartsAt,
                request.EndsAt);
        }
        else
        {
            banner = new StorefrontBanner(
                tenant.RequireTenantId(),
                storefront.Id,
                request.Title,
                request.ImageUrl,
                position,
                request.Subtitle,
                request.MobileImageUrl,
                request.LinkUrl,
                request.ButtonText,
                request.SortOrder,
                request.IsActive,
                request.StartsAt,
                request.EndsAt);
            bannerRepo.Add(banner);
        }

        await bannerRepo.SaveChangesAsync(ct);
        await cache.InvalidateStorefrontAsync(storefront.Id, storefront.PrimaryDomain, storefront.CustomDomain, ct);

        return Result.Success(banner);
    }
}

public record SaveStorefrontRedirectRequest(
    string SourcePath,
    string TargetPath,
    bool IsPermanent,
    bool IsActive);

public sealed class SaveStorefrontRedirectCommandHandler(
    IStorefrontRepository storefrontRepo,
    IStorefrontRedirectRepository redirectRepo,
    ITenantContext tenant,
    IStorefrontCacheService cache)
{
    public async Task<Result<StorefrontRedirect>> HandleAsync(Guid? redirectId, SaveStorefrontRedirectRequest request, CancellationToken ct = default)
    {
        var storefront = await storefrontRepo.GetCurrentAsync(ct);
        if (storefront is null)
            return Result.Failure<StorefrontRedirect>(Error.NotFound("Storefront.NotFound", "Loja não encontrada."));

        StorefrontRedirect? redirect;
        if (redirectId.HasValue && redirectId.Value != Guid.Empty)
        {
            redirect = await redirectRepo.GetByIdAsync(redirectId.Value, ct);
            if (redirect is null)
                return Result.Failure<StorefrontRedirect>(Error.NotFound("Redirect.NotFound", "Redirecionamento não encontrado."));

            redirect.Update(request.SourcePath, request.TargetPath, request.IsPermanent, request.IsActive);
        }
        else
        {
            redirect = new StorefrontRedirect(
                tenant.RequireTenantId(),
                storefront.Id,
                request.SourcePath,
                request.TargetPath,
                request.IsPermanent,
                request.IsActive);
            redirectRepo.Add(redirect);
        }

        await redirectRepo.SaveChangesAsync(ct);
        await cache.InvalidateStorefrontAsync(storefront.Id, storefront.PrimaryDomain, storefront.CustomDomain, ct);

        return Result.Success(redirect);
    }
}

public record SaveStorefrontPolicyRequest(
    string Type,
    string Title,
    string Content,
    bool IsActive);

public sealed class SaveStorefrontPolicyCommandHandler(
    IStorefrontRepository storefrontRepo,
    IStorefrontPolicyRepository policyRepo,
    ITenantContext tenant,
    IStorefrontCacheService cache)
{
    public async Task<Result<StorefrontPolicy>> HandleAsync(SaveStorefrontPolicyRequest request, CancellationToken ct = default)
    {
        var storefront = await storefrontRepo.GetCurrentAsync(ct);
        if (storefront is null)
            return Result.Failure<StorefrontPolicy>(Error.NotFound("Storefront.NotFound", "Loja não encontrada."));

        if (!Enum.TryParse<PolicyType>(request.Type, ignoreCase: true, out var type))
            return Result.Failure<StorefrontPolicy>(Error.Validation("Policy.InvalidType", $"Tipo de política inválido: {request.Type}"));

        var policy = await policyRepo.GetByTypeAsync(storefront.Id, type, ct);
        if (policy is null)
        {
            policy = new StorefrontPolicy(
                tenant.RequireTenantId(),
                storefront.Id,
                type,
                request.Title,
                request.Content,
                request.IsActive);
            policyRepo.Add(policy);
        }
        else
        {
            policy.Update(request.Title, request.Content, request.IsActive);
        }

        await policyRepo.SaveChangesAsync(ct);
        await cache.InvalidateStorefrontAsync(storefront.Id, storefront.PrimaryDomain, storefront.CustomDomain, ct);

        return Result.Success(policy);
    }

    public async Task<Result<IReadOnlyList<StorefrontPolicy>>> GenerateDefaultsAsync(
        string companyName,
        string? cnpj = null,
        string? email = null,
        CancellationToken ct = default)
    {
        var storefront = await storefrontRepo.GetCurrentAsync(ct);
        if (storefront is null)
            return Result.Failure<IReadOnlyList<StorefrontPolicy>>(Error.NotFound("Storefront.NotFound", "Loja não encontrada."));

        var types = Enum.GetValues<PolicyType>();
        var generated = new List<StorefrontPolicy>();

        foreach (var type in types)
        {
            var existing = await policyRepo.GetByTypeAsync(storefront.Id, type, ct);
            if (existing is null)
            {
                var policy = StorefrontPolicy.CreateDefault(tenant.RequireTenantId(), storefront.Id, type, companyName, cnpj, email);
                policyRepo.Add(policy);
                generated.Add(policy);
            }
            else
            {
                var template = StorefrontPolicy.CreateDefault(tenant.RequireTenantId(), storefront.Id, type, companyName, cnpj, email);
                existing.Update(template.Title, template.Content, true);
                generated.Add(existing);
            }
        }

        await policyRepo.SaveChangesAsync(ct);
        await cache.InvalidateStorefrontAsync(storefront.Id, storefront.PrimaryDomain, storefront.CustomDomain, ct);

        return Result.Success<IReadOnlyList<StorefrontPolicy>>(generated);
    }
}

// ---------- DTOs do painel (F4-FE-09/10): o que a tela de configuração da loja lê ----------

public sealed record StorefrontAdminDto(
    Guid Id,
    string Name,
    string? Description,
    string Type,
    string Status,
    bool IsPublished,
    string PrimaryDomain,
    string? CustomDomain,
    string? WhatsAppNumber,
    string? DefaultSeoTitle,
    string? DefaultSeoDescription,
    string? MetaPixelId,
    string? GoogleAnalyticsId,
    string? GoogleAdsId,
    string? TikTokPixelId,
    string? MaintenanceMessage,
    DateTimeOffset UpdatedAt);

public sealed record StorefrontThemeAdminDto(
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

public sealed record StorefrontBlockAdminDto(Guid Id, string Type, string? Title, string? Subtitle, string SettingsJson, int SortOrder, bool IsVisible);

public sealed record StorefrontPageAdminDto(Guid Id, string Slug, string Title, string? SeoTitle, string? SeoDescription, bool IsPublished, bool IsSystemPage, IReadOnlyList<StorefrontBlockAdminDto> Blocks, DateTimeOffset UpdatedAt);

public sealed record StorefrontMenuAdminDto(Guid Id, string Location, string Name, string ItemsJson);

public sealed record StorefrontBannerAdminDto(Guid Id, string Title, string? Subtitle, string ImageUrl, string? MobileImageUrl, string? LinkUrl, string? ButtonText, string Position, int SortOrder, bool IsActive, DateTimeOffset? StartsAt, DateTimeOffset? EndsAt);

public sealed record StorefrontRedirectAdminDto(Guid Id, string SourcePath, string TargetPath, bool IsPermanent, bool IsActive);

public sealed record StorefrontPolicyAdminDto(Guid Id, string Type, string Title, string Content, bool IsActive, DateTimeOffset LastUpdated);

public static class StorefrontAdminMapping
{
    public static StorefrontAdminDto ToAdminDto(this Domain.Storefront s) => new(
        s.Id, s.Name, s.Description, s.Type.ToString(), s.Status.ToString(), s.IsPublished, s.PrimaryDomain, s.CustomDomain, s.WhatsAppNumber,
        s.DefaultSeoTitle, s.DefaultSeoDescription, s.MetaPixelId, s.GoogleAnalyticsId, s.GoogleAdsId, s.TikTokPixelId, s.MaintenanceMessage, s.UpdatedAt);

    public static StorefrontThemeAdminDto ToAdminDto(this StorefrontTheme t) => new(
        t.Preset, t.PrimaryColor, t.SecondaryColor, t.AccentColor, t.BackgroundColor, t.TextColor, t.FontFamily, t.BorderRadius, t.CardStyle, t.LogoUrl, t.FaviconUrl, t.CustomCss);

    public static StorefrontPageAdminDto ToAdminDto(this StorefrontPage p) => new(
        p.Id, p.Slug, p.Title, p.SeoTitle, p.SeoDescription, p.IsPublished, p.IsSystemPage,
        p.Blocks.OrderBy(b => b.SortOrder).Select(b => new StorefrontBlockAdminDto(b.Id, b.Type.ToString(), b.Title, b.Subtitle, b.SettingsJson, b.SortOrder, b.IsVisible)).ToList(),
        p.UpdatedAt);

    public static StorefrontMenuAdminDto ToAdminDto(this StorefrontMenu m) => new(m.Id, m.Location.ToString(), m.Name, m.ItemsJson);

    public static StorefrontBannerAdminDto ToAdminDto(this StorefrontBanner b) => new(
        b.Id, b.Title, b.Subtitle, b.ImageUrl, b.MobileImageUrl, b.LinkUrl, b.ButtonText, b.Position.ToString(), b.SortOrder, b.IsActive, b.StartsAt, b.EndsAt);

    public static StorefrontRedirectAdminDto ToAdminDto(this StorefrontRedirect r) => new(r.Id, r.SourcePath, r.TargetPath, r.IsPermanent, r.IsActive);

    public static StorefrontPolicyAdminDto ToAdminDto(this StorefrontPolicy p) => new(p.Id, p.Type.ToString(), p.Title, p.Content, p.IsActive, p.LastUpdated);
}
