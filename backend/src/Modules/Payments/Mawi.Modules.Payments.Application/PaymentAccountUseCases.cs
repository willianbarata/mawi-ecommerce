using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using Mawi.Application.Abstractions;
using Mawi.Application.Messaging;
using Mawi.Modules.Payments.Domain;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.Time;

namespace Mawi.Modules.Payments.Application;

public static class PaymentProviders
{
    public const string MercadoPago = "mercadopago";
}

public sealed record ProviderCredentials(string UserId, string? PublicKey, string AccessToken, string? RefreshToken, TimeSpan ValidFor, bool LiveMode);

/// <summary>Autorização da conta do lojista no PSP (OAuth com PKCE).</summary>
public interface IPaymentAccountAuthorizer
{
    /// <summary>false = a plataforma ainda não configurou a aplicação no PSP.</summary>
    bool IsConfigured { get; }

    string AuthorizationUrl(string state, string codeChallenge);

    Task<Result<ProviderCredentials>> ExchangeAsync(string code, string codeVerifier, CancellationToken cancellationToken);

    Task<Result<ProviderCredentials>> RefreshAsync(string refreshToken, CancellationToken cancellationToken);
}

public interface IPaymentAccountRepository
{
    Task<PaymentAccount?> GetAsync(string provider, CancellationToken cancellationToken);

    Task<PaymentOAuthState?> FindStateAsync(string stateHash, CancellationToken cancellationToken);

    Task<bool> HasOpenChargesAsync(string provider, CancellationToken cancellationToken);

    /// <summary>Executa com a conta travada e recarregada: o código de renovação do PSP só pode ser usado uma vez.</summary>
    Task WithLockAsync(Guid accountId, Func<PaymentAccount, Task> work, CancellationToken cancellationToken);

    void Add(PaymentAccount account);

    void Add(PaymentOAuthState state);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

/// <summary>Cifra os tokens presos à empresa: o valor copiado para outra empresa não abre (CA-PAY-27).</summary>
public sealed class PaymentSecrets(ISensitiveDataProtector protector)
{
    public string Protect(string value, Guid tenantId) => protector.Protect(value, Context(tenantId));

    public string? Unprotect(string? cipher, Guid tenantId) => cipher is null ? null : protector.Unprotect(cipher, Context(tenantId));

    private static string Context(Guid tenantId) => $"payments:{tenantId:N}";
}

public static class PaymentAccountErrors
{
    public static readonly Error NotConfigured = Error.Conflict("payments.provider_not_configured", "A conexão com o Mercado Pago ainda não foi liberada nesta plataforma.");
    public static readonly Error InvalidState = Error.Validation("payments.oauth_state_invalid", "Esta autorização venceu ou já foi usada. Clique em Conectar de novo.");
    public static readonly Error AuthorizationFailed = Error.Conflict("payments.oauth_failed", "O Mercado Pago não confirmou a autorização. Tente conectar de novo.");
}

public sealed record PaymentAccountDto(string Provider, bool Available, string Status, string? AccountId, bool LiveMode, DateTimeOffset? ConnectedAt, DateTimeOffset? TokenExpiresAt);

public sealed record GetPaymentAccountQuery : IQuery<PaymentAccountDto>;

internal sealed class GetPaymentAccountHandler(IPaymentAccountRepository accounts, IPaymentAccountAuthorizer authorizer) : IQueryHandler<GetPaymentAccountQuery, PaymentAccountDto>
{
    public async Task<Result<PaymentAccountDto>> Handle(GetPaymentAccountQuery r, CancellationToken cancellationToken) =>
        ToDto(await accounts.GetAsync(PaymentProviders.MercadoPago, cancellationToken), authorizer);

