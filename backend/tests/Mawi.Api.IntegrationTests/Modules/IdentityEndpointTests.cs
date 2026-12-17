using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Mawi.Api.IntegrationTests.Infrastructure;

namespace Mawi.Api.IntegrationTests.Modules;

[Collection(ApiCollection.Name)]
public sealed class IdentityEndpointTests(ApiFixture fixture)
{
    private sealed record Session(string AccessToken, DateTimeOffset AccessTokenExpiresAt, string RefreshToken, Guid UserId, string UserName, Guid TenantId, List<TenantOption> Tenants);

    private sealed record TenantOption(Guid TenantId, string? Name);

    private sealed record MeContext(Guid UserId, string Name, string? Email, Guid TenantId, bool IsOwner, List<string> Permissions, List<string> Modules, bool HasPin, bool MfaEnabled = false);

    private sealed record MfaSetup(string Secret, string OtpAuthUri, string Issuer, string AccountName);

    private sealed record Role(Guid Id, string Name, string? SystemCode, List<string> Permissions);

    private sealed record Member(Guid Id, Guid UserId, string Name, string? Email, bool IsOwner, string Status, List<Guid> RoleIds);

    private static string NewEmail() => $"u{Guid.NewGuid():N}@teste.com.br";

    private HttpClient Anonymous => fixture.Factory.CreateClient();

    private HttpClient WithToken(string token)
    {
        var client = fixture.Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private async Task<HttpResponseMessage> LoginRaw(string login, string password, Guid? tenantId = null, string? mfaCode = null) =>
        await Anonymous.PostAsJsonAsync("/api/v1/auth/login", new { login, password, tenantId, mfaCode });

    private async Task<Session> Login(string login, string password = "Senha123", Guid? tenantId = null, string? mfaCode = null)
    {
        var response = await LoginRaw(login, password, tenantId, mfaCode);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<Session>())!;
    }

    [Fact]
    public async Task Login_retorna_sessao_e_contexto_do_proprietario()
    {
        var email = NewEmail();
        var tenant = await fixture.Factory.CreateTenantWithOwnerAsync(email);

        var session = await Login(email.ToUpperInvariant());
        session.TenantId.ShouldBe(tenant);
        session.Tenants.Select(t => t.TenantId).ShouldBe([tenant]);

        var me = await WithToken(session.AccessToken).GetFromJsonAsync<MeContext>("/api/v1/me/context");
        me!.IsOwner.ShouldBeTrue();
        me.Permissions.ShouldBe(["*"]);
        me.Email.ShouldBe(email);
        me.Modules.ShouldContain("identity");

        // O token real funciona nos módulos (proprietário tem "*").
        (await WithToken(session.AccessToken).GetAsync("/api/v1/template/items")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Senha_errada_retorna_401_e_bloqueia_apos_5_tentativas()
    {
        var email = NewEmail();
        await fixture.Factory.CreateTenantWithOwnerAsync(email);

        for (var i = 0; i < 4; i++)
        {
            var wrong = await LoginRaw(email, "Errada123");
            wrong.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            (await wrong.Content.ReadAsStringAsync()).ShouldContain("identity.auth.invalid_credentials");
        }

        var fifth = await LoginRaw(email, "Errada123");
        (await fifth.Content.ReadAsStringAsync()).ShouldContain("identity.auth.locked");

        // Mesmo com a senha certa, continua bloqueado por 15 minutos (RN-IAM-02).
        (await (await LoginRaw(email, "Senha123")).Content.ReadAsStringAsync()).ShouldContain("identity.auth.locked");
    }

    [Fact]
    public async Task Usuario_inexistente_tem_a_mesma_mensagem_de_senha_errada()
    {
        var response = await LoginRaw(NewEmail(), "Senha123");
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await response.Content.ReadAsStringAsync()).ShouldContain("identity.auth.invalid_credentials");
    }

    [Fact]
    public async Task Refresh_e_rotativo_e_reuso_revoga_a_familia()
    {
        var email = NewEmail();
        await fixture.Factory.CreateTenantWithOwnerAsync(email);
        var first = await Login(email);

        var refreshed = await Anonymous.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = first.RefreshToken });
        refreshed.StatusCode.ShouldBe(HttpStatusCode.OK);
        var second = (await refreshed.Content.ReadFromJsonAsync<Session>())!;
        second.RefreshToken.ShouldNotBe(first.RefreshToken);

