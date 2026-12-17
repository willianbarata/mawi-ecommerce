using Mawi.SharedKernel.ValueObjects;

namespace Mawi.SharedKernel.UnitTests;

public sealed class CpfTests
{
    [Theory]
    [InlineData("529.982.247-25")]
    [InlineData("52998224725")]
    [InlineData(" 529 982 247 25 ")]
    public void Aceita_cpf_valido_em_qualquer_formato(string input)
    {
        var result = Cpf.Create(input);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Value.ShouldBe("52998224725");
        result.Value.Formatted.ShouldBe("529.982.247-25");
        result.Value.Masked.ShouldBe("***.982.247-**");
    }

    [Theory]
    [InlineData("529.982.247-24")]
    [InlineData("111.111.111-11")]
    [InlineData("123")]
    [InlineData("")]
    [InlineData(null)]
    public void Rejeita_cpf_invalido(string? input)
    {
        var result = Cpf.Create(input);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("cpf.invalid");
    }
}

public sealed class CnpjTests
{
    [Theory]
    [InlineData("11.222.333/0001-81", "11222333000181")]
    [InlineData("11222333000181", "11222333000181")]
    [InlineData("12.ABC.345/01DE-35", "12ABC34501DE35")]
    [InlineData("12abc34501de35", "12ABC34501DE35")]
    public void Aceita_cnpj_numerico_e_alfanumerico(string input, string expected)
    {
        var result = Cnpj.Create(input);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Value.ShouldBe(expected);
    }

    [Fact]
    public void Formata_cnpj()
    {
        Cnpj.Create("11222333000181").Value.Formatted.ShouldBe("11.222.333/0001-81");
    }

    [Theory]
    [InlineData("11.222.333/0001-82")]
    [InlineData("00000000000000")]
    [InlineData("12ABC34501DE36")]
    [InlineData("12ABC34501DEAB")]
    [InlineData("1122233300018")]
    public void Rejeita_cnpj_invalido(string input)
    {
        Cnpj.Create(input).IsFailure.ShouldBeTrue();
    }
}

public sealed class PhoneTests
{
    [Theory]
    [InlineData("(11) 98765-4321", "5511987654321", "(11) 98765-4321", true)]
    [InlineData("+55 11 98765 4321", "5511987654321", "(11) 98765-4321", true)]
    [InlineData("011987654321", "5511987654321", "(11) 98765-4321", true)]
    [InlineData("1133334444", "551133334444", "(11) 3333-4444", false)]
    public void Normaliza_telefone(string input, string value, string formatted, bool mobile)
    {
        var phone = Phone.Create(input).Value;

        phone.Value.ShouldBe(value);
        phone.Formatted.ShouldBe(formatted);
        phone.IsMobile.ShouldBe(mobile);
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("11887654321")]
    [InlineData("1193334444")]
    public void Rejeita_telefone_invalido(string input)
    {
        Phone.Create(input).IsFailure.ShouldBeTrue();
    }
}

public sealed class CepEmailSlugTests
{
    [Fact]
    public void Cep_formatado()
    {
        Cep.Create("01001000").Value.Formatted.ShouldBe("01001-000");
        Cep.Create("01001-000").IsSuccess.ShouldBeTrue();
        Cep.Create("0100100").IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Email_normalizado()
    {
        Email.Create("  Joao@Exemplo.COM ").Value.Value.ShouldBe("joao@exemplo.com");
        Email.Create("sem-arroba").IsFailure.ShouldBeTrue();
    }

    [Theory]
    [InlineData("Camiseta Básica Azul", "camiseta-basica-azul")]
    [InlineData("  Pizza 1/2 Calabresa & Muçarela!! ", "pizza-1-2-calabresa-mucarela")]
    [InlineData("???", "item")]
    public void Slug_gerado_a_partir_do_texto(string input, string expected)
    {
        Slug.From(input).Value.ShouldBe(expected);
    }

    [Fact]
    public void Endereco_valida_campos()
    {
        var ok = Address.Create("01001-000", "Praça da Sé", "100", "Sé", "São Paulo", "sp");
        ok.IsSuccess.ShouldBeTrue();
        ok.Value.State.ShouldBe("SP");

        var fail = Address.Create("x", "", "", "", "", "XX");
        fail.IsFailure.ShouldBeTrue();
        fail.Error.FieldErrors!.Keys.ShouldBe(["zipCode", "street", "number", "district", "city", "state"], ignoreOrder: true);
    }
}
