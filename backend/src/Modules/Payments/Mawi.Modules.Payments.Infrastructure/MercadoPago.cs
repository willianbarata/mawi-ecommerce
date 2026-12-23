using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Mawi.Application.Abstractions;
using Mawi.Modules.Payments.Application;
using Mawi.Modules.Payments.Domain;
using Mawi.SharedKernel.Results;

namespace Mawi.Modules.Payments.Infrastructure;

/// <summary>Aplicação da plataforma no Mercado Pago (uma só; cada loja autoriza a própria conta nela).</summary>
public sealed class MercadoPagoOptions
{
    public string? ClientId { get; set; }

    public string? ClientSecret { get; set; }

    public string? WebhookSecret { get; set; }

    /// <summary>Página do painel que recebe a autorização; igual à cadastrada na aplicação.</summary>
    public string? RedirectUri { get; set; }

    public string ApiUrl { get; set; } = "https://api.mercadopago.com";

    public string AuthorizationUrl { get; set; } = "https://auth.mercadopago.com/authorization";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret)
        && !string.IsNullOrWhiteSpace(WebhookSecret) && !string.IsNullOrWhiteSpace(RedirectUri);
}

/// <summary>Assinatura dos avisos: HMAC-SHA256 de "id:…;request-id:…;ts:…;" (as partes ausentes saem do texto).</summary>
public static class MercadoPagoSignature
{
    public static bool IsValid(string? secret, string? signatureHeader, string? requestId, string? dataId)
    {
        if (string.IsNullOrWhiteSpace(secret) || string.IsNullOrWhiteSpace(signatureHeader))
        {
            return false;
        }

        string? ts = null;
        string? received = null;
        foreach (var part in signatureHeader.Split(','))
        {
            var pair = part.Split('=', 2);
            if (pair.Length == 2)
            {
                ts = pair[0].Trim() == "ts" ? pair[1].Trim() : ts;
                received = pair[0].Trim() == "v1" ? pair[1].Trim() : received;
            }
        }

        return ts is not null && received is not null
            && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Compute(secret, requestId, dataId, ts)), Encoding.ASCII.GetBytes(received.ToLowerInvariant()));
    }

    public static string Compute(string secret, string? requestId, string? dataId, string ts)
    {
        var manifest = new StringBuilder();
        if (!string.IsNullOrEmpty(dataId))
        {
            manifest.Append("id:").Append(dataId.ToLowerInvariant()).Append(';');
        }

        if (!string.IsNullOrEmpty(requestId))
        {
            manifest.Append("request-id:").Append(requestId).Append(';');
        }

        manifest.Append("ts:").Append(ts).Append(';');
        return Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(manifest.ToString())));
    }
}

/// <summary>Chamadas HTTP ao Mercado Pago. Falha de rede ou 5xx vira erro; corpo de resposta nunca vai para o log.</summary>
internal sealed class MercadoPagoClient(HttpClient http, ILogger<MercadoPagoClient> logger)
{
    public async Task<Result<JsonElement>> SendAsync(HttpMethod method, string path, string? token, string? idempotencyKey, object? body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (idempotencyKey is not null)
        {
            request.Headers.Add("X-Idempotency-Key", idempotencyKey);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Mercado Pago respondeu {Status} em {Method} {Path}.", (int)response.StatusCode, method, path);

                // 401 (acesso), 409/423 (chave em uso), 429 e 5xx podem dar certo depois; o resto é recusa do pedido.
                return response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity or HttpStatusCode.PaymentRequired
                    ? PaymentErrors.ProviderRejected
                    : PaymentErrors.ProviderUnavailable;
            }

            return await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            logger.LogWarning("Mercado Pago sem resposta em {Method} {Path}: {Reason}.", method, path, ex.GetType().Name);
            return PaymentErrors.ProviderUnavailable;
        }
    }
}

internal sealed class MercadoPagoAuthorizer(MercadoPagoClient client, IOptions<MercadoPagoOptions> options) : IPaymentAccountAuthorizer
{
    private MercadoPagoOptions O => options.Value;

    public bool IsConfigured => O.IsConfigured;