    internal static PaymentAccountDto ToDto(PaymentAccount? a, IPaymentAccountAuthorizer authorizer) =>
        a is null || a.Status == PaymentAccountStatus.Disconnected
            ? new(PaymentProviders.MercadoPago, authorizer.IsConfigured, nameof(PaymentAccountStatus.Disconnected), null, false, null, null)
            : new(a.Provider, authorizer.IsConfigured, a.Status.ToString(), a.ExternalUserId, a.LiveMode, a.ConnectedAt, a.TokenExpiresAt);
}

public sealed record PaymentAuthorizationDto(string Url);

public sealed record StartPaymentAuthorizationCommand : ICommand<PaymentAuthorizationDto>;

internal sealed class StartPaymentAuthorizationHandler(ITenantContext tenant, ICurrentUser user, IClock clock, IPaymentAccountRepository accounts, IPaymentAccountAuthorizer authorizer, PaymentSecrets secrets)
    : ICommandHandler<StartPaymentAuthorizationCommand, PaymentAuthorizationDto>
{
    public async Task<Result<PaymentAuthorizationDto>> Handle(StartPaymentAuthorizationCommand r, CancellationToken cancellationToken)
    {
        if (!authorizer.IsConfigured)
        {
            return PaymentAccountErrors.NotConfigured;
        }

        if (user.UserId is not { } userId)
        {
            return PaymentAccountErrors.InvalidState;
        }

        var tenantId = tenant.RequireTenantId();
        var state = RandomToken();
        var verifier = RandomToken();
        accounts.Add(new PaymentOAuthState(tenantId, userId, Hash(state), secrets.Protect(verifier, tenantId), clock.UtcNow));
        await accounts.SaveChangesAsync(cancellationToken);
        return new PaymentAuthorizationDto(authorizer.AuthorizationUrl(state, Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)))));
    }

    /// <summary>43 caracteres aleatórios: serve de estado e de verificador do PKCE (RFC 7636).</summary>
    private static string RandomToken() => Base64Url(RandomNumberGenerator.GetBytes(32));

    private static string Base64Url(byte[] value) => Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    internal static string Hash(string state) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(state)));
}

public sealed record ConnectPaymentAccountCommand(string Code, string State) : ICommand<PaymentAccountDto>;

internal sealed class ConnectPaymentAccountHandler(
    ITenantContext tenant, ICurrentUser user, IClock clock, IPaymentAccountRepository accounts, IPaymentAccountAuthorizer authorizer, PaymentSecrets secrets, IAuditLog audit)
    : ICommandHandler<ConnectPaymentAccountCommand, PaymentAccountDto>
{
    public async Task<Result<PaymentAccountDto>> Handle(ConnectPaymentAccountCommand r, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(r.Code) || string.IsNullOrWhiteSpace(r.State))
        {
            return PaymentAccountErrors.InvalidState;
        }

        var tenantId = tenant.RequireTenantId();
        var now = clock.UtcNow;
        var state = await accounts.FindStateAsync(StartPaymentAuthorizationHandler.Hash(r.State), cancellationToken);
        if (state is null || user.UserId is not { } userId || !state.TryUse(userId, now) || secrets.Unprotect(state.VerifierCipher, tenantId) is not { } verifier)
        {
            return PaymentAccountErrors.InvalidState;
        }

        // Gasta o estado antes da chamada: a mesma autorização nunca é tentada duas vezes.
        await accounts.SaveChangesAsync(cancellationToken);

        var exchanged = await authorizer.ExchangeAsync(r.Code, verifier, cancellationToken);
        if (exchanged.IsFailure)
        {
            return exchanged.Error;
        }

        var account = await accounts.GetAsync(PaymentProviders.MercadoPago, cancellationToken);
        if (account is null)
        {
            account = new PaymentAccount(tenantId, PaymentProviders.MercadoPago);
            accounts.Add(account);
        }

        var c = exchanged.Value;
        account.Connect(c.UserId, c.PublicKey, secrets.Protect(c.AccessToken, tenantId), c.RefreshToken is null ? null : secrets.Protect(c.RefreshToken, tenantId), now + c.ValidFor, c.LiveMode, now);
        await accounts.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync("payments.account.connected", "PaymentAccount", account.Id.ToString(), $"Mercado Pago conectado (conta {c.UserId}).", null, cancellationToken);
        return GetPaymentAccountHandler.ToDto(account, authorizer);
    }
}

