using System.IO.Compression;
using System.Text;
using Orbe.Infrastructure.Documents;

namespace Orbe.Infrastructure.IntegrationTests;

/// <summary>Codificadores de código de barras e gerador de PDF (sem banco).</summary>
public sealed class DocumentsTests
{
    [Fact]
    public void Tabela_do_code128_tem_107_simbolos_distintos_com_11_modulos()
    {
        Barcodes.Code128Patterns.Length.ShouldBe(107);
        Barcodes.Code128Patterns.Distinct().Count().ShouldBe(107);
        Barcodes.Code128Patterns[..106].ShouldAllBe(p => p.Sum(c => c - '0') == 11 && p.Length == 6);
        Barcodes.Code128Patterns[106].Sum(c => c - '0').ShouldBe(13); // stop
    }

    [Theory]
    [InlineData("7894900011517", true)]
    [InlineData("7894900011518", false)]
    [InlineData("96385074", true)]
    [InlineData("ABC123", false)]
    public void Digito_verificador_gtin(string code, bool valid) => Barcodes.IsValidGtin(code).ShouldBe(valid);

    [Fact]
    public void Ean13_tem_95_modulos_com_guardas_e_paridade_pelo_primeiro_digito()
    {
        var code = Barcodes.Encode("7894900011517")!;
        code.Symbology.ShouldBe("EAN-13");
        code.Modules.Length.ShouldBe(95);
        Bits(code, 0, 3).ShouldBe("101");
        Bits(code, 45, 5).ShouldBe("01010");
        Bits(code, 92, 3).ShouldBe("101");

        // 1º dígito 7 → paridade LGLGLG: 2º dígito (8) em L, 3º (9) em G.
        Bits(code, 3, 7).ShouldBe("0110111");
        Bits(code, 10, 7).ShouldBe("0010111");

        // Lado direito em R: último dígito 7 = complemento de L(7) "0111011".
        Bits(code, 85, 7).ShouldBe("1000100");
    }

    [Fact]
    public void Ean8_tem_67_modulos()
    {
        var code = Barcodes.Encode("96385074")!;
        code.Symbology.ShouldBe("EAN-8");
        code.Modules.Length.ShouldBe(67);
    }

    [Fact]
    public void Sku_vira_code128_com_checksum_modulo_103()
    {
        var code = Barcodes.Encode("CAM-P-AZU")!;
        code.Symbology.ShouldBe("Code 128");

        // start + 9 caracteres + checksum (11 módulos cada) + stop (13).
        code.Modules.Length.ShouldBe((11 * 11) + 13);
        code.Modules[0].ShouldBeTrue();
        code.Modules[^1].ShouldBeTrue();

        // Exemplo publicado: "PJJ123C" com Start A (103) tem verificador 54 (mesmos valores no conjunto B).
        Barcodes.Code128Checksum([103, .. "PJJ123C".Select(c => c - 32)]).ShouldBe(54);
    }

    [Fact]
    public void Pdf_valido_com_paginas_xref_e_acentos_em_winansi()
    {
        var pdf = new SimplePdf();
        var page = pdf.AddPage(40, 25);
        page.Text(2, 5, "Pão de açúcar (500 g)", 7, PdfFont.Bold);
        page.Barcode(Barcodes.Encode("7894900011517")!, 1, 8, 38, 8).ShouldBeGreaterThan(0);
        pdf.AddPage(40, 25);

        var bytes = pdf.ToBytes();
        var text = Encoding.Latin1.GetString(bytes);
        text.ShouldStartWith("%PDF-1.4");
        text.ShouldContain("/Count 2");
        text.ShouldContain("/WinAnsiEncoding");
        text.TrimEnd().ShouldEndWith("%%EOF");

        // O offset do xref aponta para a tabela.
        var startxref = int.Parse(text[(text.LastIndexOf("startxref", StringComparison.Ordinal) + 10)..].Split('\n')[0]);
        text[startxref..].ShouldStartWith("xref");

        // O texto vai escapado e em Latin-1 dentro do stream comprimido.
        var content = Inflate(bytes, text, firstStream: true);
        content.ShouldContain(@"(Pão de açúcar \(500 g\)) Tj");
        content.ShouldContain(" re f");
    }

    [Fact]
    public void Travessao_menos_e_aspas_curvas_viram_caracteres_do_winansi()
    {
        var pdf = new SimplePdf();
        pdf.AddPage(100, 50).Text(2, 10, "Desconto −R$ 5 — “promo”…", 8);
        var bytes = pdf.ToBytes();
        var content = Inflate(bytes, Encoding.Latin1.GetString(bytes), firstStream: true);
        content.ShouldNotContain("?");
        content.ShouldContain("-R$ 5 \u0097 \u0093promo\u0094\u0085");
    }

    [Fact]
    public void Codigo_que_nao_cabe_nao_e_desenhado()
    {
        var page = new SimplePdf().AddPage(40, 25);
        page.Barcode(Barcodes.Code128(new string('X', 40)), 1, 8, 38, 8).ShouldBe(0);
    }

    [Fact]
    public void Texto_longo_e_cortado_e_quebrado_para_caber()
    {
        SimplePdf.Fit("Camiseta básica de algodão orgânico tamanho único", 30, 8).ShouldEndWith("...");
        SimplePdf.TextWidth(SimplePdf.Fit("Camiseta básica de algodão orgânico", 30, 8), 8).ShouldBeLessThanOrEqualTo(30);
        var lines = SimplePdf.Wrap("Pizza grande de calabresa com cebola e azeitonas pretas", 35, 7, 2);
        lines.Count.ShouldBe(2);
        lines.ShouldAllBe(l => SimplePdf.TextWidth(l, 7, PdfFont.Regular) <= 35);
    }

    private static string Bits(BarcodeModules code, int start, int length) =>
        new(code.Modules.Skip(start).Take(length).Select(b => b ? '1' : '0').ToArray());

    private static string Inflate(byte[] bytes, string text, bool firstStream)
    {
        _ = firstStream;
        var start = text.IndexOf("stream\n", StringComparison.Ordinal) + 7;
        var end = text.IndexOf("\nendstream", start, StringComparison.Ordinal);
        using var input = new MemoryStream(bytes, start, end - start);
        using var zlib = new ZLibStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        zlib.CopyTo(output);
        return Encoding.Latin1.GetString(output.ToArray());
    }
}
