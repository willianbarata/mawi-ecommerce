using Mawi.Modules.Customers.Domain;
using Mawi.SharedKernel.ValueObjects;

namespace Mawi.Modules.Customers.UnitTests;

public sealed class CustomerTests
{
    private static readonly Guid Tenant = Guid.CreateVersion7();
    private static readonly DateTimeOffset Now = new(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);

    private static Customer New(string name = "Maria Silva") => Customer.Create(Tenant, PersonType.Individual, name).Value;

    private static Address Sé() => Address.Create("01001000", "Praça da Sé", "100", "Sé", "São Paulo", "SP").Value;

    [Fact]
    public void RN_CUS_01_cadastro_rapido_so_com_nome()
    {
        var c = New();
        c.Name.ShouldBe("Maria Silva");
        c.Document.ShouldBeNull();
        Customer.Create(Tenant, PersonType.Individual, " ").IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Valida_cpf_para_pessoa_fisica_e_cnpj_para_juridica()
    {
        var c = New();
        c.UpdateProfile(PersonType.Individual, "Maria", null, "529.982.247-25", null, null, "(11) 98765-4321", null, "Maria@X.com", null, null).IsSuccess.ShouldBeTrue();
        c.Document.ShouldBe("52998224725");
        c.Phone.ShouldBe("5511987654321");
        c.Email.ShouldBe("maria@x.com");

        c.UpdateProfile(PersonType.Individual, "Maria", null, "11.222.333/0001-81", null, null, null, null, null, null, null).IsFailure.ShouldBeTrue();
        c.UpdateProfile(PersonType.Company, "Oficina LTDA", null, "11.222.333/0001-81", null, null, null, null, null, null, null).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Primeiro_endereco_vira_padrao_e_novo_padrao_substitui()
    {
        var c = New();
        var first = c.AddAddress("Casa", Sé(), false);
        first.IsDefault.ShouldBeTrue();
        c.AddAddress("Trabalho", Sé(), true);
        c.Addresses.Count(a => a.IsDefault).ShouldBe(1);
        c.Addresses.Single(a => a.IsDefault).Label.ShouldBe("Trabalho");
    }

    [Fact]
    public void RN_CUS_04_vale_o_ultimo_consentimento()
    {
        var c = New();
        c.HasConsent("marketing_whatsapp").ShouldBeFalse();
        c.RecordConsent("marketing_whatsapp", true, Now, "balcão", "Aceito receber ofertas");
        c.HasConsent("marketing_whatsapp").ShouldBeTrue();
        c.RecordConsent("marketing_whatsapp", false, Now.AddDays(1), "whatsapp", "SAIR");
        c.HasConsent("marketing_whatsapp").ShouldBeFalse();
        c.Consents.Count.ShouldBe(2);
    }

    [Fact]
    public void Ativo_normaliza_placa_para_busca()
    {
        var c = New();
        var car = c.AddAsset("vehicle", "Gol prata", new Dictionary<string, string> { ["plate"] = "abc-1d23", ["make"] = "VW" }).Value;
        car.Fields["plate"].ShouldBe("ABC1D23");
        car.SearchKey.ShouldContain("ABC1D23");
    }

    [Fact]
    public void RN_CUS_02_mesclagem_preserva_historico_e_completa_dados()
    {
        var kept = New("Maria Silva");
        kept.UpdateProfile(PersonType.Individual, "Maria Silva", null, null, null, null, "11987654321", null, null, "cliente antiga", null);
        var duplicate = New("Maria S.");
        duplicate.UpdateProfile(PersonType.Individual, "Maria S.", null, "52998224725", null, null, "11912345678", null, "maria@x.com", "prefere Pix", null);
        duplicate.AddAddress("Casa", Sé(), true);
        duplicate.AddAsset("pet", "Rex", new Dictionary<string, string> { ["name"] = "Rex" });
        duplicate.RecordConsent("marketing_whatsapp", true, Now, "balcão", null);

        kept.MergeFrom(duplicate).IsSuccess.ShouldBeTrue();

        kept.Document.ShouldBe("52998224725");
        kept.Email.ShouldBe("maria@x.com");
        kept.SecondaryPhone.ShouldBe("5511912345678");
        kept.Notes.ShouldBe("cliente antiga\nprefere Pix");
        kept.Addresses.Count.ShouldBe(1);
        kept.Assets.Single().Name.ShouldBe("Rex");
        kept.HasConsent("marketing_whatsapp").ShouldBeTrue();
        duplicate.Status.ShouldBe(CustomerStatus.Merged);
        duplicate.MergedIntoId.ShouldBe(kept.Id);
        kept.MergeFrom(duplicate).IsFailure.ShouldBeTrue();
        kept.MergeFrom(kept).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void RN_CUS_05_anonimizacao_remove_dados_pessoais()
    {
        var c = New();
        c.UpdateProfile(PersonType.Individual, "Maria", null, "52998224725", null, new DateOnly(1990, 1, 1), "11987654321", null, "m@x.com", "nota", null);
        c.AddAddress("Casa", Sé(), true);
        c.Anonymize(Now);
        c.Name.ShouldStartWith("Cliente anonimizado");
        c.Document.ShouldBeNull();
        c.Phone.ShouldBeNull();
        c.Email.ShouldBeNull();
        c.Addresses.ShouldBeEmpty();
        c.Status.ShouldBe(CustomerStatus.Anonymized);
    }
}
