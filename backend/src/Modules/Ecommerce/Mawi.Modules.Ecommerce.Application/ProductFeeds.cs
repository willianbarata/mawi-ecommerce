using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Mawi.Application.Messaging;
using Mawi.Modules.Catalog.Contracts;
using Mawi.SharedKernel.Results;

namespace Mawi.Modules.Ecommerce.Application;

// ==========================================
// F4-BE-09: LISTA DE PRODUTOS PARA GOOGLE E META
// ==========================================

public sealed record GenerateGoogleMerchantFeedQuery(string Host, string? AgeGroup = null, string? Gender = null) : IQuery<string>;

internal sealed class GenerateGoogleMerchantFeedHandler(IProductFeed products) : IQueryHandler<GenerateGoogleMerchantFeedQuery, string>
{
    private static readonly XNamespace G = "http://base.google.com/ns/1.0";

    // Público dos produtos, escolhido pelo lojista na tela do Google (obrigatório para roupas e calçados no Brasil).
    private static readonly string[] AgeGroups = ["newborn", "infant", "toddler", "kids", "adult"];
    private static readonly string[] Genders = ["male", "female", "unisex"];

    public async Task<Result<string>> Handle(GenerateGoogleMerchantFeedQuery q, CancellationToken cancellationToken)
    {
        if (await products.ListAsync(cancellationToken) is not { } list)
        {
            return FeedText.StoreNotFound;
        }

        var baseUrl = $"https://{q.Host}";
        var rss = new XElement("rss", new XAttribute("version", "2.0"), new XAttribute(XNamespace.Xmlns + "g", G.NamespaceName),
            new XElement("channel",
                new XElement("title", q.Host),
                new XElement("link", baseUrl),
                new XElement("description", "Produtos da loja"),
                list.Select(p => Item(p, baseUrl, AgeGroups.FirstOrDefault(a => a == q.AgeGroup), Genders.FirstOrDefault(g => g == q.Gender)))));
        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" + rss;
    }

    private static XElement Item(FeedProduct p, string baseUrl, string? ageGroup, string? gender)
    {
        var gtin = FeedText.Gtin(p.Barcode);
        return new XElement("item",
            Tag("id", p.Id.ToString()),
            Tag("title", FeedText.Clean(FeedText.Title(p), 150)),
            Tag("description", FeedText.Clean(p.Description, 5000)),
            Tag("link", FeedText.Link(p, baseUrl)),
            Tag("image_link", FeedText.Absolute(p.Images[0], baseUrl)),
            p.Images.Skip(1).Take(10).Select(i => Tag("additional_image_link", FeedText.Absolute(i, baseUrl))),
            Tag("availability", p.Available ? "in_stock" : "out_of_stock"),
            Tag("price", FeedText.Money(p.CompareAtPrice ?? p.Price)),
            p.CompareAtPrice is null ? null : Tag("sale_price", FeedText.Money(p.Price)),
            Tag("condition", "new"),
            Optional("brand", p.Brand),
            Optional("product_type", p.Category),
            // "Sem identificador" só quando não há mesmo: com marca e sem código, o Google apenas avisa que falta o GTIN.
            gtin is not null ? Tag("gtin", gtin) : string.IsNullOrWhiteSpace(p.Brand) ? Tag("identifier_exists", "no") : null,
            p.Id == p.ItemId ? null : Tag("item_group_id", p.ItemId.ToString()),
            Optional("size", FeedText.Attribute(p, "Tamanho", "Numeração")),
            Optional("color", FeedText.Attribute(p, "Cor")),
            Optional("age_group", ageGroup),
            Optional("gender", gender));
    }

    private static XElement Tag(string name, string value) => new(G + name, value);

    private static XElement? Optional(string name, string? value) => string.IsNullOrWhiteSpace(value) ? null : Tag(name, FeedText.Clean(value, 750));
}

public sealed record GenerateMetaCatalogCsvQuery(string Host) : IQuery<string>;

internal sealed class GenerateMetaCatalogCsvHandler(IProductFeed products) : IQueryHandler<GenerateMetaCatalogCsvQuery, string>
{
    public async Task<Result<string>> Handle(GenerateMetaCatalogCsvQuery q, CancellationToken cancellationToken)
    {
        if (await products.ListAsync(cancellationToken) is not { } list)
        {
            return FeedText.StoreNotFound;
        }

        var baseUrl = $"https://{q.Host}";
        var sb = new StringBuilder("id,title,description,availability,condition,price,sale_price,link,image_link,brand,item_group_id,size,color\n");
        foreach (var p in list)
        {
            string?[] row =
            [
                p.Id.ToString(), FeedText.Clean(FeedText.Title(p), 200), FeedText.Clean(p.Description, 9999), p.Available ? "in stock" : "out of stock", "new",
                FeedText.Money(p.CompareAtPrice ?? p.Price), p.CompareAtPrice is null ? null : FeedText.Money(p.Price),
                FeedText.Link(p, baseUrl), FeedText.Absolute(p.Images[0], baseUrl), p.Brand ?? q.Host, p.ItemId.ToString(),
                FeedText.Attribute(p, "Tamanho", "Numeração"), FeedText.Attribute(p, "Cor"),
            ];
            sb.AppendJoin(',', row.Select(v => $"\"{v?.Replace("\"", "\"\"", StringComparison.Ordinal)}\"")).Append('\n');
        }

        return sb.ToString();
    }
}

internal static class FeedText
{
    public static readonly Error StoreNotFound = Error.NotFound("ecommerce.store_not_found", "Loja não encontrada.");

    public static string Money(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture) + " BRL";

    public static string Link(FeedProduct p, string baseUrl) => $"{baseUrl}/p/{Uri.EscapeDataString(p.Slug)}";

    public static string Absolute(Uri image, string baseUrl) => image.IsAbsoluteUri ? image.AbsoluteUri : baseUrl + image;

    /// <summary>"Tênis Rosa - 21/22": cada tamanho é uma oferta e precisa de título próprio.</summary>
    public static string Title(FeedProduct p) => p.Attributes.Count == 0 ? p.Name : $"{p.Name} - {string.Join(" ", p.Attributes.Values)}";

    public static string? Attribute(FeedProduct p, params string[] names) =>
        p.Attributes.FirstOrDefault(a => names.Contains(a.Key.Trim(), StringComparer.OrdinalIgnoreCase)).Value;

    /// <summary>Remove caracteres que o XML não aceita e corta no limite da plataforma.</summary>
    public static string Clean(string text, int max)
    {
        var clean = string.Concat(text.Where(XmlConvert.IsXmlChar)).Trim();
        return clean.Length <= max ? clean : clean[..max];
    }

    /// <summary>Só código de barras com dígito verificador certo: um GTIN inventado reprova o produto no Google.</summary>
    public static string? Gtin(string? barcode)
    {
        var code = barcode?.Trim() ?? string.Empty;
        // Prefixo 2 é código interno da loja (balança, etiqueta própria).
        if (code.Length is not (8 or 12 or 13 or 14) || !code.All(char.IsAsciiDigit) || (code.Length == 13 && code[0] == '2'))
        {
            return null;
        }

        var sum = code[..^1].Reverse().Select((c, i) => (c - '0') * (i % 2 == 0 ? 3 : 1)).Sum();
        return (10 - (sum % 10)) % 10 == code[^1] - '0' ? code : null;
    }
}
