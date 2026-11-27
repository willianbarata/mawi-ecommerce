using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Orbe.Api.IntegrationTests.Infrastructure;
using Orbe.Application.Events;
using Orbe.Modules.Notifications.Application;
using Orbe.Modules.Notifications.Contracts;
using Orbe.Modules.Payments.Contracts;
using Orbe.Modules.Sales.Contracts;
using Orbe.SharedKernel.Time;

namespace Orbe.Api.IntegrationTests.Modules;

[Collection(ApiCollection.Name)]
public sealed class NotificationsEndpointTests(ApiFixture fixture)
{
    private HttpClient Owner(Guid tenant) => fixture.Factory.ClientFor(tenant, "*");

    private static async Task<T> Ok<T>(HttpResponseMessage r)
    {
        r.StatusCode.ShouldBe(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    [Fact]
    public async Task F3_BE_11_porta_de_canais_whatsapp_email_modelos_variaveis_fila_opt_out_horario_silencio()
    {
        var tenant = Guid.CreateVersion7();
        var client = Owner(tenant);

        // 1. Enfileirar mensagem
        var sendResp = await client.PostAsJsonAsync("/api/v1/notifications/messages/send", new
        {
            channel = "WhatsApp",
            recipient = "+5511999991234",
            subject = (string?)null,
            body = "Olá, seu código de verificação é 123456"
        });
        sendResp.StatusCode.ShouldBe(HttpStatusCode.OK);
        var messageId = await sendResp.Content.ReadFromJsonAsync<Guid>();
        messageId.ShouldNotBe(Guid.Empty);

        // 2. Verificar na fila
        var messages = await Ok<List<NotificationMessageDto>>(await client.GetAsync("/api/v1/notifications/messages"));
        var queued = messages.Single(m => m.Id == messageId);
        queued.Status.ShouldBe("Queued");
        queued.Channel.ShouldBe("WhatsApp");
        queued.Recipient.ShouldBe("+5511999991234");

        // 3. Processar fila
        var procResp = await client.PostAsync("/api/v1/notifications/messages/process-queue", null);
        var processedCount = await Ok<int>(procResp);
        processedCount.ShouldBeGreaterThanOrEqualTo(1);

        // 4. Mensagem enviada
        var messagesAfter = await Ok<List<NotificationMessageDto>>(await client.GetAsync("/api/v1/notifications/messages"));
        var sent = messagesAfter.Single(m => m.Id == messageId);
        sent.Status.ShouldBe("Sent");
        sent.SentAt.ShouldNotBeNull();
        sent.Cost.ShouldBeGreaterThan(0m);

        // 5. Modelos com variáveis
        var saveTpl = await client.PutAsJsonAsync("/api/v1/notifications/templates/WhatsApp/order_tracking", new
        {
            subject = "Rastreio",
            body = "Olá {{cliente}}, seu pedido {{numero}} foi despachado! Rastreie em: {{link}}",
            isActive = true
        });
        var tpl = await Ok<NotificationTemplateDto>(saveTpl);
        tpl.Code.ShouldBe("order_tracking");
        tpl.Channel.ShouldBe("WhatsApp");
        tpl.Body.ShouldContain("{{cliente}}");

        var getTpl = await Ok<NotificationTemplateDto>(await client.GetAsync("/api/v1/notifications/templates/WhatsApp/order_tracking"));
        getTpl.Code.ShouldBe("order_tracking");

        var tpls = await Ok<List<NotificationTemplateDto>>(await client.GetAsync("/api/v1/notifications/templates"));
        tpls.ShouldContain(t => t.Code == "order_tracking");

        // 6. Opt-out público
        var anonClient = fixture.Factory.CreateClient();
        var optOutResp = await anonClient.PostAsJsonAsync("/api/v1/notifications/opt-out", new
        {
            channel = "WhatsApp",
            recipient = "+5511999991234",
            reason = "SAIR",
            tenantId = tenant
        });
        optOutResp.StatusCode.ShouldBe(HttpStatusCode.OK);

        // 7. Tentativa de envio para destinatário com opt-out é bloqueada (409 Conflict)
        var blockedSend = await client.PostAsJsonAsync("/api/v1/notifications/messages/send", new
        {
            channel = "WhatsApp",
            recipient = "+5511999991234",
            subject = (string?)null,
            body = "Tentativa após opt-out"
        });
        blockedSend.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        // 8. Preferências e canal desativado
        var prefResp = await Ok<NotificationPreferenceDto>(await client.GetAsync("/api/v1/notifications/preferences"));
        prefResp.WhatsAppEnabled.ShouldBeTrue();

        var updatePref = await client.PutAsJsonAsync("/api/v1/notifications/preferences", new
        {
            quietHoursStart = "22:00",
            quietHoursEnd = "08:00",
            whatsAppEnabled = false,
            emailEnabled = true
        });
        var updatedPref = await Ok<NotificationPreferenceDto>(updatePref);
        updatedPref.WhatsAppEnabled.ShouldBeFalse();

        var blockedByChannel = await client.PostAsJsonAsync("/api/v1/notifications/messages/send", new
        {
            channel = "WhatsApp",
            recipient = "+5511988887777",
            body = "Teste canal desativado"
        });
        blockedByChannel.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task F3_BE_12_notificacoes_transacionais_de_pedido_e_pagamento()
    {
        var tenant = Guid.CreateVersion7();
        var client = Owner(tenant);

        // Cria template customizado para pedido criado
        await client.PutAsJsonAsync("/api/v1/notifications/templates/WhatsApp/order_placed", new
        {
            subject = "Pedido Realizado",
            body = "Oba! Seu pedido #{{number}} no valor de {{total}} foi recebido!",
            isActive = true
        });

        // Simula disparo de eventos de integração transacionais
        using var scope = fixture.Factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<Orbe.Application.Abstractions.ITenantContextSetter>().SetTenant(tenant);

        var orderPlacedHandler = scope.ServiceProvider.GetServices<IIntegrationEventHandler<OrderPlacedIntegrationEvent>>().OfType<OrderPlacedNotificationConsumer>().Single();
        var orderId = Guid.CreateVersion7();
        await orderPlacedHandler.Handle(new OrderPlacedIntegrationEvent(
            tenant,
            orderId,
            1001,
            "Ecommerce",
            Guid.CreateVersion7(),
            189.90m,
            Array.Empty<OrderLineSnapshot>()), CancellationToken.None);

        var paymentConfirmedHandler = scope.ServiceProvider.GetServices<IIntegrationEventHandler<PaymentConfirmedIntegrationEvent>>().OfType<PaymentConfirmedNotificationConsumer>().Single();
        await paymentConfirmedHandler.Handle(new PaymentConfirmedIntegrationEvent(
            tenant,
            Guid.CreateVersion7(),
            orderId,
            "Pix",
            189.90m), CancellationToken.None);

        var orderCanceledHandler = scope.ServiceProvider.GetServices<IIntegrationEventHandler<OrderCanceledIntegrationEvent>>().OfType<OrderCanceledNotificationConsumer>().Single();
        await orderCanceledHandler.Handle(new OrderCanceledIntegrationEvent(
            tenant,
            orderId,
            1001,
            "Cliente solicitou cancelamento",
            false), CancellationToken.None);

        // Verifica que as 3 mensagens foram enfileiradas
        var messages = await Ok<List<NotificationMessageDto>>(await client.GetAsync("/api/v1/notifications/messages"));
        messages.Count(m => m.ReferenceId == orderId).ShouldBe(3);
        messages.ShouldContain(m => m.Body.Contains("1001"));
        messages.ShouldContain(m => m.Body.Contains("Pix"));
        messages.ShouldContain(m => m.Body.Contains("Cliente solicitou cancelamento"));

        // Processa a fila para enviar
        var processed = await Ok<int>(await client.PostAsync("/api/v1/notifications/messages/process-queue", null));
        processed.ShouldBeGreaterThanOrEqualTo(3);

        var messagesAfter = await Ok<List<NotificationMessageDto>>(await client.GetAsync("/api/v1/notifications/messages"));
        messagesAfter.Where(m => m.ReferenceId == orderId).All(m => m.Status == "Sent").ShouldBeTrue();
    }
}
