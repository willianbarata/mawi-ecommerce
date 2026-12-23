using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Mawi.Api.IntegrationTests.Infrastructure;
using SkiaSharp;

namespace Mawi.Api.IntegrationTests.Modules;

[Collection(ApiCollection.Name)]
public sealed class FilesEndpointTests(ApiFixture fixture)
{
    private const string Base = "/api/v1/files";

    private sealed record Variant(string Name, Uri Url, int Width, int Height);

    private sealed record FileRow(Guid Id, string Purpose, string ContentType, long Bytes, string Status, int? Width, int? Height, Uri? Url, List<Variant> Variants);

    private sealed record Ticket(Guid FileId, Uri UploadUrl, string Method, Dictionary<string, string> Headers);

    private sealed record Usage(long UsedBytes, long QuotaBytes);

    private HttpClient Owner(Guid? tenant = null) => fixture.Factory.ClientFor(tenant ?? Guid.CreateVersion7(), "*");

    private InMemoryFileStorage Storage => fixture.Factory.Services.GetRequiredService<InMemoryFileStorage>();

    public static byte[] Png(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.OrangeRed);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    public static async Task<HttpResponseMessage> UploadAsync(HttpClient c, byte[] content, string fileName, string contentType, string purpose = "catalog_image")
    {
        using var form = new MultipartFormDataContent();
        var part = new ByteArrayContent(content);
        part.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(part, "file", fileName);
        return await c.PostAsync($"{Base}?purpose={purpose}", form);
    }

    [Fact]
    public async Task RN_CAT_05_upload_direto_gera_tres_versoes_webp_sem_ampliar()
    {
        var c = Owner();
        var r = await UploadAsync(c, Png(1600, 800), "camiseta.png", "image/png");
        r.StatusCode.ShouldBe(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        var file = (await r.Content.ReadFromJsonAsync<FileRow>())!;
        file.Status.ShouldBe("Ready");
        file.Width.ShouldBe(1600);
        file.Variants.Select(v => (v.Name, v.Width, v.Height)).ShouldBe([("thumb", 200, 100), ("medium", 600, 300), ("large", 1200, 600)]);
        Storage.Keys.ShouldContain(k => k.EndsWith($"/files/{file.Id}/large.webp", StringComparison.Ordinal));

        // Imagem pequena não é ampliada.
        var small = (await (await UploadAsync(c, Png(300, 300), "logo.png", "image/png", "logo")).Content.ReadFromJsonAsync<FileRow>())!;
        small.Variants.Single(v => v.Name == "large").Width.ShouldBe(300);
    }

    [Fact]
    public async Task Logo_abre_na_loja_por_endereco_permanente_e_foto_comum_nao()
    {
        var c = Owner();
        var host = $"logo-{Guid.NewGuid():N}.mawi.test";
        (await c.PutAsJsonAsync("/api/v1/storefront", new { name = "Loja Logo", type = "Ecommerce", primaryDomain = host })).EnsureSuccessStatusCode();
        var logo = (await (await UploadAsync(c, Png(800, 400), "logo.png", "image/png", "logo")).Content.ReadFromJsonAsync<FileRow>())!;
        var photo = (await (await UploadAsync(c, Png(50, 50), "foto.png", "image/png")).Content.ReadFromJsonAsync<FileRow>())!;

        var shopper = fixture.Factory.CreateClient(new() { AllowAutoRedirect = false });
        shopper.DefaultRequestHeaders.Add("X-Forwarded-Host", host);
        var medium = await shopper.GetAsync($"/api/v1/public/files/{logo.Id}");
        medium.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        medium.Headers.Location!.ToString().ShouldContain("medium.webp");
        (await shopper.GetAsync($"/api/v1/public/files/{logo.Id}?size=thumb")).Headers.Location!.ToString().ShouldContain("thumb.webp");
        (await shopper.GetAsync($"/api/v1/public/files/{photo.Id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // O painel não tem domínio de loja: a empresa vem da sessão.
        var panel = fixture.Factory.CreateClient(new() { AllowAutoRedirect = false });
        panel.DefaultRequestHeaders.Authorization = c.DefaultRequestHeaders.Authorization;
        (await panel.GetAsync($"/api/v1/public/files/{logo.Id}")).StatusCode.ShouldBe(HttpStatusCode.Redirect);
    }

    [Fact]
    public async Task Recusa_tipo_nao_permitido_e_conteudo_disfarcado()
    {
        var c = Owner();
        (await UploadAsync(c, "%PDF-1.4 fake"u8.ToArray(), "nota.pdf", "application/pdf")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var disguised = await UploadAsync(c, "MZ executavel"u8.ToArray(), "foto.png", "image/png");
        disguised.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await disguised.Content.ReadAsStringAsync()).ShouldContain("files.content_mismatch");
        (await UploadAsync(c, Png(10, 10), "x.png", "image/png", "desconhecido")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await c.PostAsJsonAsync($"{Base}/uploads", new { purpose = "logo", fileName = "big.png", contentType = "image/png", size = 50L * 1024 * 1024 })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Upload_pre_assinado_confirma_e_apaga()
    {
        var tenant = Guid.CreateVersion7();
        var c = Owner(tenant);
        var png = Png(800, 600);
        var r = await c.PostAsJsonAsync($"{Base}/uploads", new { purpose = "catalog_image", fileName = "produto.png", contentType = "image/png", size = png.Length });
        r.StatusCode.ShouldBe(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        var ticket = (await r.Content.ReadFromJsonAsync<Ticket>())!;
        ticket.Method.ShouldBe("PUT");
        var key = ticket.UploadUrl.AbsolutePath["/upload/".Length..];
        key.ShouldStartWith($"{tenant}/");

        // Ainda não enviado.
        (await c.PostAsync($"{Base}/{ticket.FileId}/complete", null)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        await Storage.WriteAsync(key, png, "image/png");
        var done = await c.PostAsync($"{Base}/{ticket.FileId}/complete", null);
        done.StatusCode.ShouldBe(HttpStatusCode.OK, await done.Content.ReadAsStringAsync());
        var file = (await done.Content.ReadFromJsonAsync<FileRow>())!;
        file.Variants.Count.ShouldBe(3);
        (await c.GetFromJsonAsync<FileRow>($"{Base}/{file.Id}"))!.Status.ShouldBe("Ready");
        (await c.GetFromJsonAsync<Usage>($"{Base}/usage"))!.UsedBytes.ShouldBe(file.Bytes);

        (await c.DeleteAsync($"{Base}/{file.Id}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        Storage.Keys.ShouldNotContain(k => k.Contains(file.Id.ToString(), StringComparison.Ordinal));
        (await c.GetAsync($"{Base}/{file.Id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await c.GetFromJsonAsync<Usage>($"{Base}/usage"))!.UsedBytes.ShouldBe(0);
    }
}
