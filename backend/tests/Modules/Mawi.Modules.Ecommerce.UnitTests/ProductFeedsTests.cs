using System.Xml.Linq;
using Mawi.Modules.Catalog.Contracts;
using Mawi.Modules.Ecommerce.Application;

namespace Mawi.Modules.Ecommerce.UnitTests;

/// <summary>F4-BE-09: formato da lista de produtos para Google e Meta.</summary>
public sealed class ProductFeedsTests
{
    private static readonly XNamespace G = "http://base.google.com/ns/1.0";
    private static readonly Guid Shoe = Guid.NewGuid();

    private static FeedProduct Product(string? brand = null, string? barcode = null, decimal? before = null) => new(
        Guid.NewGuid(), Shoe, "tenis-rosa", "Tênis Rosa & \"Branco\"", "Leve\u0001 e macio", 64.9m, before, true,
        [new Uri("/api/v1/public/catalog/images/1/large", UriKind.Relative), new Uri("https://cdn.exemplo.com/2.jpg")],
        brand, "Tênis", barcode, new Dictionary<string, string> { ["Tamanho"] = "21/22", ["Cor"] = "Rosa" });

    private static async Task<XElement> GoogleAsync(FeedProduct product, string? age = null, string? gender = null)
    {
        var result = await new GenerateGoogleMerchantFeedHandler(new Feed([product])).Handle(new GenerateGoogleMerchantFeedQuery("mawibaby.com", age, gender), CancellationToken.None);
        return XDocument.Parse(result.Value).Descendants("item").Single();
    }

    [Fact]
    public async Task Google_recebe_link_foto_preco_e_variacao()
    {
        var item = await GoogleAsync(Product(before: 80m), "kids", "unisex");
        string? Tag(string name) => item.Element(G + name)?.Value;

        Tag("title").ShouldBe("Tênis Rosa & \"Branco\" - 21/22 Rosa");
        Tag("description").ShouldBe("Leve e macio");
        Tag("link").ShouldBe("https://mawibaby.com/p/tenis-rosa");
        Tag("image_link").ShouldBe("https://mawibaby.com/api/v1/public/catalog/images/1/large");
        Tag("additional_image_link").ShouldBe("https://cdn.exemplo.com/2.jpg");
        Tag("price").ShouldBe("80.00 BRL");
        Tag("sale_price").ShouldBe("64.90 BRL");
        Tag("item_group_id").ShouldBe(Shoe.ToString());
        Tag("size").ShouldBe("21/22");
        Tag("color").ShouldBe("Rosa");
        Tag("age_group").ShouldBe("kids");
        Tag("gender").ShouldBe("unisex");
    }

    [Fact]
    public async Task Publico_fora_da_lista_do_google_e_ignorado()
    {
        var item = await GoogleAsync(Product(), "<x>", "outro");
        item.Element(G + "age_group").ShouldBeNull();
        item.Element(G + "gender").ShouldBeNull();
    }

    [Theory]
    [InlineData(null, null, "no", null)]
    [InlineData("Molekinha", null, null, null)]
    [InlineData(null, "7891000100103", null, "7891000100103")]
    [InlineData(null, "7891000100104", "no", null)] // dígito verificador errado
    [InlineData(null, "2000000000008", "no", null)] // código interno da loja
    public async Task Codigo_de_barras_so_vai_quando_e_valido(string? brand, string? barcode, string? identifierExists, string? gtin)
    {
        var item = await GoogleAsync(Product(brand, barcode));
        item.Element(G + "identifier_exists")?.Value.ShouldBe(identifierExists);
        (item.Element(G + "identifier_exists") is null).ShouldBe(identifierExists is null);
        item.Element(G + "gtin")?.Value.ShouldBe(gtin);
        (item.Element(G + "gtin") is null).ShouldBe(gtin is null);
    }

    [Fact]
    public async Task Meta_recebe_csv_com_aspas_escapadas()
    {
        var csv = (await new GenerateMetaCatalogCsvHandler(new Feed([Product()])).Handle(new GenerateMetaCatalogCsvQuery("mawibaby.com"), CancellationToken.None)).Value;
        csv.ShouldStartWith("id,title,description");
        csv.ShouldContain("\"Tênis Rosa & \"\"Branco\"\" - 21/22 Rosa\"");
        csv.ShouldContain("\"64.90 BRL\"");
    }

    [Fact]
    public async Task Dominio_sem_loja_nao_tem_lista() =>
        (await new GenerateGoogleMerchantFeedHandler(new Feed(null)).Handle(new GenerateGoogleMerchantFeedQuery("x.com"), CancellationToken.None)).IsFailure.ShouldBeTrue();

    private sealed class Feed(IReadOnlyList<FeedProduct>? products) : IProductFeed
    {
        public Task<IReadOnlyList<FeedProduct>?> ListAsync(CancellationToken cancellationToken) => Task.FromResult(products);
    }
}