public sealed record DisconnectPaymentAccountCommand : ICommand<PaymentAccountDto>;

internal sealed class DisconnectPaymentAccountHandler(IPaymentAccountRepository accounts, IPaymentAccountAuthorizer authorizer, IAuditLog audit)
    : ICommandHandler<DisconnectPaymentAccountCommand, PaymentAccountDto>
{
    public async Task<Result<PaymentAccountDto>> Handle(DisconnectPaymentAccountCommand r, CancellationToken cancellationToken)
    {
        var account = await accounts.GetAsync(PaymentProviders.MercadoPago, cancellationToken);
        if (account is not null && account.Status != PaymentAccountStatus.Disconnected)
        {
            account.Disconnect();
            if (!await accounts.HasOpenChargesAsync(PaymentProviders.MercadoPago, cancellationToken))
            {
                account.EraseCredentials();
            }

            await accounts.SaveChangesAsync(cancellationToken);
            await audit.RecordAsync("payments.account.disconnected", "PaymentAccount", account.Id.ToString(), "Mercado Pago desconectado.", null, cancellationToken);
        }

        return GetPaymentAccountHandler.ToDto(account, authorizer);
    }
}

public sealed record MaintainPaymentAccountCommand : ICommand<bool>;

/// <summary>Renova o acesso 30 dias antes de vencer e apaga credenciais de contas desconectadas (RN-PAY-06 e 08).</summary>
internal sealed class MaintainPaymentAccountHandler(
    ITenantContext tenant, IClock clock, IPaymentAccountRepository accounts, IPaymentAccountAuthorizer authorizer, PaymentSecrets secrets, ILogger<MaintainPaymentAccountHandler> logger)
    : ICommandHandler<MaintainPaymentAccountCommand, bool>
{
    private static readonly TimeSpan RenewBefore = TimeSpan.FromDays(30);

    public async Task<Result<bool>> Handle(MaintainPaymentAccountCommand r, CancellationToken cancellationToken)
    {
        var current = await accounts.GetAsync(PaymentProviders.MercadoPago, cancellationToken);
        if (current?.AccessTokenCipher is null)
        {
            return false;
        }

        if (current.Status == PaymentAccountStatus.Disconnected)
        {
            if (!await accounts.HasOpenChargesAsync(PaymentProviders.MercadoPago, cancellationToken))
            {
                current.EraseCredentials();
                await accounts.SaveChangesAsync(cancellationToken);
            }

            return false;
        }

        if (!Due(current))
        {
            return false;
        }

        var renewed = false;
        await accounts.WithLockAsync(current.Id, async account =>
        {
            if (!Due(account) || account.Status == PaymentAccountStatus.Disconnected)
            {
                return;
            }

            var tenantId = tenant.RequireTenantId();
            var refresh = secrets.Unprotect(account.RefreshTokenCipher, tenantId);
            var result = refresh is null ? PaymentAccountErrors.AuthorizationFailed : await authorizer.RefreshAsync(refresh, cancellationToken);
            if (result.IsFailure)
            {
                logger.LogError("Renovação do Mercado Pago falhou para a empresa {TenantId}: {Error}.", tenantId, result.Error.Code);
                account.MarkNeedsAttention();
                return;
            }

            var c = result.Value;
            account.Renew(c.PublicKey, secrets.Protect(c.AccessToken, tenantId), c.RefreshToken is null ? null : secrets.Protect(c.RefreshToken, tenantId), clock.UtcNow + c.ValidFor, c.LiveMode);
            renewed = true;
        }, cancellationToken);
        return renewed;
    }

    private bool Due(PaymentAccount a) => a.TokenExpiresAt is { } at && at - clock.UtcNow <= RenewBefore;
}

internal sealed class MaintainPaymentAccountRoutine(IDispatcher dispatcher) : ITenantRoutine
{
    public string Name => "payments.account";

    public TimeSpan Interval => TimeSpan.FromHours(24);

    public async Task RunAsync(CancellationToken cancellationToken) => await dispatcher.Send(new MaintainPaymentAccountCommand(), cancellationToken);
}