    public string AuthorizationUrl(string state, string codeChallenge) =>
        $"{O.AuthorizationUrl}?client_id={Uri.EscapeDataString(O.ClientId!)}&response_type=code&platform_id=mp&state={Uri.EscapeDataString(state)}"
        + $"&redirect_uri={Uri.EscapeDataString(O.RedirectUri!)}&code_challenge={Uri.EscapeDataString(codeChallenge)}&code_challenge_method=S256";

    public Task<Result<ProviderCredentials>> ExchangeAsync(string code, string codeVerifier, CancellationToken cancellationToken) =>
        TokenAsync(new { client_id = O.ClientId, client_secret = O.ClientSecret, grant_type = "authorization_code", code, redirect_uri = O.RedirectUri, code_verifier = codeVerifier }, cancellationToken);

    public Task<Result<ProviderCredentials>> RefreshAsync(string refreshToken, CancellationToken cancellationToken) =>
        TokenAsync(new { client_id = O.ClientId, client_secret = O.ClientSecret, grant_type = "refresh_token", refresh_token = refreshToken }, cancellationToken);

    private async Task<Result<ProviderCredentials>> TokenAsync(object body, CancellationToken cancellationToken)
    {
        var response = await client.SendAsync(HttpMethod.Post, "/oauth/token", null, null, body, cancellationToken);
        if (response.IsFailure)
        {
            return PaymentAccountErrors.AuthorizationFailed;
        }

        var r = response.Value;
        var access = r.Text("access_token");
        var user = r.Text("user_id");
        if (access is null || user is null)
        {
            return PaymentAccountErrors.AuthorizationFailed;
        }

        var seconds = r.TryGetProperty("expires_in", out var e) && e.TryGetInt64(out var s) ? s : 0;
        var live = !r.TryGetProperty("live_mode", out var l) || l.ValueKind != JsonValueKind.False;
        return new ProviderCredentials(user, r.Text("public_key"), access, r.Text("refresh_token"), TimeSpan.FromSeconds(seconds), live);
    }
}

/// <summary>Pix pela API de Orders, sempre com o acesso da loja dona da cobrança.</summary>
internal sealed class MercadoPagoGateway(MercadoPagoClient client, IPaymentAccountRepository accounts, PaymentSecrets secrets) : IPaymentGateway
{
    public string Name => PaymentProviders.MercadoPago;

    public bool SupportsSimulation => false;

    public async Task<Result<GatewayPix>> CreatePixAsync(Charge charge, GatewayPayer payer, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(payer.Email))
        {
            return PaymentErrors.PayerEmailRequired;
        }

        var amount = Money(charge.Amount);
        var minutes = Math.Max(30, (int)Math.Round((charge.ExpiresAt - charge.CreatedOn).TotalMinutes));
        var names = (payer.Name ?? string.Empty).Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        var document = new string((payer.Document ?? string.Empty).Where(char.IsDigit).ToArray());
        var person = new Dictionary<string, object> { ["email"] = payer.Email.Trim() };
        if (names.Length > 0)
        {
            person["first_name"] = names[0];
        }

        if (names.Length > 1)
        {
            person["last_name"] = names[1];
        }

        if (document.Length is 11 or 14)
        {
            person["identification"] = new { type = document.Length == 11 ? "CPF" : "CNPJ", number = document };
        }

        var body = new
        {
            type = "online",
            processing_mode = "automatic",
            external_reference = Reference(charge),
            total_amount = amount,
            payer = person,
            transactions = new { payments = new[] { new { amount, payment_method = new { id = "pix", type = "bank_transfer" }, expiration_time = $"PT{minutes}M" } } },
        };
        var response = await SendAsync(charge, HttpMethod.Post, "/v1/orders", charge.Id.ToString("D"), body, cancellationToken);
        if (response.IsFailure)
        {
            return response.Error;
        }

