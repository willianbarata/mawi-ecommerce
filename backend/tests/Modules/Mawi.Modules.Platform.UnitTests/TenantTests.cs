using Mawi.Modules.Platform.Domain.Catalog;
using Mawi.Modules.Platform.Domain.Tenants;

namespace Mawi.Modules.Platform.UnitTests;

public sealed class TenantTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 25, 12, 0, 0, TimeSpan.Zero);

    private static Tenant NewTenant() => Tenant.Create(Guid.CreateVersion7(), "Pizzaria do João", "pizzaria-do-joao", "food_service", "profissional", null, Now).Value;

    [Theory]
    [InlineData("Pizzaria do João", "pizzaria-do-joao")]
    [InlineData("Açaí & Cia.", "acai-cia")]
    [InlineData("AB", "ab-loja")]
    public void Slug_gerado_do_nome(string name, string slug) => Tenant.SlugFrom(name).ShouldBe(slug);

    [Theory]
    [InlineData("app", false)]
    [InlineData("ab", false)]
    [InlineData("-loja", false)]
    [InlineData("Loja", false)]
    [InlineData("minha-loja", true)]
    public void RN_PLT_04_slug_valido_e_nao_reservado(string slug, bool ok) => Tenant.IsValidSlug(slug).ShouldBe(ok);

    [Fact]
    public void Nasce_em_trial_de_14_dias()
    {
        var tenant = NewTenant();
        tenant.Status.ShouldBe(TenantStatus.Trial);
        tenant.TrialEndsAt.ShouldBe(Now.AddDays(14));
    }

    [Theory]
    [InlineData(0, TenantStatus.Active)]
    [InlineData(1, TenantStatus.PastDue)]
    [InlineData(10, TenantStatus.ReadOnly)]
    [InlineData(30, TenantStatus.Suspended)]
    public void RN_PLT_02_regua_de_inadimplencia(int daysLate, TenantStatus expected)
    {
        var tenant = NewTenant();
        tenant.Activate(Now);
        tenant.MarkPastDue(Now);
        tenant.ApplyDunning(Now.AddDays(daysLate).AddMinutes(1));
        tenant.Status.ShouldBe(expected);
    }

    [Fact]
    public void Trial_vencido_entra_na_regua()
    {
        var tenant = NewTenant();
        tenant.ApplyDunning(Now.AddDays(14 + 11)).ShouldBeTrue();
        tenant.Status.ShouldBe(TenantStatus.ReadOnly);
        tenant.AllowsWrites.ShouldBeFalse();
    }

    [Fact]
    public void RN_PLT_03_desligar_modulo_preserva_historico_e_religa()
    {
        var tenant = NewTenant();
        tenant.EnableModule("pos", "perfil", Now).ShouldBeTrue();
        tenant.EnableModule("pos", "perfil", Now).ShouldBeFalse();
        tenant.DisableModule("pos", Now).ShouldBeTrue();
        tenant.HasModule("pos").ShouldBeFalse();
        tenant.HasModule("catalog").ShouldBeTrue();
        tenant.EnableModule("pos", "adicional", Now).ShouldBeTrue();
        tenant.Modules.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData("minhaloja.com.br", true)]
    [InlineData("www.MinhaLoja.com.br", true)]
    [InlineData("localhost", false)]
    [InlineData("loja", false)]
    public void Dominio_proprio_validado(string host, bool ok) =>
        NewTenant().AddCustomDomain(host, Now).IsSuccess.ShouldBe(ok);

    [Fact]
    public void Catalogo_tem_12_perfis_e_mais_de_180_segmentos_com_perfil_valido()
    {
        BusinessCatalog.Profiles.Count.ShouldBe(12);
        BusinessCatalog.Segments.Count.ShouldBeGreaterThanOrEqualTo(180);
        BusinessCatalog.Segments.ShouldAllBe(s => BusinessCatalog.FindProfile(s.ProfileCode) != null);
        BusinessCatalog.SearchSegments("pizza").ShouldContain(s => s.Name == "Pizzarias");
    }

    [Fact]
    public void Busca_de_segmentos_nao_corta_a_lista()
    {
        BusinessCatalog.SearchSegments(null).Count.ShouldBe(BusinessCatalog.Segments.Count);
        BusinessCatalog.SearchSegments("lojas").Count.ShouldBeGreaterThan(20);
        BusinessCatalog.SearchSegments("roupa").ShouldContain(s => s.Name == "Lojas de roupas infantis");
    }
}
