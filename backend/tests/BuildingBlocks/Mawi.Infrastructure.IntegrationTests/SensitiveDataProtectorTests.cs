using Mawi.Infrastructure.Security;
using Shouldly;

namespace Mawi.Infrastructure.IntegrationTests;

/// <summary>Criptografia de dados sensíveis em coluna (F9-BE-10, docs/10 — segurança). Sem banco.</summary>
public sealed class SensitiveDataProtectorTests
{
    private static readonly AesGcmSensitiveDataProtector Protector = AesGcmSensitiveDataProtector.FromConfiguration(AesGcmSensitiveDataProtector.DevelopmentKey, isProduction: false);

    [Fact]
    public void Ida_e_volta_preserva_o_texto_e_nao_guarda_nada_legivel()
    {
        const string health = "Alergia a dipirona; hipertensa; gestante (12 semanas).";
        var sealedValue = Protector.Protect(health, "tenant-a");
        sealedValue.ShouldStartWith("v1.");
        sealedValue.ShouldNotContain("dipirona");
        Protector.Unprotect(sealedValue, "tenant-a").ShouldBe(health);
    }

    [Fact]
    public void Mesmo_texto_gera_cifrados_diferentes()
    {
        Protector.Protect("igual", "t").ShouldNotBe(Protector.Protect("igual", "t"));
    }

    [Fact]
    public void Copiado_para_outra_empresa_ou_adulterado_nao_decifra()
    {
        var sealedValue = Protector.Protect("dado de saúde", "tenant-a");
        Protector.Unprotect(sealedValue, "tenant-b").ShouldBeNull();

        var tampered = sealedValue[..^2] + (sealedValue[^2] == 'A' ? "B" : "A") + sealedValue[^1];
        Protector.Unprotect(tampered, "tenant-a").ShouldBeNull();
        Protector.Unprotect("texto puro", "tenant-a").ShouldBeNull();

        var otherKey = new AesGcmSensitiveDataProtector(new byte[32]);
        otherKey.Unprotect(sealedValue, "tenant-a").ShouldBeNull();
    }

    [Fact]
    public void Producao_recusa_chave_de_desenvolvimento_e_chave_de_tamanho_errado()
    {
        Should.Throw<InvalidOperationException>(() => AesGcmSensitiveDataProtector.FromConfiguration(AesGcmSensitiveDataProtector.DevelopmentKey, isProduction: true));
        Should.Throw<InvalidOperationException>(() => AesGcmSensitiveDataProtector.FromConfiguration(Convert.ToBase64String(new byte[16]), isProduction: false));
        Should.Throw<InvalidOperationException>(() => AesGcmSensitiveDataProtector.FromConfiguration("não é base64!", isProduction: false));
        Should.Throw<InvalidOperationException>(() => AesGcmSensitiveDataProtector.FromConfiguration(null, isProduction: false));
    }
}