        var id = response.Value.Text("id");
        var code = FirstPayment(response.Value) is { } p && p.TryGetProperty("payment_method", out var m) ? m.Text("qr_code") : null;
        return id is null || code is null ? PaymentErrors.ProviderUnavailable : new GatewayPix(id, code);
    }

    public async Task<Result<GatewayChargeState>> QueryAsync(Charge charge, CancellationToken cancellationToken)
    {
        if (charge.ProviderChargeId is null)
        {
            // A criação não terminou: o código nunca chegou ao cliente, então não há o que ter sido pago.
            return new GatewayChargeState(ChargeStatus.Pending, charge.Amount);
        }

        var response = await SendAsync(charge, HttpMethod.Get, $"/v1/orders/{Uri.EscapeDataString(charge.ProviderChargeId)}", null, null, cancellationToken);
        if (response.IsFailure)
        {
            return response.Error;
        }

        var order = response.Value;
        var currency = order.Text("currency_id") ?? order.Text("currency") ?? "BRL";
        if (order.Text("external_reference") != Reference(charge) || currency != "BRL")
        {
            return PaymentErrors.ProviderMismatch;
        }

        var status = (order.Text("status"), order.Text("status_detail")) switch
        {
            ("processed", "accredited") => ChargeStatus.Paid,
            ("canceled" or "failed" or "expired" or "refunded", _) => ChargeStatus.Canceled,
            _ => ChargeStatus.Pending,
        };
        var paid = order.Text("total_paid_amount") ?? order.Text("total_amount");
        return decimal.TryParse(paid, NumberStyles.Number, CultureInfo.InvariantCulture, out var value)
            ? new GatewayChargeState(status, value)
            : PaymentErrors.ProviderMismatch;
    }

    public async Task<Result> CancelAsync(Charge charge, CancellationToken cancellationToken)
    {
        if (charge.ProviderChargeId is null)
        {
            return Result.Success();
        }

        var response = await SendAsync(charge, HttpMethod.Post, $"/v1/orders/{Uri.EscapeDataString(charge.ProviderChargeId)}/cancel", $"{charge.Id:D}-cancel", null, cancellationToken);
        return response.IsFailure ? response.Error : Result.Success();
    }

    private async Task<Result<JsonElement>> SendAsync(Charge charge, HttpMethod method, string path, string? key, object? body, CancellationToken cancellationToken)
    {
        // O repositório só enxerga a conta da empresa atual, e o token só abre com o id dela.
        var account = await accounts.GetAsync(Name, cancellationToken);
        return secrets.Unprotect(account?.AccessTokenCipher, charge.TenantId) is { } token
            ? await client.SendAsync(method, path, token, key, body, cancellationToken)
            : PaymentErrors.NotConnected;
    }

    internal static string Reference(Charge charge) => charge.Id.ToString("N");

    private static string Money(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    private static JsonElement? FirstPayment(JsonElement order) =>
        order.TryGetProperty("transactions", out var t) && t.TryGetProperty("payments", out var p) && p.ValueKind == JsonValueKind.Array && p.GetArrayLength() > 0 ? p[0] : null;
}

internal static class JsonText
{
    /// <summary>Texto ou número como texto; null quando ausente.</summary>
    public static string? Text(this JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var v)
            ? v.ValueKind switch { JsonValueKind.String => v.GetString(), JsonValueKind.Number => v.GetRawText(), _ => null }
            : null;
}

internal sealed class PaymentAccountRepository(PaymentsDbContext db) : IPaymentAccountRepository
{
    public Task<PaymentAccount?> GetAsync(string provider, CancellationToken cancellationToken) => db.Accounts.SingleOrDefaultAsync(a => a.Provider == provider, cancellationToken);

    public Task<PaymentOAuthState?> FindStateAsync(string stateHash, CancellationToken cancellationToken) => db.OAuthStates.SingleOrDefaultAsync(s => s.StateHash == stateHash, cancellationToken);

    public Task<bool> HasOpenChargesAsync(string provider, CancellationToken cancellationToken) =>
        db.Charges.AnyAsync(c => c.Provider == provider && c.Status == ChargeStatus.Pending, cancellationToken);

    public async Task WithLockAsync(Guid accountId, Func<PaymentAccount, Task> work, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var account = await db.Accounts.FromSqlInterpolated($"SELECT a.*, a.xmin FROM payments.payment_accounts a WHERE a.id = {accountId} FOR UPDATE").SingleAsync(cancellationToken);
        await db.Entry(account).ReloadAsync(cancellationToken);
        await work(account);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public void Add(PaymentAccount account) => db.Accounts.Add(account);

    public void Add(PaymentOAuthState state) => db.OAuthStates.Add(state);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
