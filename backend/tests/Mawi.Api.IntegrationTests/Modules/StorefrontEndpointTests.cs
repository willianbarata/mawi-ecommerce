using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Mawi.Api.IntegrationTests.Infrastructure;
using Mawi.Modules.Storefront.Contracts;
using Mawi.Testing;
using Shouldly;
using Xunit;

namespace Mawi.Api.IntegrationTests.Modules;

[Collection(ApiCollection.Name)]
public sealed class StorefrontEndpointTests(ApiFixture fixture)
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task Storefront_fluxo_completo_publico_e_administrativo_com_cache_e_politicas()
    {
        var tenantId = Guid.CreateVersion7();
        var client = fixture.Factory.ClientFor(tenantId, "*");
        var publicClient = fixture.Factory.CreateClient();

        var primaryDomain = $"loja-{Guid.NewGuid():N}.mawi.test";
        var customDomain = $"custom-{Guid.NewGuid():N}.com.br";

        // 1. Cadastrar Storefront
        var sfReq = new
        {
            name = "MAWI Elegance Store",
            description = "Moda e estilo com entrega rápida",
            type = "Ecommerce",
            primaryDomain = primaryDomain,
            customDomain = customDomain,
            whatsAppNumber = "5511999998888",
            defaultSeoTitle = "MAWI Elegance - Loja Oficial",
            defaultSeoDescription = "Encontre as melhores roupas e acessórios",
            metaPixelId = "1234567890",
            googleAnalyticsId = "G-XYZ12345"
        };
        var createSfRes = await client.PutAsJsonAsync("/api/v1/storefront", sfReq);
        createSfRes.StatusCode.ShouldBe(HttpStatusCode.OK);

        // 2. Publicar loja
        var publishRes = await client.PostAsync("/api/v1/storefront/publish", null);
        publishRes.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // 3. Cadastrar Tema Visual
        var themeReq = new
        {
            preset = "Minimal",
            primaryColor = "#111827",
            secondaryColor = "#4F46E5",
            accentColor = "#059669",
            backgroundColor = "#F9FAFB",
            textColor = "#1F2937",
            fontFamily = "Plus Jakarta Sans",
            borderRadius = "12px",
            cardStyle = "shadow",
            logoUrl = "https://cdn.mawi.test/logo.png"
        };
        var themeRes = await client.PutAsJsonAsync("/api/v1/storefront/theme", themeReq);
        themeRes.StatusCode.ShouldBe(HttpStatusCode.OK);

        // 4. Cadastrar Menus
        var menuReq = new
        {
            location = "Header",
            name = "Menu Superior",
            itemsJson = """[{"label": "Início", "url": "/"}, {"label": "Vestuário", "url": "/c/vestuario"}]"""
        };
        var menuRes = await client.PutAsJsonAsync("/api/v1/storefront/menus", menuReq);
        menuRes.StatusCode.ShouldBe(HttpStatusCode.OK);

        // 5. Cadastrar Banners
        var bannerReq = new
        {
            title = "Coleção Verão 2027",
            subtitle = "Até 40% OFF no Pix",
            imageUrl = "https://cdn.mawi.test/banner-hero.jpg",
            buttonText = "Comprar Agora",
            linkUrl = "/c/verao",
            position = "Hero",
            sortOrder = 1,
            isActive = true
        };
        var bannerRes = await client.PostAsJsonAsync("/api/v1/storefront/banners", bannerReq);
        bannerRes.StatusCode.ShouldBe(HttpStatusCode.OK);

        // 6. Cadastrar Página Home com Blocos
        var pageReq = new
        {
            slug = "home",
            title = "Página Inicial",
            seoTitle = "MAWI Elegance - Moda Verão",
            seoDescription = "Compre online vestidos, camisetas e calçados",
            isPublished = true,
            blocks = new object[]
            {
                new { type = "BannerCarousel", title = "Destaques", settingsJson = "{}", isVisible = true },
                new { type = "FeaturedProducts", title = "Mais Vendidos", settingsJson = "{\"limit\": 8}", isVisible = true },
                new { type = "WhatsAppCta", title = "Dúvidas? Chame no WhatsApp", settingsJson = "{}", isVisible = true }
            }
        };
        var pageRes = await client.PostAsJsonAsync("/api/v1/storefront/pages", pageReq);
        pageRes.StatusCode.ShouldBe(HttpStatusCode.OK);

        // 7. Gerar Políticas Padrão (LGPD, CDC art. 49, etc.)
        var genReq = new
        {
            companyName = "MAWI Elegance Comércio Ltda",
            cnpj = "22.333.444/0001-55",
            email = "atendimento@mawielegance.com.br"
        };
        var genPoliciesRes = await client.PostAsJsonAsync("/api/v1/storefront/policies/generate-defaults", genReq);
        genPoliciesRes.StatusCode.ShouldBe(HttpStatusCode.OK);

        // 8. Cadastrar Redirecionamento 301
        var redirectReq = new
        {
            sourcePath = "/colecao-antiga",
            targetPath = "/c/verao",
            isPermanent = true,
            isActive = true
        };
        var redirectRes = await client.PostAsJsonAsync("/api/v1/storefront/redirects", redirectReq);
        redirectRes.StatusCode.ShouldBe(HttpStatusCode.OK);

        // ============================================================
        // TESTES PÚBLICOS POR HOST (F4-BE-02)
        // ============================================================

        // A. Consulta por PrimaryDomain
        var reqHost = new HttpRequestMessage(HttpMethod.Get, "/api/v1/public/storefront");
        reqHost.Headers.Host = primaryDomain;
        var pubStoreRes = await publicClient.SendAsync(reqHost);
        pubStoreRes.StatusCode.ShouldBe(HttpStatusCode.OK);

        var storeData = await pubStoreRes.Content.ReadFromJsonAsync<StorefrontPublicDto>(JsonOpts);
        storeData.ShouldNotBeNull();
        storeData.Name.ShouldBe("MAWI Elegance Store");
        storeData.Theme.ShouldNotBeNull();
        storeData.Theme.Preset.ShouldBe("Minimal");
        storeData.Theme.BorderRadius.ShouldBe("12px");
        storeData.Menus.Count.ShouldBeGreaterThanOrEqualTo(1);
        storeData.Banners.Count.ShouldBeGreaterThanOrEqualTo(1);
        storeData.Banners[0].Title.ShouldBe("Coleção Verão 2027");

        // B. Consulta por CustomDomain via X-Forwarded-Host
        var reqCustom = new HttpRequestMessage(HttpMethod.Get, "/api/v1/public/storefront");
        reqCustom.Headers.Add("X-Forwarded-Host", customDomain);
        var pubCustomRes = await publicClient.SendAsync(reqCustom);
        pubCustomRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var customData = await pubCustomRes.Content.ReadFromJsonAsync<StorefrontPublicDto>(JsonOpts);
        customData.ShouldNotBeNull();
        customData.Id.ShouldBe(storeData.Id);

        // C. Consulta de Página Pública por Slug
        var reqPage = new HttpRequestMessage(HttpMethod.Get, "/api/v1/public/storefront/pages/home");
        reqPage.Headers.Host = primaryDomain;
        var pubPageRes = await publicClient.SendAsync(reqPage);
        pubPageRes.StatusCode.ShouldBe(HttpStatusCode.OK);

        var pageData = await pubPageRes.Content.ReadFromJsonAsync<StorefrontPagePublicDto>(JsonOpts);
        pageData.ShouldNotBeNull();
        pageData.Title.ShouldBe("Página Inicial");
        pageData.Blocks.Count.ShouldBe(3);
        pageData.Blocks[0].Type.ShouldBe("BannerCarousel");
        pageData.Blocks[1].Type.ShouldBe("FeaturedProducts");
        pageData.Blocks[2].Type.ShouldBe("WhatsAppCta");

        // D. Consulta de Políticas Públicas
        var reqPolicies = new HttpRequestMessage(HttpMethod.Get, "/api/v1/public/storefront/policies");
        reqPolicies.Headers.Host = primaryDomain;
        var pubPoliciesRes = await publicClient.SendAsync(reqPolicies);
        pubPoliciesRes.StatusCode.ShouldBe(HttpStatusCode.OK);

        var policies = await pubPoliciesRes.Content.ReadFromJsonAsync<List<StorefrontPolicyPublicDto>>(JsonOpts);
        policies.ShouldNotBeNull();
        policies.Count.ShouldBeGreaterThanOrEqualTo(5);

        // Consulta específica da política de privacidade (LGPD)
        var reqPriv = new HttpRequestMessage(HttpMethod.Get, "/api/v1/public/storefront/policies/Privacy");
        reqPriv.Headers.Host = primaryDomain;
        var pubPrivRes = await publicClient.SendAsync(reqPriv);
        pubPrivRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var priv = await pubPrivRes.Content.ReadFromJsonAsync<StorefrontPolicyPublicDto>(JsonOpts);
        priv.ShouldNotBeNull();
        priv.Content.ShouldContain("13.709/2018");
        priv.Content.ShouldContain("22.333.444/0001-55");

        // Consulta específica de trocas e devoluções (CDC art. 49)
        var reqReturn = new HttpRequestMessage(HttpMethod.Get, "/api/v1/public/storefront/policies/ReturnsAndRefunds");
        reqReturn.Headers.Host = primaryDomain;
        var pubReturnRes = await publicClient.SendAsync(reqReturn);
        pubReturnRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var retPolicy = await pubReturnRes.Content.ReadFromJsonAsync<StorefrontPolicyPublicDto>(JsonOpts);
        retPolicy.ShouldNotBeNull();
        retPolicy.Content.ShouldContain("Art. 49 do CDC");
        retPolicy.Content.ShouldContain("7 (sete) dias");

        // E. Redirecionamento 301
        var reqRedir = new HttpRequestMessage(HttpMethod.Get, "/api/v1/public/storefront/redirects?path=/colecao-antiga");
        reqRedir.Headers.Host = primaryDomain;
        var pubRedirRes = await publicClient.SendAsync(reqRedir);
        pubRedirRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var redir = await pubRedirRes.Content.ReadFromJsonAsync<StorefrontRedirectDto>(JsonOpts);
        redir.ShouldNotBeNull();
        redir.TargetPath.ShouldBe("/c/verao");
        redir.IsPermanent.ShouldBeTrue();

        // F. Teste de Invalidação de Cache por Atualização
        var updatedSfReq = new
        {
            name = "MAWI Elegance Store - Nome Atualizado",
            description = "Nova descrição com cache invalidado",
            type = "Ecommerce",
            primaryDomain = primaryDomain,
            customDomain = customDomain
        };
        var updateRes = await client.PutAsJsonAsync("/api/v1/storefront", updatedSfReq);
        updateRes.StatusCode.ShouldBe(HttpStatusCode.OK);

        var reqHost2 = new HttpRequestMessage(HttpMethod.Get, "/api/v1/public/storefront");
        reqHost2.Headers.Host = primaryDomain;
        var pubStoreRes2 = await publicClient.SendAsync(reqHost2);
        pubStoreRes2.StatusCode.ShouldBe(HttpStatusCode.OK);

        var storeData2 = await pubStoreRes2.Content.ReadFromJsonAsync<StorefrontPublicDto>(JsonOpts);
        storeData2.ShouldNotBeNull();
        storeData2.Name.ShouldBe("MAWI Elegance Store - Nome Atualizado");
    }

    [Fact]
    public async Task F4_FE_10_painel_le_a_loja_em_formato_proprio_e_excluir_pagina_tira_do_ar_na_hora()
    {
        var client = fixture.Factory.ClientFor(Guid.CreateVersion7(), "*");
        var domain = $"loja-painel-{Guid.NewGuid():N}.mawi.test";
        (await client.PutAsJsonAsync("/api/v1/storefront", new { name = "Painel", type = "Ecommerce", primaryDomain = domain, whatsAppNumber = "11999998888" })).EnsureSuccessStatusCode();
        (await client.PostAsync("/api/v1/storefront/publish", null)).EnsureSuccessStatusCode();

        var admin = await client.GetFromJsonAsync<JsonElement>("/api/v1/storefront");
        admin.GetProperty("status").GetString().ShouldBe("Published");
        admin.GetProperty("whatsAppNumber").GetString().ShouldBe("11999998888");
        admin.TryGetProperty("tenantId", out _).ShouldBeFalse();
        admin.TryGetProperty("domainEvents", out _).ShouldBeFalse();

        var created = await client.PostAsJsonAsync("/api/v1/storefront/pages", new { slug = "quem-somos", title = "Quem somos", seoTitle = (string?)null, seoDescription = (string?)null, isPublished = true, blocks = new[] { new { id = (Guid?)null, type = "Text", title = "Nossa história", subtitle = (string?)null, settingsJson = "{}", isVisible = true } } });
        created.EnsureSuccessStatusCode();
        var page = await created.Content.ReadFromJsonAsync<JsonElement>();
        page.GetProperty("blocks")[0].GetProperty("type").GetString().ShouldBe("Text");
        var pageId = page.GetProperty("id").GetString();

        var pub = fixture.Factory.CreateClient();
        pub.DefaultRequestHeaders.Host = domain;
        (await pub.GetAsync("/api/v1/public/storefront/pages/quem-somos")).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await client.DeleteAsync($"/api/v1/storefront/pages/{pageId}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await pub.GetAsync("/api/v1/public/storefront/pages/quem-somos")).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var rule = await client.PostAsJsonAsync("/api/v1/ecommerce/shipping/rules", new { storefrontId = admin.GetProperty("id").GetGuid(), name = "Motoboy", type = "Neighborhood", price = 7m, estimatedDays = 0, neighborhood = "Centro" });
        rule.EnsureSuccessStatusCode();
        var ruleJson = await rule.Content.ReadFromJsonAsync<JsonElement>();
        ruleJson.GetProperty("type").GetString().ShouldBe("Neighborhood");
        ruleJson.TryGetProperty("tenantId", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task F4_FE_10_pagina_repetida_avisa_e_a_lista_traz_os_blocos_para_editar()
    {
        var client = fixture.Factory.ClientFor(Guid.CreateVersion7(), "*");
        (await client.PutAsJsonAsync("/api/v1/storefront", new { name = "Blocos", type = "Ecommerce", primaryDomain = $"loja-blocos-{Guid.NewGuid():N}.mawi.test" })).EnsureSuccessStatusCode();
        object Block(string type, string title) => new { id = (Guid?)null, type, title, subtitle = (string?)null, settingsJson = "{}", isVisible = true };
        object Home(params object[] blocks) => new { slug = "home", title = "Página inicial", seoTitle = (string?)null, seoDescription = (string?)null, isPublished = true, blocks };

        var created = await client.PostAsJsonAsync("/api/v1/storefront/pages", Home());
        created.EnsureSuccessStatusCode();
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString();

        // Criar de novo com o mesmo endereço: aviso claro, não erro interno.
        var repeated = await client.PostAsJsonAsync("/api/v1/storefront/pages", Home(Block("Faq", "Dúvidas")));
        repeated.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await repeated.Content.ReadAsStringAsync()).ShouldContain("Page.SlugTaken");

        // Editar a existente grava os blocos, e a lista (de onde o painel abre a edição) devolve todos, em ordem.
        (await client.PutAsJsonAsync($"/api/v1/storefront/pages/{id}", Home(Block("BannerCarousel", "A"), Block("Faq", "B")))).EnsureSuccessStatusCode();
        (await client.PutAsJsonAsync($"/api/v1/storefront/pages/{id}", Home(Block("BannerCarousel", "A"), Block("Faq", "B"), Block("WhatsAppCta", "C")))).EnsureSuccessStatusCode();
        var pages = await client.GetFromJsonAsync<JsonElement>("/api/v1/storefront/pages");
        pages.GetArrayLength().ShouldBe(1);
        pages[0].GetProperty("blocks").EnumerateArray().Select(b => b.GetProperty("title").GetString()).ShouldBe(["A", "B", "C"]);
    }

    [Fact]
    public async Task Backoffice_da_loja_exige_permissao_especifica()
    {
        // Um garçom ou caixa logado não altera a loja, o frete nem lê leads (dados pessoais).
        var client = fixture.Factory.ClientFor(Guid.CreateVersion7(), "sales.orders.write", "catalog.items.read");
        (await client.GetAsync("/api/v1/storefront")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await client.PutAsJsonAsync("/api/v1/storefront", new { name = "X", type = "Ecommerce", primaryDomain = $"x-{Guid.NewGuid():N}.mawi.test" })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await client.GetAsync($"/api/v1/ecommerce/leads?storefrontId={Guid.NewGuid()}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await client.PostAsync("/api/v1/ecommerce/checkout/expire-sessions", null)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var manager = fixture.Factory.ClientFor(Guid.CreateVersion7(), StorefrontPermissions.Manage);
        (await manager.GetAsync("/api/v1/storefront")).StatusCode.ShouldNotBe(HttpStatusCode.Forbidden); // 404: ainda sem loja
    }

    [Fact]
    public async Task Host_inexistente_retorna_404_not_found()
    {
        var publicClient = fixture.Factory.CreateClient();
        var req = new HttpRequestMessage(HttpMethod.Get, "/api/v1/public/storefront");
        req.Headers.Host = $"loja-fantasma-{Guid.NewGuid():N}.mawi.test";

        var res = await publicClient.SendAsync(req);
        res.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
