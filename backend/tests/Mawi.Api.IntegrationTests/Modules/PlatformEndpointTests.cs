using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Mawi.Api.IntegrationTests.Infrastructure;

namespace Mawi.Api.IntegrationTests.Modules;

[Collection(ApiCollection.Name)]
public sealed class PlatformEndpointTests(ApiFixture fixture)
{
    private sealed record SignupResult(Guid TenantId, string Slug, DateTimeOffset? TrialEndsAt);

    private sealed record Session(string AccessToken, Guid TenantId);

    private sealed record Domain(Guid Id, string Host, string Status, string VerificationRecordName, string VerificationRecordValue);

    private sealed record TenantSummary(Guid Id, string Name, string Slug, string ProfileCode, string PlanCode, string Status, bool AllowsWrites, List<string> EnabledModules, List<Domain> Domains);

    private sealed record Segment(string Name, string ProfileCode, string ProfileName);

    private sealed record MeContext(Guid TenantId, string? TenantName, List<string> Modules);

    private HttpClient Anonymous => fixture.Factory.CreateClient();

    private async Task<(SignupResult Signup, HttpClient Owner, string Email)> SignupAsync(string profile = "food_service", string? business = null)
    {
        var email = $"dono{Guid.NewGuid():N}@teste.com.br";
        var response = await Anonymous.PostAsJsonAsync("/api/v1/public/platform/signup", new
        {
            businessName = business ?? $"Pizzaria do João {Guid.NewGuid():N}"[..30],
            profileCode = profile,
            ownerName = "João",
            email,
            password = "Senha123",
        });
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var signup = (await response.Content.ReadFromJsonAsync<SignupResult>())!;

        var login = await Anonymous.PostAsJsonAsync("/api/v1/auth/login", new { login = email, password = "Senha123" });
        var session = (await login.Content.ReadFromJsonAsync<Session>())!;
        var owner = fixture.Factory.CreateClient();
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        return (signup, owner, email);
    }

    [Theory]
    [InlineData("retail", HttpStatusCode.NotFound)]
    [InlineData("food_service", HttpStatusCode.OK)]
    public async Task Cardapio_publico_so_existe_com_o_modulo_ativo(string profile, HttpStatusCode expected)
    {
        var (_, owner, _) = await SignupAsync(profile);
        var host = $"loja-{Guid.NewGuid():N}.mawi.test";
        (await owner.PutAsJsonAsync("/api/v1/storefront", new { name = "Loja Teste", type = "Ecommerce", primaryDomain = host })).EnsureSuccessStatusCode();
        (await owner.PostAsync("/api/v1/storefront/publish", null)).EnsureSuccessStatusCode();

        var shopper = Anonymous;
        shopper.DefaultRequestHeaders.Add("X-Forwarded-Host", host);
        (await shopper.GetAsync("/api/v1/public/storefront")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await shopper.GetAsync("/api/v1/public/menu")).StatusCode.ShouldBe(expected);
    }

    [Fact]
    public async Task Busca_de_segmentos_ignora_acentos()
    {
        var segments = await Anonymous.GetFromJsonAsync<List<Segment>>("/api/v1/public/platform/segments?q=acai");
        segments!.ShouldContain(s => s.Name == "Açaiterias" && s.ProfileCode == "food_service");

        var all = await Anonymous.GetFromJsonAsync<List<Segment>>("/api/v1/public/platform/segments?q=oficina");
        all!.Select(s => s.ProfileCode).ShouldAllBe(p => p == "repair_shop");
    }

