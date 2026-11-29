using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Orbe.Modules.Scheduling.Domain;

namespace Orbe.Api.IntegrationTests.TenantIsolation;

/// <summary>Agenda (F9): a empresa B não vê, reserva, remarca, conclui nem lê comissões da A.</summary>
public static class SchedulingIsolationScenarios
{
    private const string S = "/api/v1/scheduling";
    private const string Secret = "Secreto A";

    private static Task Is404(HttpResponseMessage r)
    {
        r.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        return Task.CompletedTask;
    }

    private static async Task Clean(HttpResponseMessage r)
    {
        var body = await r.Content.ReadAsStringAsync();
        r.IsSuccessStatusCode.ShouldBeTrue(body);
        body.ShouldNotContain(Secret);
    }

    private static Task Refused(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.ShouldBeFalse();
        return Task.CompletedTask;
    }

    private static async Task<JsonElement> Json(HttpResponseMessage r)
    {
        var body = await r.Content.ReadAsStringAsync();
        r.IsSuccessStatusCode.ShouldBeTrue(body);
        return JsonSerializer.Deserialize<JsonElement>(body);
    }

    private static DateOnly Day => DateOnly.FromDateTime(SchedulingSettings.ToLocal(DateTimeOffset.UtcNow)).AddDays(3);

    private static string Iso(int h) => SchedulingSettings.FromLocal(Day.ToDateTime(new TimeOnly(h, 0))).ToString("O").Replace("+", "%2B", StringComparison.Ordinal);

    private static object Hours => Enumerable.Range(0, 7).Select(d => new { day = d, start = "09:00", end = "18:00" }).ToArray();

    /// <summary>Serviço + profissional da A: "servico|profissional".</summary>
    private static async Task<string> Setup(HttpClient a)
    {
        var item = await (await a.PostAsJsonAsync("/api/v1/catalog/items", new { name = $"Corte {Secret}", type = "Service", unit = "UN", price = 50m, trackStock = false, channels = new[] { "scheduling" } })).Content.ReadFromJsonAsync<Guid>();
        (await a.PutAsJsonAsync($"{S}/services", new { itemId = item, durationMinutes = 30, bufferMinutes = 0, depositPercent = 0m, onlineBooking = true })).EnsureSuccessStatusCode();
        var pro = (await Json(await a.PostAsJsonAsync($"{S}/professionals", new { name = $"Profissional {Secret}", commissionPercent = 40m, hours = Hours }))).GetProperty("id").GetString();
        return $"{item}|{pro}";
    }

    /// <summary>Agendamento da A às 10h: "agendamento|servico|profissional".</summary>
    private static async Task<string> Appointment(HttpClient a)
    {
        var ids = await Setup(a);
        var appt = await Json(await a.PostAsJsonAsync($"{S}/appointments", new { serviceItemId = Guid.Parse(P(ids, 0)), professionalId = Guid.Parse(P(ids, 1)), startAt = SchedulingSettings.FromLocal(Day.ToDateTime(new TimeOnly(10, 0))), customerName = $"Cliente {Secret}", customerPhone = "11988887777", notes = $"Obs {Secret}" }));
        return $"{appt.GetProperty("id").GetString()}|{ids}";
    }

    private static string P(string ids, int i) => ids.Split('|')[i];

    private static object Form(Guid service, string name) => new
    {
        name,
        sensitive = true,
        consentText = "Consentimento",
        serviceItemIds = new[] { service },
        questions = new[] { new { id = "q", label = "Pergunta", type = "text", required = true } },
    };

    /// <summary>Ficha da A + agendamento com ficha respondida e evolução com segredo: "agendamento|ficha".</summary>
    private static async Task<string> AnsweredForm(HttpClient a)
    {
        var appt = await Appointment(a);
        var form = (await Json(await a.PostAsJsonAsync($"{S}/forms", Form(Guid.Parse(P(appt, 1)), $"Anamnese {Secret}")))).GetProperty("id").GetString()!;
        (await a.PostAsJsonAsync($"{S}/appointments/{P(appt, 0)}/forms/{form}", new { answers = new Dictionary<string, string> { ["q"] = $"Resposta {Secret}" }, consentAccepted = true })).EnsureSuccessStatusCode();
        (await a.PostAsJsonAsync($"{S}/appointments/{P(appt, 0)}/records", new { notes = $"Evolução {Secret}" })).EnsureSuccessStatusCode();
        return $"{P(appt, 0)}|{form}";
    }

