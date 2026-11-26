using Orbe.Application.Messaging;
using Orbe.Modules.Catalog.Domain;
using Orbe.SharedKernel.Results;

namespace Orbe.Modules.Catalog.Application;

// ---------- Etiquetas (F2-BE-12, docs/20 §20.4: código de barras, preço e gôndola) ----------

/// <summary>Formatos suportados: rolo térmico 40×25 mm, gôndola 60×40 mm e folha A4 tipo Pimaco 6180 (3×10).</summary>
public enum LabelLayout
{
    Thermal40x25,
    Shelf60x40,
    A4Sheet,
}

public sealed record LabelData(string Name, string? VariantLabel, string? Sku, string? Barcode, decimal Price, decimal? CompareAtPrice, string Unit);

/// <summary>Porta de renderização (PDF na infraestrutura).</summary>
public interface ILabelRenderer
{
    byte[] Render(LabelLayout layout, IReadOnlyList<LabelData> labels, bool showPrice);
}

public sealed record LabelLineRequest(Guid ItemId, Guid? VariantId, int Copies);

public sealed record LabelFile(byte[] Content, string FileName, int Labels);

public sealed record PrintLabelsCommand(string Layout, IReadOnlyList<LabelLineRequest> Lines, bool ShowPrice = true) : ICommand<LabelFile>;

public static class LabelErrors
{
    public const int MaxCopiesPerLine = 500;
    public const int MaxLabels = 3000;

    public static readonly Error InvalidLayout = Error.Validation("catalog.labels.invalid_layout", "Formato de etiqueta inválido.");
    public static readonly Error Empty = Error.Validation("catalog.labels.empty", "Escolha pelo menos um item.");
    public static readonly Error InvalidCopies = Error.Validation("catalog.labels.invalid_copies", $"A quantidade de etiquetas por item deve ser de 1 a {MaxCopiesPerLine}.");
    public static readonly Error TooMany = Error.Validation("catalog.labels.too_many", $"No máximo {MaxLabels} etiquetas por arquivo.");
}

internal sealed class PrintLabelsHandler(ICatalogRepository repository, ILabelRenderer renderer) : ICommandHandler<PrintLabelsCommand, LabelFile>
{
    public async Task<Result<LabelFile>> Handle(PrintLabelsCommand r, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<LabelLayout>(r.Layout, true, out var layout) || !Enum.IsDefined(layout))
        {
            return LabelErrors.InvalidLayout;
        }

        if (r.Lines is not { Count: > 0 })
        {
            return LabelErrors.Empty;
        }

        if (r.Lines.Any(l => l.Copies is < 1 or > LabelErrors.MaxCopiesPerLine))
        {
            return LabelErrors.InvalidCopies;
        }

        if (r.Lines.Sum(l => l.Copies) > LabelErrors.MaxLabels)
        {
            return LabelErrors.TooMany;
        }

        // Itens de outro tenant não são encontrados (filtro + RLS) e resultam em 404.
        var items = (await repository.GetItemsAsync(r.Lines.Select(l => l.ItemId).Distinct(), cancellationToken)).ToDictionary(i => i.Id);
        var labels = new List<LabelData>();
        foreach (var line in r.Lines)
        {
            if (!items.TryGetValue(line.ItemId, out var item))
            {
                return CatalogErrors.NotFound;
            }

            var data = ToLabel(item, line.VariantId);
            if (data is null)
            {
                return CatalogErrors.VariantNotFound;
            }

            labels.AddRange(Enumerable.Repeat(data, line.Copies));
        }

        var pdf = renderer.Render(layout, labels, r.ShowPrice);
        return new LabelFile(pdf, $"etiquetas-{layout.ToString().ToLowerInvariant()}.pdf", labels.Count);
    }

    internal static LabelData? ToLabel(CatalogItem item, Guid? variantId)
    {
        if (variantId is not { } vid)
        {
            var compareAt = item.CompareAtPrice > item.Price ? item.CompareAtPrice : null;
            return new LabelData(item.Name, null, item.Sku, item.Barcodes.FirstOrDefault() ?? item.Sku, item.Price, compareAt, item.Unit);
        }

        var variant = item.Variants.FirstOrDefault(v => v.Id == vid);
        if (variant is null)
        {
            return null;
        }

        var sku = variant.Sku ?? item.Sku;
        return new LabelData(item.Name, variant.Label, sku, variant.Barcode ?? sku, item.PriceOf(vid), null, item.Unit);
    }
}
