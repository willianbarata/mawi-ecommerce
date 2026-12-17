using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Mawi.Api.IntegrationTests.Infrastructure;
using Mawi.Application.Abstractions;
using Mawi.Infrastructure.Outbox;
using Mawi.Modules.Scheduling.Domain;
using Mawi.Modules.Scheduling.Infrastructure;
using Shouldly;
using Xunit;

namespace Mawi.Api.IntegrationTests.Modules;

public sealed class SlotEngineTests
{
    [Fact]
    public void CA_SCH_01_servico_30_min_com_buffer_10_em_agenda_9_12_com_agendamento_as_10()
    {
        var monday = new DateOnly(2026, 12, 7);
        var at = (int h, int m) => SchedulingSettings.FromLocal(monday.ToDateTime(new TimeOnly(h, m)));
        var busy = new List<(DateTimeOffset, DateTimeOffset)> { (at(10, 0), at(10, 40)) };

        var slots = SlotEngine.Slots(monday, [new WorkingHours(DayOfWeek.Monday, new TimeOnly(9, 0), new TimeOnly(12, 0))], busy, 40, 10, DateTimeOffset.MinValue);

        slots.ShouldBe([at(9, 0), at(9, 10), at(9, 20), at(10, 40), at(10, 50), at(11, 0), at(11, 10), at(11, 20)]);
    }

    [Fact]
    public void Folga_no_dia_e_antecedencia_minima_tiram_horarios()
    {
        var monday = new DateOnly(2026, 12, 7);
        var hours = new[] { new WorkingHours(DayOfWeek.Tuesday, new TimeOnly(9, 0), new TimeOnly(12, 0)) };
        SlotEngine.Slots(monday, hours, [], 30, 15, DateTimeOffset.MinValue).ShouldBeEmpty();
        var earliest = SchedulingSettings.FromLocal(monday.AddDays(1).ToDateTime(new TimeOnly(11, 0)));
        SlotEngine.Slots(monday.AddDays(1), hours, [], 30, 15, earliest).Select(s => SchedulingSettings.ToLocal(s).ToString("HH:mm")).ShouldBe(["11:00", "11:15", "11:30"]);
    }

    /// <summary>
    /// F9-QA-01 (propriedades do motor de slots, com sementes fixas — sem dependência nova): para agendas aleatórias,
    /// todo slot cabe no expediente, está alinhado ao passo e não encosta em nada ocupado; e todo horário alinhado livre aparece.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(42)]
    [InlineData(2026)]
    public void F9_QA_01_propriedades_do_motor_de_slots_em_agendas_aleatorias(int seed)
    {
        var random = new Random(seed);
        for (var run = 0; run < 150; run++)
        {
            var date = new DateOnly(2026, 1, 5).AddDays(random.Next(0, 360));
            var step = new[] { 5, 10, 15, 20, 30 }[random.Next(5)];
            var occupy = random.Next(1, 13) * 10;
            var shifts = Enumerable.Range(0, random.Next(1, 3)).Select(_ =>
            {
                var startHalfHour = random.Next(12, 36);
                return new WorkingHours(date.DayOfWeek, new TimeOnly(0, 0).AddMinutes(startHalfHour * 30), new TimeOnly(0, 0).AddMinutes(Math.Min(47, startHalfHour + random.Next(2, 14)) * 30));
            }).ToList();
            var at = (int minutes) => SchedulingSettings.FromLocal(date.ToDateTime(TimeOnly.MinValue).AddMinutes(minutes));
            var busy = Enumerable.Range(0, random.Next(0, 7)).Select(_ =>
            {
                var start = random.Next(6 * 60, 22 * 60);
                return (at(start), at(start + random.Next(10, 121)));
            }).ToList();

            var slots = SlotEngine.Slots(date, shifts, busy, occupy, step, DateTimeOffset.MinValue);

            slots.ShouldBe(slots.Distinct().OrderBy(s => s).ToList());
            foreach (var slot in slots)
            {
                var end = slot.AddMinutes(occupy);
                busy.ShouldNotContain(b => b.Item1 < end && slot < b.Item2, $"semente {seed}, rodada {run}");
                shifts.ShouldContain(
                    h => slot >= SchedulingSettings.FromLocal(date.ToDateTime(h.Start)) && end <= SchedulingSettings.FromLocal(date.ToDateTime(h.End))
                        && (slot - SchedulingSettings.FromLocal(date.ToDateTime(h.Start))).TotalMinutes % step == 0,
                    $"semente {seed}, rodada {run}");
            }

            // Completo: todo início alinhado que cabe e está livre foi oferecido.
            foreach (var h in shifts)
            {
                var shiftEnd = SchedulingSettings.FromLocal(date.ToDateTime(h.End));
                for (var start = SchedulingSettings.FromLocal(date.ToDateTime(h.Start)); start.AddMinutes(occupy) <= shiftEnd; start = start.AddMinutes(step))
                {
                    var free = !busy.Any(b => b.Item1 < start.AddMinutes(occupy) && start < b.Item2);
                    slots.Contains(start).ShouldBe(free, $"semente {seed}, rodada {run}, {start:O}");
                }
            }
        }
    }

    /// <summary>F9-QA-01: dias de troca do horário de verão histórico de São Paulo não deslocam a grade do expediente.</summary>
    [Theory]
    [InlineData(2018, 11, 4)]
    [InlineData(2019, 2, 17)]
    public void F9_QA_01_horario_de_verao_historico_nao_desloca_a_grade(int year, int month, int day)
    {
        var date = new DateOnly(year, month, day);
        var slots = SlotEngine.Slots(date, [new WorkingHours(date.DayOfWeek, new TimeOnly(9, 0), new TimeOnly(12, 0))], [], 30, 30, DateTimeOffset.MinValue);
        slots.Select(s => SchedulingSettings.ToLocal(s).ToString("HH:mm")).ShouldBe(["09:00", "09:30", "10:00", "10:30", "11:00", "11:30"]);
    }
}

