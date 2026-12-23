using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Mawi.Api.IntegrationTests.Infrastructure;
using Mawi.Infrastructure.Jobs;
using Shouldly;
using Xunit;

namespace Mawi.Api.IntegrationTests.Modules;

/// <summary>Rotinas por empresa (F0-BE-11): o Worker gera OS preventivas, envia campanhas agendadas e roda os demais jobs sozinho.</summary>
[Collection(ApiCollection.Name)]
public sealed class TenantRoutinesTests(ApiFixture fixture)
{
    [Fact]
    public async Task Worker_roda_as_rotinas_de_cada_empresa_no_intervalo_de_cada_uma()
    {
        var tenant = Guid.CreateVersion7();
        var a = fixture.Factory.ClientFor(tenant, "*");
        await a.PutAsJsonAsync("/api/v1/crm/settings", new { marketingIntervalDays = 3, quietStartHour = 0, quietEndHour = 0, surveyEnabled = true, surveyDelayHours = 0, surveyCooldownDays = 30, attributionDays = 7 });
        var customer = await (await a.PostAsJsonAsync("/api/v1/customers", new { type = "Individual", name = "Contrato Rotina", phone = "1133330001" })).Content.ReadFromJsonAsync<Guid>();
        var start = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(-3)).AddMonths(-1).AddDays(3);
        (await a.PostAsJsonAsync("/api/v1/service-orders/contracts", new { name = "Mensal", customerId = customer, intervalMonths = 1, startDate = start, leadDays = 7 })).EnsureSuccessStatusCode();
        var segment = (await (await a.PostAsJsonAsync("/api/v1/crm/segments", new { name = "Todos", filter = new { } })).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var campaign = (await (await a.PostAsJsonAsync("/api/v1/crm/campaigns", new { name = "Agendada", segmentId = segment, channel = "WhatsApp", message = "Oi {nome}" })).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        (await a.PostAsJsonAsync($"/api/v1/crm/campaigns/{campaign}/schedule", new { at = DateTimeOffset.UtcNow.AddSeconds(1) })).EnsureSuccessStatusCode();
        await Task.Delay(1500);

        var runner = new TenantRoutinesBackgroundService(fixture.Factory.Services.GetRequiredService<IServiceScopeFactory>(), NullLogger<TenantRoutinesBackgroundService>.Instance);
        (await runner.RunForTenantsAsync([tenant], CancellationToken.None)).ShouldBe(13); // lembretes, 2 de OS, 3 fiscais, 4 do CRM, 2 de pagamentos e vencimento de pedidos
        (await runner.RunForTenantsAsync([tenant], CancellationToken.None)).ShouldBe(0); // cada uma espera o próprio intervalo

        (await a.GetFromJsonAsync<JsonElement>($"/api/v1/service-orders?customerId={customer}")).GetArrayLength().ShouldBe(1);
        (await a.GetFromJsonAsync<JsonElement>("/api/v1/crm/campaigns")).EnumerateArray().Single().GetProperty("status").GetString().ShouldBe("Sent");
        (await runner.RunForTenantsAsync([tenant], CancellationToken.None, force: true)).ShouldBe(13);
        (await a.GetFromJsonAsync<JsonElement>($"/api/v1/service-orders?customerId={customer}")).GetArrayLength().ShouldBe(1); // idempotente
    }
}