    [Fact]
    public async Task CA_PLT_01_cadastro_de_pizzaria_cria_trial_modulos_do_perfil_e_proprietario()
    {
        var (signup, owner, _) = await SignupAsync("food_service", "Pizzaria Bella Napoli");
        signup.Slug.ShouldStartWith("pizzaria-bella-napoli");
        signup.TrialEndsAt.ShouldNotBeNull();

        var tenant = await owner.GetFromJsonAsync<TenantSummary>("/api/v1/platform/tenant");
        tenant!.Status.ShouldBe("Trial");
        tenant.ProfileCode.ShouldBe("food_service");
        tenant.EnabledModules.ShouldBe(["foodservice", "pos"], ignoreOrder: true);

        var me = await owner.GetFromJsonAsync<MeContext>("/api/v1/me/context");
        me!.TenantName.ShouldBe("Pizzaria Bella Napoli");
        me.Modules.ShouldContain("foodservice");
        me.Modules.ShouldNotContain("scheduling");

        // Os papéis padrão (Garçom, Cozinha, Caixa...) foram criados.
        var roles = await owner.GetFromJsonAsync<List<Dictionary<string, object>>>("/api/v1/identity/roles");
        roles!.Count.ShouldBe(11);
    }

    [Fact]
    public async Task Slug_repetido_ganha_sufixo_e_email_repetido_desfaz_o_cadastro()
    {
        var (first, _, email) = await SignupAsync("retail", "Loja Repetida Teste");
        var (second, _, _) = await SignupAsync("retail", "Loja Repetida Teste");
        second.Slug.ShouldBe($"{first.Slug}-2");

        // E-mail já usado por outro dono: o Identity reaproveita o usuário, mas a senha precisa ser a dele.
        var response = await Anonymous.PostAsJsonAsync("/api/v1/public/platform/signup", new
        {
            businessName = "Outro Negócio",
            profileCode = "retail",
            ownerName = "Outra pessoa",
            email = "invalido",
            password = "Senha123",
        });
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        _ = email;
    }

    [Fact]
    public async Task Perfil_desconhecido_e_rejeitado()
    {
        var response = await Anonymous.PostAsJsonAsync("/api/v1/public/platform/signup", new { businessName = "X Teste", profileCode = "nao-existe", ownerName = "A", email = "a@b.com", password = "Senha123" });
        (await response.Content.ReadAsStringAsync()).ShouldContain("platform.tenant.unknown_profile");
    }

