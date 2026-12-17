using Mawi.SharedKernel.ValueObjects;
using Mawi.Testing;

namespace Mawi.SharedKernel.UnitTests;

public sealed class FakerTests
{
    [Fact]
    public void Gera_documentos_e_telefones_validos()
    {
        for (var i = 0; i < 200; i++)
        {
            Cpf.IsValid(BrazilianFaker.Cpf()).ShouldBeTrue();
            Cnpj.IsValid(BrazilianFaker.Cnpj()).ShouldBeTrue();
            Phone.Create(BrazilianFaker.Mobile()).IsSuccess.ShouldBeTrue();
        }
    }
}
