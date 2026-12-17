using Mawi.Modules.Identity.Domain.Access;
using Mawi.Modules.Identity.Domain.Users;

namespace Mawi.Modules.Identity.UnitTests;

public sealed class UserTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Normaliza_email_e_celular()
    {
        var user = User.Create("  Maria  ", "Maria@Exemplo.com", "(11) 98765-4321", "hash", Now).Value;
        user.Name.ShouldBe("Maria");
        user.Email.ShouldBe("maria@exemplo.com");
        user.Phone.ShouldBe("5511987654321");
    }

    [Fact]
    public void Exige_email_ou_celular()
    {
        User.Create("Maria", null, null, "hash", Now).Error.Code.ShouldBe("identity.user.login_required");
    }

    [Fact]
    public void RN_IAM_02_bloqueia_apos_5_falhas_por_15_minutos()
    {
        var user = User.Create("Maria", "m@x.com", null, "hash", Now).Value;
        for (var i = 0; i < 4; i++)
        {
            user.RegisterFailedLogin(Now);
        }

        user.IsLocked(Now).ShouldBeFalse();
        user.RegisterFailedLogin(Now);
        user.IsLocked(Now).ShouldBeTrue();
        user.IsLocked(Now.AddMinutes(16)).ShouldBeFalse();
    }

    [Theory]
    [InlineData("Senha123", true)]
    [InlineData("senhasemnumero", false)]
    [InlineData("12345678", false)]
    [InlineData("Ab1", false)]
    public void Politica_de_senha(string password, bool ok) => PasswordPolicy.IsAcceptable(password).ShouldBe(ok);

    [Fact]
    public void Totp_rfc6238_gera_e_valida_codigo_com_janela_de_relogio()
    {
        // Segredo de teste RFC 6238 ("12345678901234567890" em ASCII → Base32 GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ).
        var secret = TotpAuthenticator.EncodeBase32("12345678901234567890"u8);
        secret.ShouldBe("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ");
        TotpAuthenticator.DecodeBase32(secret).ShouldBe("12345678901234567890"u8.ToArray());

        var code = TotpAuthenticator.ComputeCode(secret, Now);
        code.Length.ShouldBe(6);

        TotpAuthenticator.VerifyCode(secret, code, Now).ShouldBeTrue();
        TotpAuthenticator.VerifyCode(secret, code, Now.AddSeconds(30)).ShouldBeTrue();
        TotpAuthenticator.VerifyCode(secret, code, Now.AddSeconds(-30)).ShouldBeTrue();
        TotpAuthenticator.VerifyCode(secret, code, Now.AddSeconds(90)).ShouldBeFalse();
        TotpAuthenticator.VerifyCode(secret, "000000", Now).ShouldBeFalse();

        var uri = TotpAuthenticator.BuildOtpAuthUri("MAWI", "admin@mawi.app", secret);
        uri.ShouldStartWith("otpauth://totp/MAWI:admin%40mawi.app?secret=");
        uri.ShouldContain("digits=6&period=30");
    }

    [Fact]
    public void Fluxo_mfa_no_usuario_inicia_confirma_valida_e_desativa()
    {
        var user = User.Create("Maria", "m@x.com", null, "hash", Now).Value;
        user.MfaEnabled.ShouldBeFalse();

        user.ConfirmMfaSetup("123456", Now).Error.Code.ShouldBe("identity.mfa.setup_not_started");

        var secret = user.BeginMfaSetup();
        secret.Length.ShouldBeGreaterThanOrEqualTo(32);
        user.MfaEnabled.ShouldBeFalse();

        user.ConfirmMfaSetup("000000", Now).Error.Code.ShouldBe("identity.auth.mfa_invalid_code");
        user.MfaEnabled.ShouldBeFalse();

        var validCode = TotpAuthenticator.ComputeCode(secret, Now);
        user.ConfirmMfaSetup(validCode, Now).IsSuccess.ShouldBeTrue();
        user.MfaEnabled.ShouldBeTrue();
        user.MfaPendingSecret.ShouldBeNull();
        user.MfaEnabledAt.ShouldBe(Now);

        user.VerifyMfaCode(validCode, Now).ShouldBeTrue();
        user.VerifyMfaCode("999999", Now).ShouldBeFalse();

        user.DisableMfa();
        user.MfaEnabled.ShouldBeFalse();
        user.MfaSecret.ShouldBeNull();
    }
}

public sealed class PermissionTests
{
    [Theory]
    [InlineData("*", "sales.orders.cancel", true)]
    [InlineData("sales.*", "sales.orders.cancel", true)]
    [InlineData("sales.orders.*", "sales.orders.cancel", true)]
    [InlineData("sales.orders.cancel", "sales.orders.cancel", true)]
    [InlineData("sales.orders.read", "sales.orders.cancel", false)]
    [InlineData("salesx.*", "sales.orders.cancel", false)]
    [InlineData("pos.*", "sales.orders.cancel", false)]
    public void Curingas_de_permissao(string granted, string required, bool expected) =>
        PermissionFormat.Grants([granted], required).ShouldBe(expected);

    [Theory]
    [InlineData("catalog.items.read", true)]
    [InlineData("catalog.*", true)]
    [InlineData("*", true)]
    [InlineData("Catalog.Items", false)]
    [InlineData("catalog", false)]
    [InlineData("a.b.c.d", false)]
    public void Formato_de_permissao(string permission, bool valid) => PermissionFormat.IsValid(permission).ShouldBe(valid);

    [Fact]
    public void Papel_proprietario_nao_pode_ser_alterado()
    {
        var owner = Role.Create(Guid.CreateVersion7(), "Proprietário", ["*"], "owner").Value;
        owner.Update("Outro", ["catalog.*"]).Error.Code.ShouldBe("identity.role.owner_immutable");
    }

    [Fact]
    public void Catalogo_de_papeis_padrao_tem_permissoes_validas()
    {
        SystemRoleCatalog.Defaults.Count.ShouldBe(11);
        SystemRoleCatalog.Defaults.SelectMany(d => d.Permissions).ShouldAllBe(p => PermissionFormat.IsValid(p));
    }

    [Theory]
    [InlineData("1234", true)]
    [InlineData("123456", true)]
    [InlineData("123", false)]
    [InlineData("12a4", false)]
    public void Pin_de_4_a_6_digitos(string pin, bool ok) => Membership.IsValidPin(pin).ShouldBe(ok);
}