        // Reuso do token antigo (já trocado) = suspeita de roubo → 401 e a família inteira é revogada.
        (await Anonymous.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = first.RefreshToken })).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await Anonymous.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = second.RefreshToken })).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Logout_invalida_o_refresh_token()
    {
        var email = NewEmail();
        await fixture.Factory.CreateTenantWithOwnerAsync(email);
        var session = await Login(email);

        (await Anonymous.PostAsJsonAsync("/api/v1/auth/logout", new { refreshToken = session.RefreshToken })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await Anonymous.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = session.RefreshToken })).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Usuario_em_duas_empresas_troca_de_tenant_e_nao_acessa_terceira()
    {
        var email = NewEmail();
        var tenantA = await fixture.Factory.CreateTenantWithOwnerAsync(email);
        var ownerB = NewEmail();
        var tenantB = await fixture.Factory.CreateTenantWithOwnerAsync(ownerB);

        // O dono de B adiciona a mesma pessoa como gerente em B (reaproveita o usuário existente).
        var sessionB = await Login(ownerB);
        var clientB = WithToken(sessionB.AccessToken);
        var roles = await clientB.GetFromJsonAsync<List<Role>>("/api/v1/identity/roles");
        var manager = roles!.Single(r => r.SystemCode == "manager");
        (await clientB.PostAsJsonAsync("/api/v1/identity/members", new { name = "Gerente", email, password = "Ignorada1", roleIds = new[] { manager.Id } }))
            .StatusCode.ShouldBe(HttpStatusCode.Created);

        var session = await Login(email, tenantId: tenantA);
        session.Tenants.Select(t => t.TenantId).ShouldBe([tenantA, tenantB], ignoreOrder: true);

        var switched = await WithToken(session.AccessToken).PostAsJsonAsync("/api/v1/auth/switch-tenant", new { tenantId = tenantB });
        switched.StatusCode.ShouldBe(HttpStatusCode.OK);
        var inB = (await switched.Content.ReadFromJsonAsync<Session>())!;
        var me = await WithToken(inB.AccessToken).GetFromJsonAsync<MeContext>("/api/v1/me/context");
        me!.TenantId.ShouldBe(tenantB);
        me.IsOwner.ShouldBeFalse();
        me.Permissions.ShouldContain("template.*");

        var other = await WithToken(session.AccessToken).PostAsJsonAsync("/api/v1/auth/switch-tenant", new { tenantId = Guid.CreateVersion7() });
        other.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Caixa_tem_permissoes_limitadas()
    {
        var owner = NewEmail();
        await fixture.Factory.CreateTenantWithOwnerAsync(owner);
        var ownerClient = WithToken((await Login(owner)).AccessToken);
        var cashierRole = (await ownerClient.GetFromJsonAsync<List<Role>>("/api/v1/identity/roles"))!.Single(r => r.SystemCode == "cashier");

        var cashierEmail = NewEmail();
        (await ownerClient.PostAsJsonAsync("/api/v1/identity/members", new { name = "Caixa", email = cashierEmail, password = "Caixa1234", roleIds = new[] { cashierRole.Id } }))
            .StatusCode.ShouldBe(HttpStatusCode.Created);

        var cashier = WithToken((await Login(cashierEmail, "Caixa1234")).AccessToken);
        (await cashier.GetAsync("/api/v1/identity/members")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await cashier.GetAsync("/api/v1/template/items")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Papeis_padrao_nao_podem_ser_excluidos_e_personalizados_sim()
    {
        var owner = NewEmail();
        await fixture.Factory.CreateTenantWithOwnerAsync(owner);
        var client = WithToken((await Login(owner)).AccessToken);
        var roles = (await client.GetFromJsonAsync<List<Role>>("/api/v1/identity/roles"))!;
        roles.Count.ShouldBe(11);

        (await client.DeleteAsync($"/api/v1/identity/roles/{roles.First(r => r.SystemCode == "cashier").Id}")).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        var created = await client.PostAsJsonAsync("/api/v1/identity/roles", new { name = "Estoquista", permissions = new[] { "inventory.*", "catalog.items.read" } });
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var id = await created.Content.ReadFromJsonAsync<Guid>();

        (await client.PostAsJsonAsync("/api/v1/identity/roles", new { name = "Inválido", permissions = new[] { "NÃO VALE" } })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await client.DeleteAsync($"/api/v1/identity/roles/{id}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var permissions = await client.GetFromJsonAsync<List<string>>("/api/v1/identity/permissions");
        permissions.ShouldNotBeNull();
        permissions.ShouldContain("identity.users.write");
        permissions.ShouldContain("template.items.read");
    }

    [Fact]
    public async Task CA_IAM_01_caixa_obtem_autorizacao_do_gerente_por_pin()
    {
        var owner = NewEmail();
        await fixture.Factory.CreateTenantWithOwnerAsync(owner);
        var ownerSession = await Login(owner);
        var ownerClient = WithToken(ownerSession.AccessToken);
        (await ownerClient.PutAsJsonAsync("/api/v1/me/pin", new { currentPassword = "Senha123", pin = "4321" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var cashierRole = (await ownerClient.GetFromJsonAsync<List<Role>>("/api/v1/identity/roles"))!.Single(r => r.SystemCode == "cashier");
        var cashierEmail = NewEmail();
        await ownerClient.PostAsJsonAsync("/api/v1/identity/members", new { name = "Caixa", email = cashierEmail, password = "Caixa1234", roleIds = new[] { cashierRole.Id } });
        var cashier = WithToken((await Login(cashierEmail, "Caixa1234")).AccessToken);

        var ok = await cashier.PostAsJsonAsync("/api/v1/identity/step-up", new { pin = "4321", permission = "sales.orders.cancel" });
        ok.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await ok.Content.ReadAsStringAsync());
        json.RootElement.GetProperty("supervisorUserId").GetGuid().ShouldBe(ownerSession.UserId);
        json.RootElement.GetProperty("authorizationToken").GetString().ShouldNotBeNullOrEmpty();

        (await cashier.PostAsJsonAsync("/api/v1/identity/step-up", new { pin = "0000", permission = "sales.orders.cancel" })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Ultimo_proprietario_nao_pode_ser_suspenso()
    {
        var owner = NewEmail();
        await fixture.Factory.CreateTenantWithOwnerAsync(owner);
        var client = WithToken((await Login(owner)).AccessToken);
        var members = (await client.GetFromJsonAsync<List<Member>>("/api/v1/identity/members"))!;

        var response = await client.PostAsync($"/api/v1/identity/members/{members.Single().Id}/suspend", null);
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await response.Content.ReadAsStringAsync()).ShouldContain("identity.member.last_owner");
    }

    [Fact]
    public async Task Troca_de_senha_exige_a_senha_atual_e_politica_minima()
    {
        var email = NewEmail();
        await fixture.Factory.CreateTenantWithOwnerAsync(email);
        var client = WithToken((await Login(email)).AccessToken);

        (await client.PutAsJsonAsync("/api/v1/me/password", new { currentPassword = "errada", newPassword = "NovaSenha1" })).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.PutAsJsonAsync("/api/v1/me/password", new { currentPassword = "Senha123", newPassword = "curta" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await client.PutAsJsonAsync("/api/v1/me/password", new { currentPassword = "Senha123", newPassword = "NovaSenha1" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await Login(email, "NovaSenha1");
    }

    [Fact]
    public async Task Mfa_totp_configura_exige_no_login_e_desativa()
    {
        var email = NewEmail();
        await fixture.Factory.CreateTenantWithOwnerAsync(email);
        var session = await Login(email);
        var client = WithToken(session.AccessToken);

        // Senha errada não inicia o setup do MFA.
        (await client.PostAsJsonAsync("/api/v1/me/mfa/setup", new { currentPassword = "errada" })).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var setupRes = await client.PostAsJsonAsync("/api/v1/me/mfa/setup", new { currentPassword = "Senha123" });
        setupRes.StatusCode.ShouldBe(HttpStatusCode.OK);
        var setup = (await setupRes.Content.ReadFromJsonAsync<MfaSetup>())!;
        setup.Secret.ShouldNotBeNullOrWhiteSpace();
        setup.OtpAuthUri.ShouldStartWith("otpauth://totp/MAWI:");

        // Código inválido não ativa.
        var badConfirm = await client.PostAsJsonAsync("/api/v1/me/mfa/confirm", new { code = "000000" });
        badConfirm.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await badConfirm.Content.ReadAsStringAsync()).ShouldContain("identity.auth.mfa_invalid_code");

        var code = Mawi.Modules.Identity.Domain.Users.TotpAuthenticator.ComputeCode(setup.Secret, DateTimeOffset.UtcNow);
        (await client.PostAsJsonAsync("/api/v1/me/mfa/confirm", new { code })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var me = await client.GetFromJsonAsync<MeContext>("/api/v1/me/context");
        me!.MfaEnabled.ShouldBeTrue();

        // Com MFA ativo, login sem código retorna identity.auth.mfa_required.
        var withoutMfa = await LoginRaw(email, "Senha123");
        withoutMfa.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await withoutMfa.Content.ReadAsStringAsync()).ShouldContain("identity.auth.mfa_required");

        // Código errado retorna identity.auth.mfa_invalid_code.
        var wrongMfa = await LoginRaw(email, "Senha123", mfaCode: "000000");
        wrongMfa.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await wrongMfa.Content.ReadAsStringAsync()).ShouldContain("identity.auth.mfa_invalid_code");

        // Código válido conclui o login.
        var validCode = Mawi.Modules.Identity.Domain.Users.TotpAuthenticator.ComputeCode(setup.Secret, DateTimeOffset.UtcNow);
        var mfaSession = await Login(email, "Senha123", mfaCode: validCode);
        mfaSession.AccessToken.ShouldNotBeNullOrEmpty();

        // Desativa MFA com senha e código TOTP válidos.
        var disableClient = WithToken(mfaSession.AccessToken);
        (await disableClient.PostAsJsonAsync("/api/v1/me/mfa/disable", new { currentPassword = "Senha123", code = validCode })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // Volta a entrar apenas com senha.
        await Login(email, "Senha123");
    }
}
