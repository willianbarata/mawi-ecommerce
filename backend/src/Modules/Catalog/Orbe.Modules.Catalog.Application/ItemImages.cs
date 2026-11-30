using Orbe.Modules.Catalog.Domain;
using Orbe.Modules.Files.Contracts;
using Orbe.SharedKernel.Results;

namespace Orbe.Modules.Catalog.Application;

/// <summary>Imagem do item já resolvida em URLs (miniatura 200, média 600, grande 1200 — RN-CAT-05).</summary>
public sealed record ItemImageDto(string Ref, Uri? Thumb, Uri? Medium, Uri? Large);

/// <summary>
/// As imagens do item guardam o id do arquivo (módulo Files) — URLs assinadas expiram, então são montadas na leitura.
/// Links externos (ex.: importação de planilha) continuam aceitos como estão.
/// </summary>
internal sealed class ItemImageResolver(IFileQueries files)
{
    public static readonly Error InvalidImage = Error.Validation("catalog.invalid_image", "Imagem inválida: envie a foto novamente.");

    public async Task<Result> ValidateAsync(IReadOnlyList<string> refs, CancellationToken cancellationToken)
    {
        var ids = refs.Select(r => Guid.TryParse(r, out var id) ? id : (Guid?)null).ToList();
        if (refs.Where((r, i) => ids[i] is null).Any(r => !IsExternalUrl(r)))
        {
            return InvalidImage;
        }

        var wanted = ids.Where(i => i is not null).Select(i => i!.Value).Distinct().ToList();
        if (wanted.Count == 0)
        {
            return Result.Success();
        }

        var found = (await files.GetAsync(wanted, cancellationToken)).Where(f => f.Ready && f.ContentType.StartsWith("image/", StringComparison.Ordinal)).Select(f => f.Id).ToHashSet();
        return wanted.All(found.Contains) ? Result.Success() : InvalidImage;
    }

    public async Task<IReadOnlyDictionary<string, ItemImageDto>> ResolveAsync(IEnumerable<string> refs, CancellationToken cancellationToken)
    {
        var all = refs.Distinct().ToList();
        var ids = all.Select(r => Guid.TryParse(r, out var id) ? id : Guid.Empty).Where(id => id != Guid.Empty).ToList();
        var byId = ids.Count == 0 ? new Dictionary<Guid, FileSummary>() : (await files.GetAsync(ids, cancellationToken)).ToDictionary(f => f.Id);
        var result = new Dictionary<string, ItemImageDto>();
        foreach (var r in all)
        {
            if (Guid.TryParse(r, out var id))
            {
                if (byId.TryGetValue(id, out var f) && f.Ready)
                {
                    Uri? Variant(string name) => f.Variants.FirstOrDefault(v => v.Name == name)?.Url ?? f.Url;
                    result[r] = new ItemImageDto(r, Variant("thumb"), Variant("medium"), Variant("large"));
                }
            }
            else if (IsExternalUrl(r))
            {
                var url = new Uri(r);
                result[r] = new ItemImageDto(r, url, url, url);
            }
        }

        return result;
    }

    /// <summary>Finalidade dos arquivos de foto de produto (upload do catálogo): só estes são servidos na vitrine.</summary>
    public const string PublicPurpose = "catalog_image";

    /// <summary>
    /// URLs da vitrine: endereço estável na própria loja (<c>/api/v1/public/catalog/images/{id}/{tamanho}</c>), que gera o link
    /// assinado na hora. A página pode ficar em cache por qualquer tempo sem as fotos quebrarem quando a assinatura expira.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, ItemImageDto>> ResolvePublicAsync(IEnumerable<string> refs, CancellationToken cancellationToken)
    {
        var resolved = await ResolveAsync(refs, cancellationToken);
        return resolved.ToDictionary(kv => kv.Key, kv => Guid.TryParse(kv.Key, out var id)
            ? new ItemImageDto(kv.Key, PublicUrl(id, "thumb"), PublicUrl(id, "medium"), PublicUrl(id, "large"))
            : kv.Value);
    }

    public static Uri PublicUrl(Guid fileId, string variant) => new($"/api/v1/public/catalog/images/{fileId}/{variant}", UriKind.Relative);

    /// <summary>Link assinado atual da foto (tamanho pedido ou o original) — só para fotos de produto prontas da loja.</summary>
    public async Task<Uri?> SignedPublicUrlAsync(Guid fileId, string variant, CancellationToken cancellationToken)
    {
        var file = (await files.GetAsync([fileId], cancellationToken)).FirstOrDefault();
        if (file is null || !file.Ready || file.Purpose != PublicPurpose || !file.ContentType.StartsWith("image/", StringComparison.Ordinal))
        {
            return null;
        }

        return file.Variants.FirstOrDefault(v => v.Name == variant)?.Url ?? file.Url;
    }

    public async Task<ItemDto> WithGalleryAsync(CatalogItem item, ItemDto dto, CancellationToken cancellationToken)
    {
        var resolved = await ResolveAsync(item.Images, cancellationToken);
        return dto with { Gallery = item.Images.Where(resolved.ContainsKey).Select(r => resolved[r]).ToList() };
    }

    public async Task<IReadOnlyList<ItemSummaryDto>> WithThumbsAsync(IReadOnlyList<CatalogItem> items, IReadOnlyList<ItemSummaryDto> dtos, CancellationToken cancellationToken)
    {
        var resolved = await ResolveAsync(items.Select(i => i.Images.FirstOrDefault()).Where(i => i is not null)!, cancellationToken);
        return dtos.Select((d, i) => items[i].Images.FirstOrDefault() is { } first && resolved.TryGetValue(first, out var img) ? d with { Image = img.Thumb?.ToString() } : d with { Image = null }).ToList();
    }

    private static bool IsExternalUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);
}
