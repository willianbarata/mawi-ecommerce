using Orbe.Modules.Payments.Domain;

namespace Orbe.Modules.Payments.UnitTests;

public sealed class ChargeTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 21, 0, 0, TimeSpan.Zero);

    [Fact]
    public void BR_Code_usa_o_crc16_do_exemplo_do_manual_do_Pix()
    {
        // Exemplo do Manual de Padrões para Iniciação do Pix (BR Code estático).
        const string prefix = "00020126580014br.gov.bcb.pix0136123e4567-e12b-12d1-a456-4266554400005204000053039865802BR5913Fulano de Tal6008BRASILIA62070503***6304";
        PixBrCode.Crc16(prefix).ShouldBe("1D3D");
    }

    [Fact]
    public void BR_Code_tem_campos_emv_valor_e_crc_validos()
    {
        var code = PixBrCode.Build("pagamentos@orbe.test", "Pizzaria Bella Nápoli", "São Paulo", 56.9m, "ABC123");

        code.ShouldStartWith("000201");
        code.ShouldContain("0014br.gov.bcb.pix0120pagamentos@orbe.test");
        code.ShouldContain("540556.90");
        code.ShouldContain("5921PIZZARIA BELLA NAPOLI"); // sem acento, maiúsculo
        code.ShouldContain("6009SAO PAULO");
        code[^8..^4].ShouldBe("6304");
        code[^4..].ShouldBe(PixBrCode.Crc16(code[..^4]));
    }

    [Fact]
    public void CA_PAY_02_confirmacao_repetida_nao_paga_duas_vezes()
    {
        var charge = Charge.CreatePix(Guid.CreateVersion7(), Guid.CreateVersion7(), 50m, "simulated", Now, TimeSpan.FromMinutes(30)).Value;

        charge.ConfirmPaid(Now.AddMinutes(1)).Value.ShouldBeTrue();
        charge.ConfirmPaid(Now.AddMinutes(2)).Value.ShouldBeFalse();
        charge.ConfirmPaid(Now.AddMinutes(3)).Value.ShouldBeFalse();

        charge.Status.ShouldBe(ChargeStatus.Paid);
        charge.PaidAt.ShouldBe(Now.AddMinutes(1));
        charge.DomainEvents.OfType<ChargePaid>().ShouldHaveSingleItem();
    }

    [Fact]
    public void Cobranca_vence_mas_pagamento_atrasado_ainda_vale()
    {
        var charge = Charge.CreatePix(Guid.CreateVersion7(), Guid.CreateVersion7(), 10m, "simulated", Now, TimeSpan.FromMinutes(30)).Value;
        charge.ExpireIfDue(Now.AddMinutes(10)).ShouldBeFalse();
        charge.ExpireIfDue(Now.AddMinutes(31)).ShouldBeTrue();
        charge.Status.ShouldBe(ChargeStatus.Expired);

        charge.ConfirmPaid(Now.AddMinutes(40)).Value.ShouldBeTrue(); // o dinheiro entrou
        charge.Status.ShouldBe(ChargeStatus.Paid);
    }

    [Fact]
    public void Valor_invalido_nao_gera_cobranca()
    {
        Charge.CreatePix(Guid.CreateVersion7(), Guid.CreateVersion7(), 0m, "simulated", Now, TimeSpan.FromMinutes(30)).IsFailure.ShouldBeTrue();
        Charge.CreatePix(Guid.CreateVersion7(), Guid.CreateVersion7(), 10.001m, "simulated", Now, TimeSpan.FromMinutes(30)).IsFailure.ShouldBeTrue();
    }
}
