using Mawi.Modules.Files.Domain;

namespace Mawi.Modules.Files.UnitTests;

public sealed class FilePolicyTests
{
    private static readonly Guid Tenant = Guid.CreateVersion7();

    [Theory]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }, "image/jpeg")]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, "image/png")]
    [InlineData(new byte[] { 0x52, 0x49, 0x46, 0x46, 0, 0, 0, 0, 0x57, 0x45, 0x42, 0x50 }, "image/webp")]
    [InlineData(new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D }, "application/pdf")]
    [InlineData(new byte[] { 0xEF, 0xBB, 0xBF, 0x3C, 0x3F }, "application/xml")]
    [InlineData(new byte[] { 0x4D, 0x5A, 0x90 }, null)]
    public void Detecta_tipo_pela_assinatura(byte[] head, string? expected) => FilePolicies.DetectContentType(head).ShouldBe(expected);

    [Fact]
    public void Politica_por_finalidade_valida_tipo_e_tamanho()
    {
        var logo = FilePolicies.For("LOGO").Value;
        StoredFile.Start(Tenant, logo, "a.pdf", "application/pdf", 10, null).Error.Code.ShouldBe("files.type_not_allowed");
        StoredFile.Start(Tenant, logo, "a.png", "image/png", 3 * FilePolicies.MB, null).Error.Code.ShouldBe("files.too_large");
        FilePolicies.For("xyz").IsFailure.ShouldBeTrue();

        var file = StoredFile.Start(Tenant, logo, "../../etc/minha logo.PNG", "image/png; charset=binary", 100, null).Value;
        file.FileName.ShouldBe("minha logo.PNG");
        file.Key.ShouldBe($"{Tenant}/files/{file.Id}/original.png");
        file.VariantKey("thumb").ShouldBe($"{Tenant}/files/{file.Id}/thumb.webp");
    }

    [Fact]
    public void Conclui_uma_vez_e_soma_as_versoes()
    {
        var file = StoredFile.Start(Tenant, FilePolicies.For("catalog_image").Value, "x.jpg", "image/jpeg", 100, null).Value;
        file.MarkReady(120, "image/jpeg", 10, 10, [new FileVariant("thumb", "k", 10, 10, 30)]).IsSuccess.ShouldBeTrue();
        file.TotalBytes.ShouldBe(150);
        file.AllKeys().Count().ShouldBe(2);
        file.MarkReady(1, "image/jpeg", 1, 1, []).Error.Code.ShouldBe("files.already_completed");
    }
}