[Collection(ApiCollection.Name)]
public sealed class SchedulingEndpointTests(ApiFixture fixture)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record World(Guid Tenant, string Host, HttpClient Admin, Guid Corte, Guid Barba, Guid Joao, DateOnly Day);

    private static async Task<JsonElement> Ok(HttpResponseMessage r)
    {
        var body = await r.Content.ReadAsStringAsync();
        r.IsSuccessStatusCode.ShouldBeTrue(body);
        return string.IsNullOrEmpty(body) ? default : JsonSerializer.Deserialize<JsonElement>(body, Json);
    }

    private HttpClient Public(string host)
    {
        var c = fixture.Factory.CreateClient();
        c.DefaultRequestHeaders.Host = host;
        return c;
    }

    private static DateTimeOffset At(DateOnly day, int h, int m) => SchedulingSettings.FromLocal(day.ToDateTime(new TimeOnly(h, m)));

    private async Task<World> WorldAsync(decimal deposit = 0m)
    {
        var tenant = Guid.CreateVersion7();
        var a = fixture.Factory.ClientFor(tenant, "*");
        var host = $"barbearia-{Guid.NewGuid():N}.mawi.test";
        (await a.PutAsJsonAsync("/api/v1/storefront", new { name = "Barbearia Teste", type = "Ecommerce", primaryDomain = host })).EnsureSuccessStatusCode();
        (await a.PostAsync("/api/v1/storefront/publish", null)).EnsureSuccessStatusCode();
        async Task<Guid> Service(string name, decimal price) =>
            await (await a.PostAsJsonAsync("/api/v1/catalog/items", new { name, type = "Service", unit = "UN", price, trackStock = false, channels = new[] { "scheduling" } })).Content.ReadFromJsonAsync<Guid>();
        var corte = await Service("Corte masculino", 50m);
        var barba = await Service("Barba", 30m);
        await Ok(await a.PutAsJsonAsync("/api/v1/scheduling/services", new { itemId = corte, durationMinutes = 30, bufferMinutes = 10, depositPercent = deposit, onlineBooking = true }));
        await Ok(await a.PutAsJsonAsync("/api/v1/scheduling/services", new { itemId = barba, durationMinutes = 20, bufferMinutes = 0, depositPercent = 0m, onlineBooking = true }));
        var hours = Enumerable.Range(0, 7).Select(d => new { day = d, start = "09:00", end = "18:00" }).ToArray();
        var joao = (await Ok(await a.PostAsJsonAsync("/api/v1/scheduling/professionals", new { name = "João Barbeiro", commissionPercent = 40m, hours, serviceIds = Array.Empty<Guid>() }))).GetProperty("id").GetGuid();
        var day = DateOnly.FromDateTime(SchedulingSettings.ToLocal(DateTimeOffset.UtcNow)).AddDays(3);
        return new World(tenant, host, a, corte, barba, joao, day);
    }

    private static object Booking(World w, int h, int m, string name = "Carlos Cliente", string phone = "11988887777") =>
        new { serviceItemId = w.Corte, professionalId = w.Joao, startAt = At(w.Day, h, m), customerName = name, customerPhone = phone, notes = (string?)null };

    [Fact]
    public async Task CA_SCH_02_dois_clientes_no_mesmo_horario_so_um_reserva()
    {
        var w = await WorldAsync();
        var pub = Public(w.Host);
        var tasks = Enumerable.Range(0, 2).Select(i => pub.PostAsJsonAsync("/api/v1/public/booking/appointments", Booking(w, 14, 0, $"Cliente {i}", $"1198888777{i}"))).ToArray();
        var responses = await Task.WhenAll(tasks);
        responses.Count(r => r.IsSuccessStatusCode).ShouldBe(1);
        var loser = responses.Single(r => !r.IsSuccessStatusCode);
        loser.StatusCode.ShouldBe(HttpStatusCode.Conflict, await loser.Content.ReadAsStringAsync());
        (await loser.Content.ReadAsStringAsync()).ShouldContain("scheduling.slot_taken");

        // O horário some (e o que cruza com o buffer também).
        var slots = await Ok(await pub.GetAsync($"/api/v1/public/booking/slots?serviceId={w.Corte}&professionalId={w.Joao}&date={w.Day:yyyy-MM-dd}"));
        var times = slots.EnumerateArray().Select(s => s.GetProperty("start").GetDateTimeOffset()).ToList();
        times.ShouldNotContain(At(w.Day, 14, 0));
        times.ShouldNotContain(At(w.Day, 13, 30));
        times.ShouldContain(At(w.Day, 14, 40));
    }

    [Fact]
    public async Task CA_SCH_03_reserva_com_sinal_nao_paga_expira_e_libera_o_horario()
    {
        var w = await WorldAsync(deposit: 50m);
        var pub = Public(w.Host);
        var booked = await Ok(await pub.PostAsJsonAsync("/api/v1/public/booking/appointments", Booking(w, 10, 0)));
        booked.GetProperty("status").GetString().ShouldBe("Pending");
        booked.GetProperty("deposit").GetDecimal().ShouldBe(25m);
        (await Ok(await pub.GetAsync($"/api/v1/public/booking/slots?serviceId={w.Corte}&date={w.Day:yyyy-MM-dd}"))).EnumerateArray()
            .Select(s => s.GetProperty("start").GetDateTimeOffset()).ShouldNotContain(At(w.Day, 10, 0));

        // 15 minutos depois (o prazo é antecipado direto no banco).
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(w.Tenant);
            var db = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
            await db.Database.ExecuteSqlRawAsync("UPDATE scheduling.appointments SET expires_at = now() - interval '1 minute'");
        }

        (await Ok(await pub.GetAsync($"/api/v1/public/booking/slots?serviceId={w.Corte}&date={w.Day:yyyy-MM-dd}"))).EnumerateArray()
            .Select(s => s.GetProperty("start").GetDateTimeOffset()).ShouldContain(At(w.Day, 10, 0));
        (await Ok(await pub.GetAsync($"/api/v1/public/booking/appointments/{booked.GetProperty("token").GetString()}"))).GetProperty("status").GetString().ShouldBe("Expired");
        await Ok(await pub.PostAsJsonAsync("/api/v1/public/booking/appointments", Booking(w, 10, 0, "Outro Cliente", "11977776666")));
    }

    [Fact]
    public async Task CA_SCH_04_pacote_de_10_com_3_usadas_consome_1_sem_cobranca()
    {
        var w = await WorldAsync();
        await Ok(await w.Admin.PostAsJsonAsync("/api/v1/scheduling/packages", new { customerName = "Carlos Cliente", customerPhone = "(11) 98888-7777", serviceItemId = w.Corte, name = "10 cortes", total = 10, used = 3, expiresOn = (string?)null }));
        var appt = await Ok(await w.Admin.PostAsJsonAsync("/api/v1/scheduling/appointments", Booking(w, 11, 0)));
        var done = await Ok(await w.Admin.PostAsJsonAsync($"/api/v1/scheduling/appointments/{appt.GetProperty("id").GetGuid()}/complete", new { usePackage = true }));
        done.GetProperty("status").GetString().ShouldBe("Completed");
        done.GetProperty("orderId").ValueKind.ShouldBe(JsonValueKind.Null);
        (await Ok(await w.Admin.GetAsync("/api/v1/scheduling/packages?phone=11988887777")))[0].GetProperty("remaining").GetInt32().ShouldBe(6);
    }

    [Fact]
    public async Task CA_SCH_05_cliente_confirma_pelo_link_e_a_agenda_mostra_confirmado()
    {
        var w = await WorldAsync();
        var pub = Public(w.Host);
        var booked = await Ok(await pub.PostAsJsonAsync("/api/v1/public/booking/appointments", Booking(w, 15, 0)));
        var token = booked.GetProperty("token").GetString();
        (await Ok(await pub.PostAsync($"/api/v1/public/booking/appointments/{token}/confirm", null))).GetProperty("status").GetString().ShouldBe("Confirmed");
        var calendar = await Ok(await w.Admin.GetAsync($"/api/v1/scheduling/calendar?from={At(w.Day, 0, 0):O}&to={At(w.Day, 23, 0):O}".Replace("+", "%2B", StringComparison.Ordinal)));
        calendar.EnumerateArray().ShouldHaveSingleItem().GetProperty("status").GetString().ShouldBe("Confirmed");

        // Cancelar pelo link dentro do prazo libera o horário.
        (await Ok(await pub.PostAsync($"/api/v1/public/booking/appointments/{token}/cancel", null))).GetProperty("status").GetString().ShouldBe("Canceled");
    }

    [Fact]
    public async Task RN_SCH_06_duracao_e_preco_pela_variacao_do_servico_porte_do_pet()
    {
        var w = await WorldAsync();
        var item = await (await w.Admin.PostAsJsonAsync("/api/v1/catalog/items", new { name = "Banho pet", type = "Service", unit = "UN", price = 50m, trackStock = false, channels = new[] { "scheduling" } })).Content.ReadFromJsonAsync<Guid>();
        var grid = await w.Admin.PostAsJsonAsync($"/api/v1/catalog/items/{item}/grid", new { attributes = new[] { new { attribute = "Porte", values = new[] { "Pequeno", "Grande" } } } });
        grid.EnsureSuccessStatusCode();
        var variants = (await grid.Content.ReadFromJsonAsync<List<JsonElement>>(Json))!;
        Guid Variant(string label) => variants.Single(v => v.GetProperty("label").GetString()!.Contains(label, StringComparison.Ordinal)).GetProperty("id").GetGuid();
        var small = Variant("Pequeno");
        var large = Variant("Grande");
        await Ok(await w.Admin.PutAsJsonAsync($"/api/v1/catalog/items/{item}/variants/{small}", new { sku = (string?)null, barcode = (string?)null, price = 50m, isActive = true }));
        await Ok(await w.Admin.PutAsJsonAsync($"/api/v1/catalog/items/{item}/variants/{large}", new { sku = (string?)null, barcode = (string?)null, price = 90m, isActive = true }));
        await Ok(await w.Admin.PutAsJsonAsync("/api/v1/scheduling/services", new { itemId = item, durationMinutes = 40, bufferMinutes = 0, depositPercent = 0m, onlineBooking = true, variantDurations = new[] { new { variantId = small, minutes = 30 }, new { variantId = large, minutes = 90 } } }));

        var listed = (await Ok(await w.Admin.GetAsync("/api/v1/scheduling/services"))).EnumerateArray().Single(s => s.GetProperty("itemId").GetGuid() == item);
        listed.GetProperty("variants").EnumerateArray().Select(v => (v.GetProperty("price").GetDecimal(), v.GetProperty("durationMinutes").GetInt32())).OrderBy(x => x.Item1).ShouldBe([(50m, 30), (90m, 90)]);
        (await Ok(await Public(w.Host).GetAsync("/api/v1/public/booking/services"))).EnumerateArray().Single(s => s.GetProperty("itemId").GetGuid() == item).GetProperty("variants").GetArrayLength().ShouldBe(2);

        // Cão grande às 10h: 90 min e R$ 90.
        var booked = await Ok(await w.Admin.PostAsJsonAsync("/api/v1/scheduling/appointments", new { serviceItemId = item, variantId = large, professionalId = w.Joao, startAt = At(w.Day, 10, 0), customerName = "Tutor do Thor", customerPhone = "11977778888" }));
        booked.GetProperty("endAt").GetDateTimeOffset().ShouldBe(At(w.Day, 11, 30));
        booked.GetProperty("price").GetDecimal().ShouldBe(90m);
        booked.GetProperty("variantId").GetGuid().ShouldBe(large);

        // Antes das 10h: cabe um pequeno às 9h30 (30 min), mas não um grande às 9h (90 min).
        List<DateTimeOffset> Slots(JsonElement e) => e.EnumerateArray().Select(x => x.GetProperty("start").GetDateTimeOffset()).ToList();
        var smallSlots = Slots(await Ok(await w.Admin.GetAsync($"/api/v1/scheduling/slots?serviceItemId={item}&variantId={small}&professionalId={w.Joao}&date={w.Day:yyyy-MM-dd}")));
        smallSlots.ShouldContain(At(w.Day, 9, 30));
        smallSlots.ShouldNotContain(At(w.Day, 9, 40));
        smallSlots.ShouldContain(At(w.Day, 11, 30));
        Slots(await Ok(await w.Admin.GetAsync($"/api/v1/scheduling/slots?serviceItemId={item}&variantId={large}&professionalId={w.Joao}&date={w.Day:yyyy-MM-dd}"))).ShouldNotContain(At(w.Day, 9, 0));

        // Variação que não existe: não reserva.
        (await w.Admin.PostAsJsonAsync("/api/v1/scheduling/appointments", new { serviceItemId = item, variantId = Guid.NewGuid(), professionalId = w.Joao, startAt = At(w.Day, 14, 0), customerName = "X", customerPhone = "11977778889" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // Concluir vende a variação certa.
        var done = await Ok(await w.Admin.PostAsJsonAsync($"/api/v1/scheduling/appointments/{booked.GetProperty("id").GetGuid()}/complete", new { usePackage = false, payments = new[] { new { method = "Pix", amount = 90m } } }));
        (await Ok(await w.Admin.GetAsync($"/api/v1/sales/orders/{done.GetProperty("orderId").GetGuid()}"))).GetProperty("total").GetDecimal().ShouldBe(90m);
    }

    [Fact]
    public async Task F9_FE_04_cliente_remarca_pelo_link_so_para_horario_livre_e_dentro_do_prazo()
    {
        var w = await WorldAsync();
        var pub = Public(w.Host);
        var token = (await Ok(await pub.PostAsJsonAsync("/api/v1/public/booking/appointments", Booking(w, 10, 0, "Ana Remarca", "11933330000")))).GetProperty("token").GetString();
        await Ok(await w.Admin.PostAsJsonAsync("/api/v1/scheduling/appointments", Booking(w, 14, 0, "Outro", "11933330001")));

        // Horário ocupado (14h) ou fora do expediente: recusado; 11h livre: remarcado, mesmo link.
        (await pub.PostAsJsonAsync($"/api/v1/public/booking/appointments/{token}/reschedule", new { startAt = At(w.Day, 14, 0) })).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await pub.PostAsJsonAsync($"/api/v1/public/booking/appointments/{token}/reschedule", new { startAt = At(w.Day, 20, 0) })).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var moved = await Ok(await pub.PostAsJsonAsync($"/api/v1/public/booking/appointments/{token}/reschedule", new { startAt = At(w.Day, 11, 0) }));
        moved.GetProperty("startAt").GetDateTimeOffset().ShouldBe(At(w.Day, 11, 0));
        moved.GetProperty("status").GetString().ShouldBe("Scheduled");

        // O horário antigo volta a aparecer.
        (await Ok(await pub.GetAsync($"/api/v1/public/booking/slots?serviceId={w.Corte}&professionalId={w.Joao}&date={w.Day:yyyy-MM-dd}"))).EnumerateArray()
            .Select(s => s.GetProperty("start").GetDateTimeOffset()).ShouldContain(At(w.Day, 10, 0));

        // Fora do prazo da política (remarcar/cancelar pelo link até 168 h antes; a reserva é daqui a 3 dias): recusado.
        await Ok(await w.Admin.PutAsJsonAsync("/api/v1/scheduling/settings", new { slotStepMinutes = 10, minAdvanceMinutes = 60, maxDays = 30, pendingMinutes = 15, cancelHours = 168, noShowLimit = 2 }));
        (await pub.PostAsJsonAsync($"/api/v1/public/booking/appointments/{token}/reschedule", new { startAt = At(w.Day, 12, 0) })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task CA_SCH_06_comissao_de_40_porcento_em_corte_de_50_concluido_e_pago_gera_20()
    {
        var w = await WorldAsync();
        var appt = await Ok(await w.Admin.PostAsJsonAsync("/api/v1/scheduling/appointments", Booking(w, 16, 0)));
        var id = appt.GetProperty("id").GetGuid();
        await Ok(await w.Admin.PostAsJsonAsync($"/api/v1/scheduling/appointments/{id}/status", new { action = "check-in" }));

        // Pagamento que não fecha o valor é recusado.
        (await w.Admin.PostAsJsonAsync($"/api/v1/scheduling/appointments/{id}/complete", new { usePackage = false, payments = new[] { new { method = "Pix", amount = 40m } } })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var done = await Ok(await w.Admin.PostAsJsonAsync($"/api/v1/scheduling/appointments/{id}/complete", new { usePackage = false, payments = new[] { new { method = "Pix", amount = 50m } } }));
        var order = await Ok(await w.Admin.GetAsync($"/api/v1/sales/orders/{done.GetProperty("orderId").GetGuid()}"));
        order.GetProperty("channel").GetString().ShouldBe("Appointment");
        order.GetProperty("total").GetDecimal().ShouldBe(50m);

        var statement = await Ok(await w.Admin.GetAsync($"/api/v1/scheduling/commissions?professionalId={w.Joao}&from={w.Day.AddDays(-5):yyyy-MM-dd}&to={w.Day.AddDays(5):yyyy-MM-dd}"));
        statement.GetProperty("total").GetDecimal().ShouldBe(20m);
    }

    /// <summary>F9-QA-02 (carga): 100 reservas simultâneas no mesmo dia e profissional, em horários que se cruzam — nenhuma sobreposição.</summary>
    [Fact]
    public async Task F9_QA_02_cem_reservas_simultaneas_no_mesmo_dia_sem_sobreposicao()
    {
        var w = await WorldAsync();
        var pub = Public(w.Host);
        var random = new Random(100);
        var responses = await Task.WhenAll(Enumerable.Range(0, 100).Select(i =>
        {
            var minutes = 9 * 60 + (random.Next(0, 48) * 10);
            return pub.PostAsJsonAsync("/api/v1/public/booking/appointments", new
            {
                serviceItemId = w.Corte,
                professionalId = w.Joao,
                startAt = At(w.Day, minutes / 60, minutes % 60),
                customerName = $"Cliente {i}",
                customerPhone = $"1197{i:0000000}",
            });
        }));

        var codes = string.Join(", ", responses.GroupBy(r => (int)r.StatusCode).Select(g => $"{g.Key}×{g.Count()}"));
        responses.ShouldAllBe(r => r.StatusCode == HttpStatusCode.OK || r.StatusCode == HttpStatusCode.Conflict, codes);
        responses.Count(r => r.IsSuccessStatusCode).ShouldBeGreaterThan(0);

        var range = $"from={At(w.Day, 0, 0):O}&to={At(w.Day, 23, 0):O}".Replace("+", "%2B", StringComparison.Ordinal);
        var booked = (await Ok(await w.Admin.GetAsync($"/api/v1/scheduling/calendar?{range}"))).EnumerateArray()
            .Where(a => a.GetProperty("status").GetString() is "Scheduled" or "Pending")
            .Select(a => (Start: a.GetProperty("startAt").GetDateTimeOffset(), End: a.GetProperty("blockedUntil").GetDateTimeOffset()))
            .OrderBy(a => a.Start).ToList();
        booked.Count.ShouldBe(responses.Count(r => r.IsSuccessStatusCode));
        for (var i = 1; i < booked.Count; i++)
        {
            booked[i].Start.ShouldBeGreaterThanOrEqualTo(booked[i - 1].End);
        }
    }

    [Fact]
    public async Task CA_SCH_05_lembrete_por_whatsapp_leva_o_link_da_reserva_e_sai_uma_vez()
    {
        var w = await WorldAsync();
        var pub = Public(w.Host);
        var token = (await Ok(await pub.PostAsJsonAsync("/api/v1/public/booking/appointments", Booking(w, 15, 0, "Rita Lembrete", "11955550001")))).GetProperty("token").GetString();
        var canceled = await Ok(await w.Admin.PostAsJsonAsync("/api/v1/scheduling/appointments", Booking(w, 16, 0, "Cancelado", "11955550002")));
        await Ok(await w.Admin.PostAsJsonAsync($"/api/v1/scheduling/appointments/{canceled.GetProperty("id").GetGuid()}/status", new { action = "cancel", reason = "teste" }));

        var first = await Ok(await w.Admin.PostAsJsonAsync("/api/v1/scheduling/reminders", new { date = w.Day }));
        first.GetProperty("sent").GetInt32().ShouldBe(1);
        (await Ok(await w.Admin.PostAsJsonAsync("/api/v1/scheduling/reminders", new { date = w.Day }))).GetProperty("sent").GetInt32().ShouldBe(0);

        var messages = (await Ok(await w.Admin.GetAsync("/api/v1/notifications/messages?take=50"))).EnumerateArray()
            .Where(m => m.GetProperty("referenceType").GetString() == "appointment_reminder").ToList();
        var reminder = messages.ShouldHaveSingleItem();
        reminder.GetProperty("channel").GetString().ShouldBe("WhatsApp");
        reminder.GetProperty("recipient").GetString().ShouldBe("+5511955550001");
        reminder.GetProperty("body").GetString()!.ShouldContain($"https://{w.Host}/reserva/{token}");
        reminder.GetProperty("body").GetString()!.ShouldContain("15:00");

        // O cliente confirma pelo link do lembrete (CA-SCH-05).
        (await Ok(await pub.PostAsync($"/api/v1/public/booking/appointments/{token}/confirm", null))).GetProperty("status").GetString().ShouldBe("Confirmed");
    }

    [Fact]
    public async Task CA_SCH_06_regra_por_servico_e_fechamento_do_periodo_vira_conta_a_pagar()
    {
        var w = await WorldAsync();
        var hours = Enumerable.Range(0, 7).Select(d => new { day = d, start = "09:00", end = "18:00" }).ToArray();
        // João: 40% em geral, 50% na barba (F9-BE-08).
        var joao = await Ok(await w.Admin.PutAsJsonAsync($"/api/v1/scheduling/professionals/{w.Joao}", new { name = "João Barbeiro", commissionPercent = 40m, hours, serviceIds = Array.Empty<Guid>(), serviceCommissions = new[] { new { serviceItemId = w.Barba, percent = 50m } } }));
        joao.GetProperty("serviceCommissions")[0].GetProperty("percent").GetDecimal().ShouldBe(50m);
        (await w.Admin.PutAsJsonAsync($"/api/v1/scheduling/professionals/{w.Joao}", new { name = "João Barbeiro", commissionPercent = 40m, hours, serviceCommissions = new[] { new { serviceItemId = w.Barba, percent = 150m } } })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        async Task Done(Guid service, int hour, decimal price)
        {
            var appt = await Ok(await w.Admin.PostAsJsonAsync("/api/v1/scheduling/appointments", new { serviceItemId = service, professionalId = w.Joao, startAt = At(w.Day, hour, 0), customerName = $"Cliente {hour}h", customerPhone = $"119888877{hour:00}" }));
            await Ok(await w.Admin.PostAsJsonAsync($"/api/v1/scheduling/appointments/{appt.GetProperty("id").GetGuid()}/complete", new { usePackage = false, payments = new[] { new { method = "Pix", amount = price } } }));
        }

        await Done(w.Corte, 10, 50m);
        await Done(w.Barba, 12, 30m);
        var period = $"professionalId={w.Joao}&from={w.Day.AddDays(-5):yyyy-MM-dd}&to={w.Day.AddDays(5):yyyy-MM-dd}";
        var statement = await Ok(await w.Admin.GetAsync($"/api/v1/scheduling/commissions?{period}"));
        statement.GetProperty("entries").EnumerateArray().Select(e => e.GetProperty("amount").GetDecimal()).OrderBy(x => x).ShouldBe([15m, 20m]);
        statement.GetProperty("total").GetDecimal().ShouldBe(35m);

        // Fechamento: 35 a pagar; nada fica em aberto para um segundo fechamento.
        var close = new { professionalId = w.Joao, from = w.Day.AddDays(-5), to = w.Day.AddDays(5), dueDate = w.Day.AddDays(10) };
        var closing = await Ok(await w.Admin.PostAsJsonAsync("/api/v1/scheduling/commissions/close", close));
        closing.GetProperty("total").GetDecimal().ShouldBe(35m);
        closing.GetProperty("entryCount").GetInt32().ShouldBe(2);
        (await w.Admin.PostAsJsonAsync("/api/v1/scheduling/commissions/close", close)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Ok(await w.Admin.GetAsync($"/api/v1/scheduling/commissions?{period}"))).GetProperty("entries").EnumerateArray().ShouldAllBe(e => e.GetProperty("closingId").ValueKind == JsonValueKind.String);
        (await Ok(await w.Admin.GetAsync($"/api/v1/scheduling/commissions/closings?professionalId={w.Joao}"))).EnumerateArray().ShouldHaveSingleItem();

        // O Financeiro recebe o fechamento (outbox) e cria a conta a pagar (idempotente pelo id do fechamento).
        var scopes = fixture.Factory.Services.GetRequiredService<IServiceScopeFactory>();
        for (var i = 0; i < 40 && await OutboxProcessor<SchedulingDbContext>.ProcessBatchAsync(scopes, NullLogger.Instance, CancellationToken.None) > 0; i++)
        {
        }

        var payables = (await Ok(await w.Admin.GetAsync("/api/v1/finance/payables?q=Comiss"))).GetProperty("items").EnumerateArray().ToList();
        var payable = payables.ShouldHaveSingleItem();
        payable.GetProperty("amount").GetDecimal().ShouldBe(35m);
        payable.GetProperty("supplierName").GetString().ShouldBe("João Barbeiro");
        payable.GetProperty("dueDate").GetString().ShouldBe($"{w.Day.AddDays(10):yyyy-MM-dd}");
    }

    [Fact]
    public async Task RN_SCH_01_encaixe_so_com_permissao()
    {
        var w = await WorldAsync();
        await Ok(await w.Admin.PostAsJsonAsync("/api/v1/scheduling/appointments", Booking(w, 9, 0)));
        var reception = fixture.Factory.ClientFor(w.Tenant, "scheduling.appointments.read", "scheduling.appointments.write");
        var overlap = new { serviceItemId = w.Barba, professionalId = w.Joao, startAt = At(w.Day, 9, 10), customerName = "Encaixe", customerPhone = "11955554444", overbook = true };
        (await reception.PostAsJsonAsync("/api/v1/scheduling/appointments", overlap)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await reception.PostAsJsonAsync("/api/v1/scheduling/appointments", new { serviceItemId = w.Barba, professionalId = w.Joao, startAt = At(w.Day, 9, 10), customerName = "Sem encaixe", customerPhone = "11955554444" })).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await Ok(await w.Admin.PostAsJsonAsync("/api/v1/scheduling/appointments", overlap))).GetProperty("overbooked").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task F9_BE_06_recorrente_semanal_cria_os_que_cabem_e_devolve_o_que_bateu()
    {
        var w = await WorldAsync();
        var third = w.Day.AddDays(14);
        await Ok(await w.Admin.PostAsJsonAsync("/api/v1/scheduling/appointments", new { serviceItemId = w.Corte, professionalId = w.Joao, startAt = At(third, 11, 0), customerName = "Já marcado", customerPhone = "11911112222" }));

        var request = new { serviceItemId = w.Corte, professionalId = w.Joao, startAt = At(w.Day, 11, 0), intervalDays = 7, count = 4, customerName = "Paciente Fixo", customerPhone = "11933334444", notes = (string?)null };
        var result = await Ok(await w.Admin.PostAsJsonAsync("/api/v1/scheduling/appointments/recurring", request));
        result.GetProperty("created").EnumerateArray().Select(a => a.GetProperty("startAt").GetDateTimeOffset())
            .ShouldBe([At(w.Day, 11, 0), At(w.Day.AddDays(7), 11, 0), At(w.Day.AddDays(21), 11, 0)]);
        result.GetProperty("skipped").EnumerateArray().Select(s => s.GetDateTimeOffset()).ShouldBe([At(third, 11, 0)]);

        (await w.Admin.PostAsJsonAsync("/api/v1/scheduling/appointments/recurring", request with { count = 1 })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task F9_FE_07_app_do_profissional_ve_e_mexe_so_nos_proprios_atendimentos()
    {
        var w = await WorldAsync();
        var hours = Enumerable.Range(0, 7).Select(d => new { day = d, start = "09:00", end = "18:00" }).ToArray();
        var joaoUser = Guid.CreateVersion7();
        await Ok(await w.Admin.PutAsJsonAsync($"/api/v1/scheduling/professionals/{w.Joao}", new { name = "João Barbeiro", userId = joaoUser, commissionPercent = 40m, hours, serviceIds = Array.Empty<Guid>() }));
        var maria = (await Ok(await w.Admin.PostAsJsonAsync("/api/v1/scheduling/professionals", new { name = "Maria", commissionPercent = 30m, hours, serviceIds = Array.Empty<Guid>() }))).GetProperty("id").GetGuid();
        var mine = (await Ok(await w.Admin.PostAsJsonAsync("/api/v1/scheduling/appointments", Booking(w, 10, 0)))).GetProperty("id").GetGuid();
        var hers = (await Ok(await w.Admin.PostAsJsonAsync("/api/v1/scheduling/appointments", new { serviceItemId = w.Corte, professionalId = maria, startAt = At(w.Day, 11, 0), customerName = "Cliente da Maria", customerPhone = "11966667777" }))).GetProperty("id").GetGuid();

        var pro = fixture.Factory.CreateClient();
        pro.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", ApiFactory.CreateToken(w.Tenant, joaoUser, ["scheduling.own.read", "scheduling.own.records"]));

        (await Ok(await pro.GetAsync("/api/v1/scheduling/me"))).GetProperty("name").GetString().ShouldBe("João Barbeiro");
        var range = $"from={At(w.Day, 0, 0):O}&to={At(w.Day, 23, 0):O}".Replace("+", "%2B", StringComparison.Ordinal);
        (await Ok(await pro.GetAsync($"/api/v1/scheduling/me/calendar?{range}"))).EnumerateArray().ShouldHaveSingleItem().GetProperty("id").GetGuid().ShouldBe(mine);

        // Atendimento da Maria: não existe para ele.
        (await pro.PostAsJsonAsync($"/api/v1/scheduling/me/appointments/{hers}/status", new { action = "check-in" })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await pro.GetAsync($"/api/v1/scheduling/me/appointments/{hers}/forms")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await pro.PostAsJsonAsync($"/api/v1/scheduling/me/appointments/{hers}/records", new { notes = "Invasão" })).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // No próprio: chegada e início, evolução; cancelar fica com a recepção.
        (await pro.PostAsJsonAsync($"/api/v1/scheduling/me/appointments/{mine}/status", new { action = "cancel" })).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await Ok(await pro.PostAsJsonAsync($"/api/v1/scheduling/me/appointments/{mine}/status", new { action = "check-in" }))).GetProperty("status").GetString().ShouldBe("CheckedIn");
        await Ok(await pro.PostAsJsonAsync($"/api/v1/scheduling/me/appointments/{mine}/records", new { notes = "Corte degradê, cliente pediu manter o topete." }));
        (await Ok(await pro.GetAsync($"/api/v1/scheduling/me/appointments/{mine}/records"))).EnumerateArray().ShouldHaveSingleItem();
        (await Ok(await pro.GetAsync($"/api/v1/scheduling/me/commissions?from={w.Day.AddDays(-5):yyyy-MM-dd}&to={w.Day.AddDays(5):yyyy-MM-dd}"))).GetProperty("total").GetDecimal().ShouldBe(0m);

        // Sem as rotas da recepção; usuário sem cadastro de profissional não tem "minha agenda".
        (await pro.GetAsync($"/api/v1/scheduling/calendar?{range}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await pro.GetAsync($"/api/v1/scheduling/appointments/{hers}/records")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await fixture.Factory.ClientFor(w.Tenant, "scheduling.own.read").GetAsync("/api/v1/scheduling/me")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private static object Anamnese(World w) => new
    {
        name = "Anamnese facial",
        sensitive = true,
        consentText = "Autorizo o uso destes dados de saúde só para o meu atendimento.",
        serviceItemIds = new[] { w.Corte },
        questions = new object[]
        {
            new { id = "alergias", label = "Alergias", type = "text", required = true },
            new { id = "gestante", label = "Está gestante?", type = "yesno", required = true },
            new { id = "pele", label = "Tipo de pele", type = "choice", options = new[] { "Oleosa", "Seca", "Mista" }, required = false },
            new { id = "dor", label = "Sensibilidade (0 a 10)", type = "scale", required = false },
            new { id = "assinatura", label = "Assinatura", type = "signature", required = true },
        },
    };

    [Fact]
    public async Task F9_BE_10_anamnese_pelo_link_fica_cifrada_no_banco_e_so_quem_tem_permissao_le_com_auditoria()
    {
        var w = await WorldAsync();
        var form = await Ok(await w.Admin.PostAsJsonAsync("/api/v1/scheduling/forms", Anamnese(w)));
        var templateId = form.GetProperty("id").GetGuid();
        (await w.Admin.PostAsJsonAsync("/api/v1/scheduling/forms", new { name = "Sem consentimento", sensitive = true, questions = new[] { new { id = "x", label = "X", type = "text", required = true } } })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var pub = Public(w.Host);
        var booked = await Ok(await pub.PostAsJsonAsync("/api/v1/public/booking/appointments", Booking(w, 15, 0, "Marina Saúde", "11955551234")));
        var token = booked.GetProperty("token").GetString();
        var forms = (await Ok(await pub.GetAsync($"/api/v1/public/booking/appointments/{token}/forms"))).EnumerateArray().ShouldHaveSingleItem();
        forms.GetProperty("answered").GetBoolean().ShouldBeFalse();

        var answers = new Dictionary<string, string> { ["alergias"] = "Dipirona e látex", ["gestante"] = "no", ["pele"] = "Mista", ["dor"] = "7", ["assinatura"] = "Marina Saúde" };
        var url = $"/api/v1/public/booking/appointments/{token}/forms/{templateId}";
        (await pub.PostAsJsonAsync(url, new { answers, consentAccepted = false })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await pub.PostAsJsonAsync(url, new { answers = new Dictionary<string, string>(answers) { ["gestante"] = "talvez" }, consentAccepted = true })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await pub.PostAsJsonAsync(url, new { answers = new Dictionary<string, string>(answers) { ["dor"] = "11" }, consentAccepted = true })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await pub.PostAsJsonAsync(url, new { answers, consentAccepted = true })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // O link público nunca devolve as respostas.
        var after = await pub.GetAsync($"/api/v1/public/booking/appointments/{token}/forms");
        var afterBody = await after.Content.ReadAsStringAsync();
        afterBody.ShouldNotContain("Dipirona");
        JsonSerializer.Deserialize<JsonElement>(afterBody)[0].GetProperty("answered").GetBoolean().ShouldBeTrue();

        // No banco só existe o texto cifrado.
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(w.Tenant);
            var db = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
            var stored = await db.FormResponses.AsNoTracking().SingleAsync();
            stored.AnswersProtected.ShouldStartWith("v1.");
            stored.AnswersProtected.ShouldNotContain("Dipirona");
            stored.ConsentAt.ShouldNotBeNull();
        }

        // Atendente (sem scheduling.records.read) não lê; o dono lê decifrado e a leitura fica na auditoria.
        var appointmentId = (await Ok(await w.Admin.GetAsync($"/api/v1/scheduling/calendar?from={At(w.Day, 0, 0):O}&to={At(w.Day, 23, 0):O}".Replace("+", "%2B", StringComparison.Ordinal)))).EnumerateArray().Single().GetProperty("id").GetGuid();
        var reception = fixture.Factory.ClientFor(w.Tenant, "scheduling.appointments.read", "scheduling.appointments.write");
        (await reception.GetAsync($"/api/v1/scheduling/appointments/{appointmentId}/forms")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await reception.GetAsync("/api/v1/scheduling/records?phone=11955551234")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var read = await Ok(await w.Admin.GetAsync($"/api/v1/scheduling/appointments/{appointmentId}/forms"));
        read.GetProperty("pending").GetArrayLength().ShouldBe(0);
        var response = read.GetProperty("responses").EnumerateArray().ShouldHaveSingleItem();
        response.GetProperty("answers").GetProperty("alergias").GetString().ShouldBe("Dipirona e látex");
        response.GetProperty("answers").GetProperty("dor").GetString().ShouldBe("7");
        response.GetProperty("source").GetString().ShouldBe("online");

        var audit = await Ok(await w.Admin.GetAsync("/api/v1/audit/entries?action=scheduling.records.view"));
        audit.GetProperty("items").EnumerateArray().ShouldContain(e => e.GetProperty("summary").GetString()!.Contains("Marina Saúde"));
    }

    [Fact]
    public async Task F9_BE_10_evolucao_do_atendimento_cifrada_e_historico_do_cliente()
    {
        var w = await WorldAsync();
        var appt = await Ok(await w.Admin.PostAsJsonAsync("/api/v1/scheduling/appointments", Booking(w, 9, 0, "Paulo Evolução", "11944445555")));
        var id = appt.GetProperty("id").GetGuid();
        (await w.Admin.PostAsJsonAsync($"/api/v1/scheduling/appointments/{id}/records", new { notes = "  " })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var record = await Ok(await w.Admin.PostAsJsonAsync($"/api/v1/scheduling/appointments/{id}/records", new { notes = "Pele sensível na região T; aplicar protocolo calmante na próxima sessão." }));
        record.GetProperty("notes").GetString()!.ShouldStartWith("Pele sensível");

        var form = await Ok(await w.Admin.PostAsJsonAsync("/api/v1/scheduling/forms", Anamnese(w)));
        (await w.Admin.PostAsJsonAsync($"/api/v1/scheduling/appointments/{id}/forms/{form.GetProperty("id").GetGuid()}", new
        {
            answers = new Dictionary<string, string> { ["alergias"] = "Nenhuma", ["gestante"] = "no", ["assinatura"] = "Paulo Evolução" },
            consentAccepted = true,
        })).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var history = await Ok(await w.Admin.GetAsync("/api/v1/scheduling/records?phone=(11) 94444-5555"));
        history.GetProperty("records").EnumerateArray().ShouldHaveSingleItem().GetProperty("notes").GetString()!.ShouldContain("protocolo calmante");
        history.GetProperty("responses").EnumerateArray().ShouldHaveSingleItem().GetProperty("source").GetString().ShouldBe("panel");

        using var scope = fixture.Factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContextSetter>().SetTenant(w.Tenant);
        var db = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
        (await db.ServiceRecords.AsNoTracking().SingleAsync()).NotesProtected.ShouldNotContain("calmante");
    }

    [Fact]
    public async Task F9_BE_10_fotos_antes_e_depois_na_evolucao_sao_privadas()
    {
        var w = await WorldAsync();
        var id = (await Ok(await w.Admin.PostAsJsonAsync("/api/v1/scheduling/appointments", Booking(w, 9, 0, "Lia Fotos", "11944446666")))).GetProperty("id").GetGuid();
        var photo = (await Ok(await FilesEndpointTests.UploadAsync(w.Admin, FilesEndpointTests.Png(800, 600), "antes.png", "image/png", "clinical_photo"))).GetProperty("id").GetGuid();
        var catalogImage = (await Ok(await FilesEndpointTests.UploadAsync(w.Admin, FilesEndpointTests.Png(400, 400), "produto.png", "image/png"))).GetProperty("id").GetGuid();

        // Só foto clínica entra na evolução; foto com texto vazio é aceita (registro só de imagem).
        (await w.Admin.PostAsJsonAsync($"/api/v1/scheduling/appointments/{id}/records", new { notes = "x", photoFileIds = new[] { catalogImage } })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var record = await Ok(await w.Admin.PostAsJsonAsync($"/api/v1/scheduling/appointments/{id}/records", new { notes = (string?)null, photoFileIds = new[] { photo } }));
        var listed = record.GetProperty("photos").EnumerateArray().ShouldHaveSingleItem();
        listed.GetProperty("fileId").GetGuid().ShouldBe(photo);
        listed.GetProperty("url").GetString().ShouldNotBeNullOrEmpty();

        // A recepção, mesmo com leitura de arquivos, não abre nem apaga a foto clínica; o dono abre.
        var reception = fixture.Factory.ClientFor(w.Tenant, "scheduling.appointments.read", "files.files.read", "files.files.write");
        (await reception.GetAsync($"/api/v1/files/{photo}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await reception.DeleteAsync($"/api/v1/files/{photo}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await w.Admin.GetAsync($"/api/v1/files/{photo}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await Ok(await w.Admin.GetAsync($"/api/v1/scheduling/appointments/{id}/records"))).EnumerateArray().ShouldHaveSingleItem().GetProperty("photos").GetArrayLength().ShouldBe(1);
    }

    private async Task<(Guid Session, Guid Item)> ClassAsync(World w, int capacity, int hour = 7, int repeatWeeks = 1)
    {
        var item = await (await w.Admin.PostAsJsonAsync("/api/v1/catalog/items", new { name = "Pilates em grupo", type = "Service", unit = "UN", price = 60m, trackStock = false, channels = new[] { "scheduling" } })).Content.ReadFromJsonAsync<Guid>();
        var created = await Ok(await w.Admin.PostAsJsonAsync("/api/v1/scheduling/classes", new { serviceItemId = item, professionalId = w.Joao, startAt = At(w.Day, hour, 0), durationMinutes = 60, capacity, repeatWeeks }));
        return (created.GetProperty("created")[0].GetProperty("id").GetGuid(), item);
    }

    private async Task<JsonElement> ClassOf(World w, Guid session) =>
        (await Ok(await w.Admin.GetAsync($"/api/v1/scheduling/classes?from={At(w.Day, 0, 0):O}&to={At(w.Day, 23, 0):O}".Replace("+", "%2B", StringComparison.Ordinal)))).EnumerateArray().Single(c => c.GetProperty("id").GetGuid() == session);

    [Fact]
    public async Task F9_BE_11_turma_lotada_manda_para_lista_de_espera_e_cancelamento_promove_o_primeiro()
    {
        var w = await WorldAsync();
        var (session, _) = await ClassAsync(w, capacity: 2);
        var statuses = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            statuses.Add((await Ok(await w.Admin.PostAsJsonAsync($"/api/v1/scheduling/classes/{session}/bookings", new { customerName = $"Aluno {i}", customerPhone = $"1190000000{i}" }))).GetProperty("status").GetString()!);
        }

        statuses.ShouldBe(["Booked", "Booked", "Waitlisted"]);
        var lesson = await ClassOf(w, session);
        lesson.GetProperty("booked").GetInt32().ShouldBe(2);
        lesson.GetProperty("waitlisted").GetInt32().ShouldBe(1);

        // O mesmo celular não pega duas vagas.
        (await w.Admin.PostAsJsonAsync($"/api/v1/scheduling/classes/{session}/bookings", new { customerName = "Aluno 0 de novo", customerPhone = "(11) 90000-0000" })).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        // Cancelou uma vaga → o primeiro da espera sobe.
        var roster = (await Ok(await w.Admin.GetAsync($"/api/v1/scheduling/classes/{session}/bookings"))).EnumerateArray().ToList();
        await Ok(await w.Admin.PostAsync($"/api/v1/scheduling/class-bookings/{roster.First(b => b.GetProperty("customerName").GetString() == "Aluno 0").GetProperty("id").GetGuid()}/cancel", null));
        roster = (await Ok(await w.Admin.GetAsync($"/api/v1/scheduling/classes/{session}/bookings"))).EnumerateArray().ToList();
        roster.Single(b => b.GetProperty("customerName").GetString() == "Aluno 2").GetProperty("status").GetString().ShouldBe("Booked");
        lesson = await ClassOf(w, session);
        lesson.GetProperty("booked").GetInt32().ShouldBe(2);
        lesson.GetProperty("waitlisted").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task F9_BE_11_reservas_simultaneas_pela_loja_nao_passam_da_capacidade()
    {
        var w = await WorldAsync();
        var (session, _) = await ClassAsync(w, capacity: 3);
        var pub = Public(w.Host);
        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => pub.PostAsJsonAsync($"/api/v1/public/booking/classes/{session}/bookings", new { customerName = $"Aluno {i}", customerPhone = $"1198000000{i}" })));
        var statuses = new List<string>();
        foreach (var r in responses)
        {
            statuses.Add((await Ok(r)).GetProperty("status").GetString()!);
        }

        statuses.Count(s => s == "Booked").ShouldBe(3);
        statuses.Count(s => s == "Waitlisted").ShouldBe(5);
        (await ClassOf(w, session)).GetProperty("booked").GetInt32().ShouldBe(3);
        (await Ok(await pub.GetAsync("/api/v1/public/booking/classes"))).EnumerateArray().Single(c => c.GetProperty("id").GetGuid() == session).GetProperty("spotsLeft").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task F9_BE_11_checkin_consome_credito_do_pacote_de_aulas()
    {
        var w = await WorldAsync();
        var (session, item) = await ClassAsync(w, capacity: 6);
        await Ok(await w.Admin.PostAsJsonAsync("/api/v1/scheduling/packages", new { customerName = "Aluna Pacote", customerPhone = "11933332222", serviceItemId = item, name = "8 aulas", total = 8, used = 0, expiresOn = (string?)null }));
        var booking = await Ok(await w.Admin.PostAsJsonAsync($"/api/v1/scheduling/classes/{session}/bookings", new { customerName = "Aluna Pacote", customerPhone = "11933332222" }));
        var checkedIn = await Ok(await w.Admin.PostAsync($"/api/v1/scheduling/class-bookings/{booking.GetProperty("id").GetGuid()}/check-in", null));
        checkedIn.GetProperty("status").GetString().ShouldBe("CheckedIn");
        checkedIn.GetProperty("packageBalanceId").ValueKind.ShouldNotBe(JsonValueKind.Null);
        (await Ok(await w.Admin.GetAsync("/api/v1/scheduling/packages?phone=11933332222")))[0].GetProperty("remaining").GetInt32().ShouldBe(7);
        (await w.Admin.PostAsync($"/api/v1/scheduling/class-bookings/{booking.GetProperty("id").GetGuid()}/check-in", null)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task F9_BE_11_grade_semanal_ocupa_o_instrutor_e_nao_sobrepoe()
    {
        var w = await WorldAsync();
        var item = await (await w.Admin.PostAsJsonAsync("/api/v1/catalog/items", new { name = "Funcional", type = "Service", unit = "UN", price = 40m, trackStock = false, channels = new[] { "scheduling" } })).Content.ReadFromJsonAsync<Guid>();
        var lesson = new { serviceItemId = item, professionalId = w.Joao, startAt = At(w.Day, 10, 0), durationMinutes = 60, capacity = 10, repeatWeeks = 3 };
        var created = await Ok(await w.Admin.PostAsJsonAsync("/api/v1/scheduling/classes", lesson));
        created.GetProperty("created").EnumerateArray().Select(c => c.GetProperty("startAt").GetDateTimeOffset()).ShouldBe([At(w.Day, 10, 0), At(w.Day.AddDays(7), 10, 0), At(w.Day.AddDays(14), 10, 0)]);

        // O João está dando aula das 10h às 11h: nada de corte (30 + 10 min) entre 9h30 e 10h50.
        var times = (await Ok(await w.Admin.GetAsync($"/api/v1/scheduling/slots?serviceItemId={w.Corte}&professionalId={w.Joao}&date={w.Day:yyyy-MM-dd}"))).EnumerateArray().Select(s => s.GetProperty("start").GetDateTimeOffset()).ToList();
        times.ShouldNotContain(At(w.Day, 9, 30));
        times.ShouldNotContain(At(w.Day, 10, 30));
        times.ShouldContain(At(w.Day, 9, 20));
        times.ShouldContain(At(w.Day, 11, 0));

        // Outra aula no mesmo horário do mesmo instrutor é pulada.
        var again = await Ok(await w.Admin.PostAsJsonAsync("/api/v1/scheduling/classes", lesson with { repeatWeeks = 1 }));
        again.GetProperty("created").GetArrayLength().ShouldBe(0);
        again.GetProperty("skipped").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task F9_BE_01_sala_exclusiva_entre_profissionais_e_segunda_sala_libera_o_horario()
    {
        var w = await WorldAsync();
        var hours = Enumerable.Range(0, 7).Select(d => new { day = d, start = "09:00", end = "18:00" }).ToArray();
        var maria = (await Ok(await w.Admin.PostAsJsonAsync("/api/v1/scheduling/professionals", new { name = "Maria Massagista", commissionPercent = 30m, hours, serviceIds = Array.Empty<Guid>() }))).GetProperty("id").GetGuid();
        (await w.Admin.PostAsJsonAsync("/api/v1/scheduling/resources", new { name = "Sala", kind = "Garagem" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var sala1 = (await Ok(await w.Admin.PostAsJsonAsync("/api/v1/scheduling/resources", new { name = "Sala 1", kind = "Room" }))).GetProperty("id").GetGuid();
        var massagem = await (await w.Admin.PostAsJsonAsync("/api/v1/catalog/items", new { name = "Massagem relaxante", type = "Service", unit = "UN", price = 120m, trackStock = false, channels = new[] { "scheduling" } })).Content.ReadFromJsonAsync<Guid>();
        var service = new { itemId = massagem, durationMinutes = 50, bufferMinutes = 10, depositPercent = 0m, onlineBooking = true, resourceIds = new[] { sala1 } };
        (await Ok(await w.Admin.PutAsJsonAsync("/api/v1/scheduling/services", service))).GetProperty("resourceIds").EnumerateArray().Select(x => x.GetGuid()).ShouldBe([sala1]);

        object Book(Guid professional, string name) => new { serviceItemId = massagem, professionalId = professional, startAt = At(w.Day, 10, 0), customerName = name, customerPhone = "11922221111" };
        (await Ok(await w.Admin.PostAsJsonAsync("/api/v1/scheduling/appointments", Book(w.Joao, "Cliente do João")))).GetProperty("resourceId").GetGuid().ShouldBe(sala1);

        // A Maria está livre às 10h, mas a única sala não: o horário some para ela e a reserva é recusada.
        var mariaSlots = (await Ok(await w.Admin.GetAsync($"/api/v1/scheduling/slots?serviceItemId={massagem}&professionalId={maria}&date={w.Day:yyyy-MM-dd}"))).EnumerateArray().Select(s => s.GetProperty("start").GetDateTimeOffset()).ToList();
        mariaSlots.ShouldNotContain(At(w.Day, 10, 0));
        mariaSlots.ShouldNotContain(At(w.Day, 9, 30));
        mariaSlots.ShouldContain(At(w.Day, 11, 0));
        (await w.Admin.PostAsJsonAsync("/api/v1/scheduling/appointments", Book(maria, "Cliente da Maria"))).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        // Com a segunda sala no serviço, a Maria atende no mesmo horário na Sala 2.
        var sala2 = (await Ok(await w.Admin.PostAsJsonAsync("/api/v1/scheduling/resources", new { name = "Sala 2", kind = "Room" }))).GetProperty("id").GetGuid();
        await Ok(await w.Admin.PutAsJsonAsync("/api/v1/scheduling/services", service with { resourceIds = new[] { sala1, sala2 } }));
        var mariaBooking = await Ok(await w.Admin.PostAsJsonAsync("/api/v1/scheduling/appointments", Book(maria, "Cliente da Maria")));
        mariaBooking.GetProperty("resourceId").GetGuid().ShouldBe(sala2);

        (await Ok(await w.Admin.PutAsJsonAsync($"/api/v1/scheduling/resources/{sala2}", new { name = "Sala 2", kind = "Room", isActive = false }))).GetProperty("isActive").GetBoolean().ShouldBeFalse();
        // Recurso inativo deixa de ser oferecido: a Maria fica livre às 10h, mas a Sala 2 está inativa e a Sala 1 ocupada.
        await Ok(await w.Admin.PostAsJsonAsync($"/api/v1/scheduling/appointments/{mariaBooking.GetProperty("id").GetGuid()}/status", new { action = "cancel", reason = "teste" }));
        (await Ok(await w.Admin.GetAsync($"/api/v1/scheduling/slots?serviceItemId={massagem}&professionalId={maria}&date={w.Day:yyyy-MM-dd}"))).EnumerateArray().Select(s => s.GetProperty("start").GetDateTimeOffset()).ShouldNotContain(At(w.Day, 10, 0));
    }

    [Fact]
    public async Task F9_BE_06_domicilio_exige_endereco_e_reserva_o_deslocamento()
    {
        var w = await WorldAsync();
        var item = await (await w.Admin.PostAsJsonAsync("/api/v1/catalog/items", new { name = "Corte em casa", type = "Service", unit = "UN", price = 90m, trackStock = false, channels = new[] { "scheduling" } })).Content.ReadFromJsonAsync<Guid>();
        var saved = await Ok(await w.Admin.PutAsJsonAsync("/api/v1/scheduling/services", new { itemId = item, durationMinutes = 60, bufferMinutes = 0, depositPercent = 0m, onlineBooking = true, atHome = true, travelMinutes = 30 }));
        saved.GetProperty("atHome").GetBoolean().ShouldBeTrue();
        saved.GetProperty("travelMinutes").GetInt32().ShouldBe(30);

        var pub = Public(w.Host);
        (await Ok(await pub.GetAsync("/api/v1/public/booking/services"))).EnumerateArray().Single(s => s.GetProperty("itemId").GetGuid() == item).GetProperty("atHome").GetBoolean().ShouldBeTrue();

        // Sem endereço não agenda.
        var noAddress = await pub.PostAsJsonAsync("/api/v1/public/booking/appointments", new { serviceItemId = item, professionalId = w.Joao, startAt = At(w.Day, 10, 0), customerName = "Cliente Casa", customerPhone = "11944443333" });
        noAddress.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await noAddress.Content.ReadAsStringAsync()).ShouldContain("scheduling.address_required");

        var booked = await Ok(await pub.PostAsJsonAsync("/api/v1/public/booking/appointments", new { serviceItemId = item, professionalId = w.Joao, startAt = At(w.Day, 10, 0), customerName = "Cliente Casa", customerPhone = "11944443333", address = "Rua das Flores, 100 - Centro" }));
        booked.GetProperty("address").GetString().ShouldBe("Rua das Flores, 100 - Centro");

        // 10:00–11:00 de atendimento + 30 min de deslocamento: o João só volta a ter horário às 11:30.
        var times = (await Ok(await w.Admin.GetAsync($"/api/v1/scheduling/slots?serviceItemId={w.Barba}&professionalId={w.Joao}&date={w.Day:yyyy-MM-dd}"))).EnumerateArray().Select(s => s.GetProperty("start").GetDateTimeOffset()).ToList();
        times.ShouldNotContain(At(w.Day, 11, 0));
        times.ShouldNotContain(At(w.Day, 11, 20));
        times.ShouldContain(At(w.Day, 11, 30));
        var calendar = await Ok(await w.Admin.GetAsync($"/api/v1/scheduling/calendar?from={At(w.Day, 0, 0):O}&to={At(w.Day, 23, 0):O}".Replace("+", "%2B", StringComparison.Ordinal)));
        calendar.EnumerateArray().ShouldHaveSingleItem().GetProperty("address").GetString().ShouldBe("Rua das Flores, 100 - Centro");
    }

    [Fact]
    public async Task F9_BE_06_lista_de_espera_e_avisada_quando_o_horario_abre()
    {
        var w = await WorldAsync();

        // Dia lotado: o João só tem 10:00–10:40 livre e esse horário já está reservado.
        foreach (var (from, to) in new[] { ((9, 0), (10, 0)), ((10, 40), (18, 0)) })
        {
            await Ok(await w.Admin.PostAsJsonAsync("/api/v1/scheduling/blocks", new { professionalId = w.Joao, startAt = At(w.Day, from.Item1, from.Item2), endAt = At(w.Day, to.Item1, to.Item2), reason = "Curso" }));
        }

        var appt = await Ok(await w.Admin.PostAsJsonAsync("/api/v1/scheduling/appointments", Booking(w, 10, 0)));
        var pub = Public(w.Host);
        (await Ok(await pub.GetAsync($"/api/v1/public/booking/slots?serviceId={w.Corte}&date={w.Day:yyyy-MM-dd}"))).EnumerateArray().ShouldBeEmpty();

        // Cliente entra na lista pelo site.
        var join = new { serviceItemId = w.Corte, professionalId = (Guid?)null, date = w.Day, customerName = "Maria Espera", customerPhone = "(11) 95555-4444" };
        (await pub.PostAsJsonAsync("/api/v1/public/booking/waitlist", join)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var waiting = (await Ok(await w.Admin.GetAsync($"/api/v1/scheduling/waitlist?date={w.Day:yyyy-MM-dd}"))).EnumerateArray().ShouldHaveSingleItem();
        waiting.GetProperty("status").GetString().ShouldBe("Waiting");
        waiting.GetProperty("customerPhone").GetString().ShouldBe("11955554444");

        // Cancelou → horário abre → a fila é avisada.
        await Ok(await w.Admin.PostAsJsonAsync($"/api/v1/scheduling/appointments/{appt.GetProperty("id").GetGuid()}/status", new { action = "cancel", reason = "Imprevisto" }));
        var notified = (await Ok(await w.Admin.GetAsync($"/api/v1/scheduling/waitlist?date={w.Day:yyyy-MM-dd}"))).EnumerateArray().ShouldHaveSingleItem();
        notified.GetProperty("status").GetString().ShouldBe("Notified");
        notified.GetProperty("notifiedAt").ValueKind.ShouldNotBe(JsonValueKind.Null);

        // Remover tira da lista.
        (await w.Admin.DeleteAsync($"/api/v1/scheduling/waitlist/{notified.GetProperty("id").GetGuid()}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await Ok(await w.Admin.GetAsync("/api/v1/scheduling/waitlist"))).EnumerateArray().ShouldBeEmpty();
    }
}
