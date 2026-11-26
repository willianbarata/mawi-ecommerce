namespace Orbe.Infrastructure.Documents;

/// <summary>Código de barras como sequência de módulos (true = barra) e o texto legível abaixo dele.</summary>
public sealed record BarcodeModules(bool[] Modules, string Text, string Symbology);

/// <summary>
/// Codificadores de código de barras sem dependências externas (etiquetas, recibos, comandas).
/// EAN-13/EAN-8 para códigos GTIN válidos; Code 128 (conjunto B) para SKU e códigos internos.
/// </summary>
public static class Barcodes
{
    // Padrões L (ímpar) do EAN; R é o complemento de L e G é R invertido.
    private static readonly string[] EanL = ["0001101", "0011001", "0010011", "0111101", "0100011", "0110001", "0101111", "0111011", "0110111", "0001011"];

    // Paridade das 6 primeiras posições conforme o 1º dígito do EAN-13 (L = ímpar, G = par).
    private static readonly string[] Ean13Parity = ["LLLLLL", "LLGLGG", "LLGGLG", "LLGGGL", "LGLLGG", "LGGLLG", "LGGGLL", "LGLGLG", "LGLGGL", "LGGLGL"];

    /// <summary>Larguras barra/espaço dos 107 símbolos do Code 128 (103 = Start A, 104 = Start B, 105 = Start C, 106 = Stop).</summary>
    internal static readonly string[] Code128Patterns =
    [
        "212222", "222122", "222221", "121223", "121322", "131222", "122213", "122312", "132212", "221213",
        "221312", "231212", "112232", "122132", "122231", "113222", "123122", "123221", "223211", "221132",
        "221231", "213212", "223112", "312131", "311222", "321122", "321221", "312212", "322112", "322211",
        "212123", "212321", "232121", "111323", "131123", "131321", "112313", "132113", "132311", "211313",
        "231113", "231311", "112133", "112331", "132131", "113123", "113321", "133121", "313121", "211331",
        "231131", "213113", "213311", "213131", "311123", "311321", "331121", "312113", "312311", "332111",
        "314111", "221411", "431111", "111224", "111422", "121124", "121421", "141122", "141221", "112214",
        "112412", "122114", "122411", "142112", "142211", "241211", "221114", "413111", "241112", "134111",
        "111242", "121142", "121241", "114212", "124112", "124211", "411212", "421112", "421211", "212141",
        "214121", "412121", "111143", "111341", "131141", "114113", "114311", "411113", "411311", "113141",
        "114131", "311141", "411131", "211412", "211214", "211232", "2331112",
    ];

    /// <summary>EAN-13/EAN-8 quando o código é um GTIN com dígito verificador válido; senão Code 128.</summary>
    public static BarcodeModules? Encode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return null;
        }

        code = code.Trim();
        if (code.Length == 13 && IsValidGtin(code))
        {
            return Ean13(code);
        }

        if (code.Length == 8 && IsValidGtin(code))
        {
            return Ean8(code);
        }

        return Code128(code);
    }

    /// <summary>Dígito verificador GS1 (pesos 3 e 1 a partir da direita).</summary>
    public static bool IsValidGtin(string code)
    {
        if (code.Length < 8 || !code.All(char.IsAsciiDigit))
        {
            return false;
        }

        var sum = 0;
        for (int i = code.Length - 2, weight = 3; i >= 0; i--, weight = weight == 3 ? 1 : 3)
        {
            sum += (code[i] - '0') * weight;
        }

        return (10 - (sum % 10)) % 10 == code[^1] - '0';
    }

    public static BarcodeModules Ean13(string code)
    {
        if (code.Length != 13 || !IsValidGtin(code))
        {
            throw new ArgumentException("EAN-13 inválido.", nameof(code));
        }

        var parity = Ean13Parity[code[0] - '0'];
        var bits = new System.Text.StringBuilder("101");
        for (var i = 1; i <= 6; i++)
        {
            var l = EanL[code[i] - '0'];
            bits.Append(parity[i - 1] == 'L' ? l : G(l));
        }

        bits.Append("01010");
        for (var i = 7; i <= 12; i++)
        {
            bits.Append(R(EanL[code[i] - '0']));
        }

        bits.Append("101");
        return new BarcodeModules(ToModules(bits.ToString()), code, "EAN-13");
    }

    public static BarcodeModules Ean8(string code)
    {
        if (code.Length != 8 || !IsValidGtin(code))
        {
            throw new ArgumentException("EAN-8 inválido.", nameof(code));
        }

        var bits = new System.Text.StringBuilder("101");
        for (var i = 0; i < 4; i++)
        {
            bits.Append(EanL[code[i] - '0']);
        }

        bits.Append("01010");
        for (var i = 4; i < 8; i++)
        {
            bits.Append(R(EanL[code[i] - '0']));
        }

        bits.Append("101");
        return new BarcodeModules(ToModules(bits.ToString()), code, "EAN-8");
    }

    /// <summary>Code 128 conjunto B (ASCII 32–126); caracteres fora da faixa viram "?".</summary>
    public static BarcodeModules Code128(string text)
    {
        var values = new List<int> { 104 };
        foreach (var ch in text)
        {
            values.Add(ch is >= ' ' and <= '~' ? ch - 32 : '?' - 32);
        }

        values.Add(Code128Checksum(values));
        values.Add(106);

        var modules = new List<bool>();
        foreach (var value in values)
        {
            var pattern = Code128Patterns[value];
            for (var i = 0; i < pattern.Length; i++)
            {
                modules.AddRange(Enumerable.Repeat(i % 2 == 0, pattern[i] - '0'));
            }
        }

        return new BarcodeModules([.. modules], text, "Code 128");
    }

    /// <summary>Soma ponderada módulo 103: start + Σ valor × posição.</summary>
    internal static int Code128Checksum(IReadOnlyList<int> valuesWithStart)
    {
        var sum = valuesWithStart[0];
        for (var i = 1; i < valuesWithStart.Count; i++)
        {
            sum += valuesWithStart[i] * i;
        }

        return sum % 103;
    }

    private static string R(string l) => new(l.Select(c => c == '0' ? '1' : '0').ToArray());

    private static string G(string l) => new(R(l).Reverse().ToArray());

    private static bool[] ToModules(string bits) => bits.Select(c => c == '1').ToArray();
}
