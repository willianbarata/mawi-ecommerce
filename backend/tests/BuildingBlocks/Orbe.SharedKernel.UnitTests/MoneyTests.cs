using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.ValueObjects;

namespace Orbe.SharedKernel.UnitTests;

public sealed class MoneyTests
{
    [Fact]
    public void Soma_e_subtrai()
    {
        (Money.Brl(10.50m) + Money.Brl(2.25m)).Amount.ShouldBe(12.75m);
        (Money.Brl(10m) - Money.Brl(12m)).IsNegative.ShouldBeTrue();
    }

    [Fact]
    public void Nao_mistura_moedas()
    {
        Should.Throw<InvalidOperationException>(() => _ = Money.Brl(1) + new Money(1, "USD"));
    }

    [Theory]
    [InlineData(10.005, 10.01)]
    [InlineData(10.004, 10.00)]
    [InlineData(-10.005, -10.01)]
    public void Arredonda_para_centavos_away_from_zero(decimal input, decimal expected)
    {
        Money.Brl(input).Round().Amount.ShouldBe(expected);
    }

    [Fact]
    public void Default_struct_usa_brl()
    {
        default(Money).Currency.ShouldBe("BRL");
        (default(Money) + Money.Brl(5)).Amount.ShouldBe(5m);
    }

    [Fact]
    public void Rateio_coloca_centavos_no_item_de_maior_peso()
    {
        // Desconto de R$ 10,00 rateado entre itens de R$ 33,33 / R$ 33,33 / R$ 33,34
        var parts = Money.Brl(10m).Allocate([33.33m, 33.33m, 33.34m]);

        parts.Sum(p => p.Amount).ShouldBe(10m);
        parts[2].Amount.ShouldBe(3.34m);
    }

    [Fact]
    public void Divide_conta_em_partes_iguais()
    {
        // CA-FOOD-04: R$ 198,00 (180 + 10%) em 3 partes
        var parts = Money.Brl(198m).Split(3);
        parts.ShouldAllBe(p => p.Amount == 66m);

        var uneven = Money.Brl(100m).Split(3);
        uneven.Select(p => p.Amount).ShouldBe([33.34m, 33.33m, 33.33m]);
    }

    [Fact]
    public void Formata_em_reais()
    {
        // O separador entre "R$" e o valor varia entre NLS/ICU (espaço comum ou não separável).
        var text = new string(Money.Brl(1234.5m).ToString().Where(c => !char.IsWhiteSpace(c)).ToArray());
        text.ShouldBe("R$1.234,50");
    }

    [Fact]
    public void Percentual_aplicado()
    {
        new Percentage(10).ApplyTo(Money.Brl(180)).Amount.ShouldBe(18m);
        Should.Throw<ArgumentOutOfRangeException>(() => new Percentage(101));
    }

    [Fact]
    public void Quantidade_aceita_ate_3_casas()
    {
        var qty = new Quantity(0.300m, "kg");
        qty.Value.ShouldBe(0.3m);
        qty.Unit.ShouldBe("KG");
        Should.Throw<ArgumentException>(() => new Quantity(1.2345m));
    }
}

public sealed class ResultTests
{
    [Fact]
    public void Sucesso_e_falha()
    {
        Result<int> ok = 42;
        ok.IsSuccess.ShouldBeTrue();
        ok.Value.ShouldBe(42);

        Result<int> fail = Error.NotFound("x.not_found", "Não encontrado");
        fail.IsFailure.ShouldBeTrue();
        fail.Error.Type.ShouldBe(ErrorType.NotFound);
        Should.Throw<InvalidOperationException>(() => _ = fail.Value);
    }
}
