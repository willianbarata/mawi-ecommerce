using Orbe.Modules.Identity.Domain.Access;
using Orbe.Modules.Identity.Domain.Users;

namespace Orbe.Modules.Identity.UnitTests;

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
