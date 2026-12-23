using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Mawi.Modules.Payments.Infrastructure;

namespace Mawi.Api.IntegrationTests.Infrastructure;

/// <summary>Mercado Pago de teste, em memória: cada código de autorização "conta-X" conecta o vendedor X.</summary>
public sealed class FakeMercadoPago
{
    public const string WebhookSecret = "segredo-do-webhook-de-teste";

    public sealed class Order
    {
        public required string Id { get; init; }

        public required string Seller { get; init; }

        public required string Reference { get; set; }

        public required string Total { get; init; }

        public required string PayerEmail { get; init; }

        public string Status { get; set; } = "action_required";

        public string Detail { get; set; } = "waiting_transfer";

        public string? Paid { get; set; }
    }

    private readonly ConcurrentDictionary<string, Order> _byKey = new();
    private readonly ConcurrentDictionary<string, string> _sellerByToken = new();
    private readonly ConcurrentDictionary<string, bool> _usedRefresh = new();
    private int _sequence;

    public IEnumerable<Order> Orders => _byKey.Values;

    /// <summary>Vendedores cuja próxima criação é registrada, mas a resposta se perde.</summary>
    public ConcurrentDictionary<string, bool> DropNextCreate { get; } = new();

    /// <summary>Vendedores com o serviço fora do ar.</summary>
    public ConcurrentDictionary<string, bool> Down { get; } = new();

    /// <summary>Validade do próximo acesso emitido para o vendedor (padrão: 180 dias).</summary>
    public ConcurrentDictionary<string, long> ExpiresIn { get; } = new();

    public Order OrderOf(Guid charge) => Orders.Single(o => o.Reference == charge.ToString("N"));

    public void Pay(Guid charge, string? amount = null)
    {
        var o = OrderOf(charge);
        (o.Status, o.Detail, o.Paid) = ("processed", "accredited", amount ?? o.Total);
    }

    public static HttpRequestMessage Webhook(Order order, string? signature = null)
    {
        var requestId = Guid.NewGuid().ToString();
        const string ts = "1742505638683";
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/payments/webhooks/mercadopago?data.id={order.Id}&type=order")
        {
            Content = JsonContent.Create(new { action = "order.processed", type = "order", user_id = order.Seller, data = new { id = order.Id, external_reference = order.Reference } }),
        };
        request.Headers.Add("x-request-id", requestId);
        request.Headers.Add("x-signature", $"ts={ts},v1={signature ?? MercadoPagoSignature.Compute(WebhookSecret, requestId, order.Id, ts)}");
        return request;
    }

    public HttpMessageHandler CreateHandler() => new Handler(this);

    private sealed class Handler(FakeMercadoPago mp) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            var body = request.Content is null ? default : await request.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
            if (path == "/oauth/token")
            {
                return mp.Token(body);
            }

            if (request.Headers.Authorization?.Parameter is not { } token || !mp._sellerByToken.TryGetValue(token, out var seller))
            {
                return new HttpResponseMessage(HttpStatusCode.Unauthorized);
            }

            if (mp.Down.ContainsKey(seller))
            {
                return new HttpResponseMessage(HttpStatusCode.BadGateway);
            }

            if (path == "/v1/orders")
            {
                var key = request.Headers.GetValues("X-Idempotency-Key").Single();
                var order = mp._byKey.GetOrAdd($"{seller}:{key}", _ => new Order
                {
                    Id = $"ORD{Interlocked.Increment(ref mp._sequence).ToString("D20", CultureInfo.InvariantCulture)}",
                    Seller = seller,
                    Reference = body.GetProperty("external_reference").GetString()!,
                    Total = body.GetProperty("total_amount").GetString()!,
                    PayerEmail = body.GetProperty("payer").GetProperty("email").GetString()!,
                });
                return mp.DropNextCreate.TryRemove(seller, out _) ? throw new HttpRequestException("conexão perdida") : Json(order);
            }

            var id = path.Split('/')[3];
            var found = mp.Orders.SingleOrDefault(o => o.Id == id && o.Seller == seller);
            if (found is null)
            {
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            if (path.EndsWith("/cancel", StringComparison.Ordinal))
            {
                if (found.Status != "action_required")
                {
                    return new HttpResponseMessage(HttpStatusCode.Conflict);
                }

                (found.Status, found.Detail) = ("canceled", "canceled");
            }

            return Json(found);
        }
    }

    private HttpResponseMessage Token(JsonElement body)
    {
        string seller;
        if (body.GetProperty("grant_type").GetString() == "refresh_token")
        {
            var refresh = body.GetProperty("refresh_token").GetString()!;
            seller = refresh.Split('|')[1];
            if (Down.ContainsKey(seller) || !_usedRefresh.TryAdd(refresh, true))
            {
                return new HttpResponseMessage(HttpStatusCode.BadRequest);
            }
        }
        else
        {
            var code = body.GetProperty("code").GetString()!;
            if (!code.StartsWith("conta-", StringComparison.Ordinal) || body.GetProperty("code_verifier").GetString()!.Length < 43)
            {
                return new HttpResponseMessage(HttpStatusCode.BadRequest);
            }

            seller = code["conta-".Length..];
        }

        var token = $"APP_USR|{seller}|{Guid.NewGuid():N}";
        _sellerByToken[token] = seller;
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new { access_token = token, refresh_token = $"TG|{seller}|{Guid.NewGuid():N}", expires_in = ExpiresIn.TryRemove(seller, out var s) ? s : 15552000, user_id = seller, public_key = $"PK-{seller}", live_mode = true }),
        };
    }

    private static HttpResponseMessage Json(Order o) => new(HttpStatusCode.OK)
    {
        Content = JsonContent.Create(new
        {
            id = o.Id,
            status = o.Status,
            status_detail = o.Detail,
            external_reference = o.Reference,
            total_amount = o.Total,
            total_paid_amount = o.Paid,
            transactions = new { payments = new[] { new { payment_method = new { id = "pix", type = "bank_transfer", qr_code = $"00020126PIX{o.Id}" } } } },
        }),
    };
}