    /// <summary>Aula da A às 7h: "aula|servico|profissional".</summary>
    private static async Task<string> Lesson(HttpClient a)
    {
        var ids = await Setup(a);
        var created = await Json(await a.PostAsJsonAsync($"{S}/classes", new { serviceItemId = Guid.Parse(P(ids, 0)), professionalId = Guid.Parse(P(ids, 1)), startAt = SchedulingSettings.FromLocal(Day.ToDateTime(new TimeOnly(7, 0))), durationMinutes = 60, capacity = 4 }));
        return $"{created.GetProperty("created")[0].GetProperty("id").GetString()}|{ids}";
    }

    /// <summary>Vaga reservada numa aula da A: id da reserva.</summary>
    private static async Task<string> LessonBooking(HttpClient a)
    {
        var lesson = await Lesson(a);
        return (await Json(await a.PostAsJsonAsync($"{S}/classes/{P(lesson, 0)}/bookings", new { customerName = $"Aluno {Secret}", customerPhone = "11988887777" }))).GetProperty("id").GetString()!;
    }

    private static readonly Func<HttpClient, Task<string>> Nothing = _ => Task.FromResult(string.Empty);

    public static IReadOnlyList<IsolationScenario> All { get; } =
    [
        new("GET", $"{S}/settings", async a =>
        {
            (await a.PutAsJsonAsync($"{S}/settings", new { slotStepMinutes = 15, minAdvanceMinutes = 120, maxDays = 10, pendingMinutes = 20, cancelHours = 6, noShowLimit = 3 })).EnsureSuccessStatusCode();
            return string.Empty;
        }, (b, _) => b.GetAsync($"{S}/settings"), async r => (await Json(r)).GetProperty("slotStepMinutes").GetInt32().ShouldBe(10)),
        new("PUT", $"{S}/settings", Nothing, (b, _) => b.PutAsJsonAsync($"{S}/settings", new { slotStepMinutes = 30, minAdvanceMinutes = 0, maxDays = 5, pendingMinutes = 15, cancelHours = 1, noShowLimit = 0 }), Clean),
        new("GET", $"{S}/professionals", Setup, (b, _) => b.GetAsync($"{S}/professionals"), Clean),
        new("POST", $"{S}/professionals", Nothing, (b, _) => b.PostAsJsonAsync($"{S}/professionals", new { name = "Profissional B", commissionPercent = 10m, hours = Hours }), Clean),
        new("PUT", $"{S}/professionals/{{id:guid}}", Setup, (b, ids) => b.PutAsJsonAsync($"{S}/professionals/{P(ids, 1)}", new { name = "Invasão", commissionPercent = 99m, hours = Hours }), Is404),
        new("GET", $"{S}/services", Setup, (b, _) => b.GetAsync($"{S}/services"), Clean),
        new("PUT", $"{S}/services", Setup, (b, ids) => b.PutAsJsonAsync($"{S}/services", new { itemId = Guid.Parse(P(ids, 0)), durationMinutes = 10, bufferMinutes = 0, depositPercent = 0m, onlineBooking = false }), Is404),
        new("GET", $"{S}/blocks", async a =>
        {
            var ids = await Setup(a);
            (await a.PostAsJsonAsync($"{S}/blocks", new { professionalId = Guid.Parse(P(ids, 1)), startAt = SchedulingSettings.FromLocal(Day.ToDateTime(new TimeOnly(12, 0))), endAt = SchedulingSettings.FromLocal(Day.ToDateTime(new TimeOnly(13, 0))), reason = $"Folga {Secret}" })).EnsureSuccessStatusCode();
            return string.Empty;
        }, (b, _) => b.GetAsync($"{S}/blocks?from={Iso(0)}&to={Iso(23)}"), Clean),
        new("POST", $"{S}/blocks", Setup, (b, ids) => b.PostAsJsonAsync($"{S}/blocks", new { professionalId = Guid.Parse(P(ids, 1)), startAt = SchedulingSettings.FromLocal(Day.ToDateTime(new TimeOnly(9, 0))), endAt = SchedulingSettings.FromLocal(Day.ToDateTime(new TimeOnly(18, 0))), reason = "Invasão" }), Is404),
        new("DELETE", $"{S}/blocks/{{id:guid}}", async a =>
        {
            var ids = await Setup(a);
            return (await Json(await a.PostAsJsonAsync($"{S}/blocks", new { professionalId = Guid.Parse(P(ids, 1)), startAt = SchedulingSettings.FromLocal(Day.ToDateTime(new TimeOnly(12, 0))), endAt = SchedulingSettings.FromLocal(Day.ToDateTime(new TimeOnly(13, 0))), reason = "x" }))).GetProperty("id").GetString()!;
        }, (b, id) => b.DeleteAsync($"{S}/blocks/{id}"), Is404),
        new("GET", $"{S}/slots", Setup, (b, ids) => b.GetAsync($"{S}/slots?serviceItemId={P(ids, 0)}&date={Day:yyyy-MM-dd}"), Refused),
        new("GET", $"{S}/calendar", Appointment, (b, _) => b.GetAsync($"{S}/calendar?from={Iso(0)}&to={Iso(23)}"), Clean),
        new("GET", $"{S}/appointments/{{id:guid}}", Appointment, (b, ids) => b.GetAsync($"{S}/appointments/{P(ids, 0)}"), Is404),
        new("POST", $"{S}/appointments", Setup, (b, ids) => b.PostAsJsonAsync($"{S}/appointments", new { serviceItemId = Guid.Parse(P(ids, 0)), professionalId = Guid.Parse(P(ids, 1)), startAt = SchedulingSettings.FromLocal(Day.ToDateTime(new TimeOnly(11, 0))), customerName = "B", customerPhone = "11977776666" }), Refused),
        new("POST", $"{S}/appointments/{{id:guid}}/reschedule", Appointment, (b, ids) => b.PostAsJsonAsync($"{S}/appointments/{P(ids, 0)}/reschedule", new { startAt = SchedulingSettings.FromLocal(Day.ToDateTime(new TimeOnly(15, 0))) }), Is404),
        new("POST", $"{S}/appointments/{{id:guid}}/status", Appointment, (b, ids) => b.PostAsJsonAsync($"{S}/appointments/{P(ids, 0)}/status", new { action = "cancel", reason = "Invasão" }), Is404),
        new("POST", $"{S}/appointments/{{id:guid}}/complete", Appointment, (b, ids) => b.PostAsJsonAsync($"{S}/appointments/{P(ids, 0)}/complete", new { usePackage = false, payments = new[] { new { method = "Pix", amount = 50m } } }), Is404),
        new("GET", $"{S}/packages", async a =>
        {
            var ids = await Setup(a);
            (await a.PostAsJsonAsync($"{S}/packages", new { customerName = $"Cliente {Secret}", customerPhone = "11988887777", serviceItemId = Guid.Parse(P(ids, 0)), name = "10 cortes", total = 10, used = 0 })).EnsureSuccessStatusCode();
            return string.Empty;
        }, (b, _) => b.GetAsync($"{S}/packages"), Clean),
        new("POST", $"{S}/packages", Setup, (b, ids) => b.PostAsJsonAsync($"{S}/packages", new { customerName = "B", customerPhone = "11977776666", serviceItemId = Guid.Parse(P(ids, 0)), name = "x", total = 1, used = 0 }), Is404),
        new("GET", $"{S}/commissions", async a =>
        {
            var ids = await Appointment(a);
            (await a.PostAsJsonAsync($"{S}/appointments/{P(ids, 0)}/complete", new { usePackage = false, payments = new[] { new { method = "Pix", amount = 50m } } })).EnsureSuccessStatusCode();
            return string.Empty;
        }, (b, _) => b.GetAsync($"{S}/commissions?from={Day.AddDays(-10):yyyy-MM-dd}&to={Day.AddDays(10):yyyy-MM-dd}"), async r => (await Json(r)).GetProperty("total").GetDecimal().ShouldBe(0m)),
        new("GET", $"{S}/resources", async a =>
        {
            (await a.PostAsJsonAsync($"{S}/resources", new { name = $"Sala {Secret}", kind = "Room" })).EnsureSuccessStatusCode();
            return string.Empty;
        }, (b, _) => b.GetAsync($"{S}/resources"), Clean),
        new("POST", $"{S}/resources", Nothing, (b, _) => b.PostAsJsonAsync($"{S}/resources", new { name = "Sala B", kind = "Room" }), Clean),
        new("PUT", $"{S}/resources/{{id:guid}}", async a => (await Json(await a.PostAsJsonAsync($"{S}/resources", new { name = "Sala A", kind = "Room" }))).GetProperty("id").GetString()!,
            (b, id) => b.PutAsJsonAsync($"{S}/resources/{id}", new { name = "Invasão", kind = "Room", isActive = false }), Is404),
        new("POST", $"{S}/reminders", Appointment, (b, _) => b.PostAsJsonAsync($"{S}/reminders", new { date = Day }), async r => (await Json(r)).GetProperty("sent").GetInt32().ShouldBe(0)),
        new("POST", $"{S}/commissions/close", Setup, (b, ids) => b.PostAsJsonAsync($"{S}/commissions/close", new { professionalId = Guid.Parse(P(ids, 1)), from = Day.AddDays(-10), to = Day.AddDays(10) }), Is404),
        new("GET", $"{S}/commissions/closings", async a =>
        {
            var ids = await Appointment(a);
            (await a.PostAsJsonAsync($"{S}/appointments/{P(ids, 0)}/complete", new { usePackage = false, payments = new[] { new { method = "Pix", amount = 50m } } })).EnsureSuccessStatusCode();
            (await a.PostAsJsonAsync($"{S}/commissions/close", new { professionalId = Guid.Parse(P(ids, 2)), from = Day.AddDays(-10), to = Day.AddDays(10) })).EnsureSuccessStatusCode();
            return string.Empty;
        }, (b, _) => b.GetAsync($"{S}/commissions/closings"), Clean),
        new("GET", $"{S}/me", Appointment, (b, _) => b.GetAsync($"{S}/me"), Is404),
        new("GET", $"{S}/me/calendar", Appointment, (b, _) => b.GetAsync($"{S}/me/calendar?from={Iso(0)}&to={Iso(23)}"), Is404),
        new("POST", $"{S}/me/appointments/{{id:guid}}/status", Appointment, (b, ids) => b.PostAsJsonAsync($"{S}/me/appointments/{P(ids, 0)}/status", new { action = "check-in" }), Is404),
        new("GET", $"{S}/me/appointments/{{id:guid}}/forms", AnsweredForm, (b, ids) => b.GetAsync($"{S}/me/appointments/{P(ids, 0)}/forms"), Is404),
        new("GET", $"{S}/me/appointments/{{id:guid}}/records", AnsweredForm, (b, ids) => b.GetAsync($"{S}/me/appointments/{P(ids, 0)}/records"), Is404),
        new("POST", $"{S}/me/appointments/{{id:guid}}/records", AnsweredForm, (b, ids) => b.PostAsJsonAsync($"{S}/me/appointments/{P(ids, 0)}/records", new { notes = "Invasão" }), Is404),
        new("GET", $"{S}/me/commissions", Appointment, (b, _) => b.GetAsync($"{S}/me/commissions?from={Day.AddDays(-10):yyyy-MM-dd}&to={Day.AddDays(10):yyyy-MM-dd}"), Is404),
        new("GET", $"{S}/forms", AnsweredForm, (b, _) => b.GetAsync($"{S}/forms"), Clean),
        new("POST", $"{S}/forms", Setup, (b, ids) => b.PostAsJsonAsync($"{S}/forms", Form(Guid.Parse(P(ids, 0)), "Invasão")), Is404),
        new("PUT", $"{S}/forms/{{id:guid}}", AnsweredForm, (b, ids) => b.PutAsJsonAsync($"{S}/forms/{P(ids, 1)}", new { name = "Invasão", sensitive = false, questions = new[] { new { id = "q", label = "Q", type = "text", required = false } }, serviceItemIds = Array.Empty<Guid>() }), Is404),
        new("GET", $"{S}/appointments/{{id:guid}}/forms", AnsweredForm, (b, ids) => b.GetAsync($"{S}/appointments/{P(ids, 0)}/forms"), Is404),
        new("POST", $"{S}/appointments/{{id:guid}}/forms/{{templateId:guid}}", AnsweredForm, (b, ids) => b.PostAsJsonAsync($"{S}/appointments/{P(ids, 0)}/forms/{P(ids, 1)}", new { answers = new Dictionary<string, string> { ["q"] = "Invasão" }, consentAccepted = true }), Is404),
        new("GET", $"{S}/appointments/{{id:guid}}/records", AnsweredForm, (b, ids) => b.GetAsync($"{S}/appointments/{P(ids, 0)}/records"), Is404),
        new("POST", $"{S}/appointments/{{id:guid}}/records", AnsweredForm, (b, ids) => b.PostAsJsonAsync($"{S}/appointments/{P(ids, 0)}/records", new { notes = "Invasão" }), Is404),
        new("GET", $"{S}/records", AnsweredForm, (b, _) => b.GetAsync($"{S}/records?phone=11988887777"), async r =>
        {
            await Clean(r);
            var body = await Json(r);
            body.GetProperty("responses").GetArrayLength().ShouldBe(0);
            body.GetProperty("records").GetArrayLength().ShouldBe(0);
        }),
        new("GET", $"{S}/classes", Lesson, (b, _) => b.GetAsync($"{S}/classes?from={Iso(0)}&to={Iso(23)}"), Clean),
        new("POST", $"{S}/classes", Setup, (b, ids) => b.PostAsJsonAsync($"{S}/classes", new { serviceItemId = Guid.Parse(P(ids, 0)), professionalId = Guid.Parse(P(ids, 1)), startAt = SchedulingSettings.FromLocal(Day.ToDateTime(new TimeOnly(8, 0))), durationMinutes = 60, capacity = 4 }), Is404),
        new("POST", $"{S}/classes/{{id:guid}}/cancel", Lesson, (b, ids) => b.PostAsync($"{S}/classes/{P(ids, 0)}/cancel", null), Is404),
        new("GET", $"{S}/classes/{{id:guid}}/bookings", Lesson, (b, ids) => b.GetAsync($"{S}/classes/{P(ids, 0)}/bookings"), Is404),
        new("POST", $"{S}/classes/{{id:guid}}/bookings", Lesson, (b, ids) => b.PostAsJsonAsync($"{S}/classes/{P(ids, 0)}/bookings", new { customerName = "Invasor", customerPhone = "11977776666" }), Is404),
        new("POST", $"{S}/class-bookings/{{id:guid}}/check-in", LessonBooking, (b, id) => b.PostAsync($"{S}/class-bookings/{id}/check-in", null), Is404),
        new("POST", $"{S}/class-bookings/{{id:guid}}/cancel", LessonBooking, (b, id) => b.PostAsync($"{S}/class-bookings/{id}/cancel", null), Is404),
        new("POST", $"{S}/appointments/recurring", Setup, (b, ids) => b.PostAsJsonAsync($"{S}/appointments/recurring", new { serviceItemId = Guid.Parse(P(ids, 0)), professionalId = Guid.Parse(P(ids, 1)), startAt = SchedulingSettings.FromLocal(Day.ToDateTime(new TimeOnly(11, 0))), intervalDays = 7, count = 3, customerName = "B", customerPhone = "11977776666" }), Refused),
        new("GET", $"{S}/waitlist", async a =>
        {
            var ids = await Setup(a);
            (await a.PostAsJsonAsync($"{S}/waitlist", new { customerName = $"Cliente {Secret}", customerPhone = "11988887777", serviceItemId = Guid.Parse(P(ids, 0)), date = Day })).EnsureSuccessStatusCode();
            return string.Empty;
        }, (b, _) => b.GetAsync($"{S}/waitlist"), Clean),
        new("POST", $"{S}/waitlist", Setup, (b, ids) => b.PostAsJsonAsync($"{S}/waitlist", new { customerName = "B", customerPhone = "11977776666", serviceItemId = Guid.Parse(P(ids, 0)), date = Day }), Is404),
        new("DELETE", $"{S}/waitlist/{{id:guid}}", async a =>
        {
            var ids = await Setup(a);
            return (await Json(await a.PostAsJsonAsync($"{S}/waitlist", new { customerName = "A", customerPhone = "11988887777", serviceItemId = Guid.Parse(P(ids, 0)), date = Day }))).GetProperty("id").GetString()!;
        }, (b, id) => b.DeleteAsync($"{S}/waitlist/{id}"), Is404),
    ];
}