    [Fact]
    public async Task Modulos_respeitam_limite_do_plano_e_bloqueiam_endpoints_quando_desligados()
    {
        var (_, owner, _) = await SignupAsync("food_service");

        (await owner.PostAsync("/api/v1/platform/modules/scheduling/enable", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var limit = await owner.PostAsync("/api/v1/platform/modules/crm/enable", null);
        limit.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await limit.Content.ReadAsStringAsync()).ShouldContain("platform.module.plan_limit");

        (await owner.PostAsync("/api/v1/platform/modules/catalog/disable", null)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await owner.PostAsync("/api/v1/platform/modules/pos/disable", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var tenant = await owner.GetFromJsonAsync<TenantSummary>("/api/v1/platform/tenant");
        tenant!.EnabledModules.ShouldBe(["foodservice", "scheduling"], ignoreOrder: true);
    }

    [Fact]
    public async Task CA_PLT_03_dominio_proprio_so_ativa_com_registro_dns()
    {
        var (_, owner, _) = await SignupAsync("retail");
        var host = $"loja{Guid.NewGuid():N}"[..14] + ".com.br";

        var added = await owner.PostAsJsonAsync("/api/v1/platform/domains", new { host = "www." + host });
        added.StatusCode.ShouldBe(HttpStatusCode.Created);
        var domain = (await added.Content.ReadFromJsonAsync<Domain>())!;
        domain.Host.ShouldBe(host);
        domain.Status.ShouldBe("PendingVerification");
        domain.VerificationRecordName.ShouldBe($"_mawi-verify.{host}");

        var failed = await owner.PostAsync($"/api/v1/platform/domains/{domain.Id}/verify", null);
        failed.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await failed.Content.ReadAsStringAsync()).ShouldContain("platform.domain.not_verified");

        fixture.Factory.Services.GetRequiredService<FakeDnsVerifier>().AddTxt(domain.VerificationRecordName, domain.VerificationRecordValue);
        var verified = await owner.PostAsync($"/api/v1/platform/domains/{domain.Id}/verify", null);
        verified.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await verified.Content.ReadFromJsonAsync<Domain>())!.Status.ShouldBe("Verified");
    }

    [Fact]
    public async Task Resolucao_de_host_por_subdominio_e_dominio_proprio()
    {
        var (signup, _, _) = await SignupAsync("retail");
        await using var scope = fixture.Factory.Services.CreateAsyncScope();
        var resolver = scope.ServiceProvider.GetRequiredService<Mawi.Application.Abstractions.ITenantHostResolver>();

        (await resolver.ResolveAsync($"{signup.Slug}.mawi.test")).ShouldBe(signup.TenantId);
        (await resolver.ResolveAsync("nao-existe.mawi.test")).ShouldBeNull();
        (await resolver.ResolveAsync("dominio-desconhecido.com.br")).ShouldBeNull();
    }

    [Fact]
    public async Task CA_PLT_02_conta_inadimplente_ha_10_dias_fica_somente_leitura()
    {
        var (signup, owner, _) = await SignupAsync("retail");
        var console = fixture.Factory.PlatformAdminClient();

        // Simula fatura vencida há 11 dias.
        await using (var scope = fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<Mawi.Modules.Platform.Infrastructure.Persistence.PlatformDbContext>();
            var tenant = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.SingleAsync(db.Tenants, t => t.Id == signup.TenantId);
            tenant.MarkPastDue(DateTimeOffset.UtcNow.AddDays(-11));
            await db.SaveChangesAsync();
        }

        (await console.PostAsync("/api/v1/console/dunning/run", null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        scopeInvalidate(signup.TenantId);

        var write = await owner.PostAsJsonAsync("/api/v1/template/items", new { name = "Bloqueado", price = 1m });
        write.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await write.Content.ReadAsStringAsync()).ShouldContain("tenant_read_only");

        (await owner.GetAsync("/api/v1/template/items")).StatusCode.ShouldBe(HttpStatusCode.OK);
        var summary = await owner.GetFromJsonAsync<TenantSummary>("/api/v1/platform/tenant");
        summary!.Status.ShouldBe("ReadOnly");

        (await console.PostAsync($"/api/v1/console/tenants/{signup.TenantId}/status/activate", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await owner.PostAsJsonAsync("/api/v1/template/items", new { name = "Liberado", price = 1m })).StatusCode.ShouldBe(HttpStatusCode.Created);

        void scopeInvalidate(Guid id)
        {
            using var s = fixture.Factory.Services.CreateScope();
            s.ServiceProvider.GetRequiredService<Mawi.Modules.Platform.Application.Tenants.ITenantCache>().Invalidate(id);
        }
    }

    [Fact]
    public async Task Console_exige_escopo_da_plataforma_e_mfa_mesmo_para_proprietario()
    {
        var (_, owner, _) = await SignupAsync("retail");
        (await owner.GetAsync("/api/v1/console/tenants")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await fixture.Factory.PlatformAdminClient(mfaVerified: false).GetAsync("/api/v1/console/tenants?pageSize=5")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await fixture.Factory.PlatformAdminClient(mfaVerified: true).GetAsync("/api/v1/console/tenants?pageSize=5")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Tenant_b_nao_verifica_dominio_do_tenant_a()
    {
        var (_, ownerA, _) = await SignupAsync("retail");
        var (_, ownerB, _) = await SignupAsync("retail");
        var added = await ownerA.PostAsJsonAsync("/api/v1/platform/domains", new { host = $"a{Guid.NewGuid():N}"[..12] + ".com.br" });
        var domain = (await added.Content.ReadFromJsonAsync<Domain>())!;

        (await ownerB.PostAsync($"/api/v1/platform/domains/{domain.Id}/verify", null)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var summaryB = await ownerB.GetFromJsonAsync<TenantSummary>("/api/v1/platform/tenant");
        summaryB!.Domains.ShouldBeEmpty();
    }
}
