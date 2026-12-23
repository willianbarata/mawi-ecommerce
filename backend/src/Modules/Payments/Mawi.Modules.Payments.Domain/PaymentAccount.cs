using Mawi.SharedKernel.Domain;
using Mawi.SharedKernel.ValueObjects;

namespace Mawi.Modules.Payments.Domain;

public enum PaymentAccountStatus
{
    Connected,

    /// <summary>A renovação do acesso falhou: ainda funciona até vencer, mas o lojista precisa reconectar.</summary>
    NeedsAttention,
    Disconnected,
}

/// <summary>Conta do lojista no PSP (SPEC-PAY-001): o dinheiro cai direto nela. Tokens sempre cifrados (RN-PAY-06).</summary>
public sealed class PaymentAccount : AggregateRoot<Guid>
{
    private PaymentAccount()
    {
    }

    public PaymentAccount(Guid tenantId, string provider)
        : base(Ids.New(), tenantId)
    {
        Provider = provider;
        Status = PaymentAccountStatus.Disconnected;
    }

    public string Provider { get; private set; } = string.Empty;

    /// <summary>Id do vendedor no PSP.</summary>
    public string? ExternalUserId { get; private set; }

    /// <summary>Chave usada no navegador para o cartão; não é segredo.</summary>
    public string? PublicKey { get; private set; }

    public string? AccessTokenCipher { get; private set; }

    public string? RefreshTokenCipher { get; private set; }

    public DateTimeOffset? TokenExpiresAt { get; private set; }

    public bool LiveMode { get; private set; }

    public PaymentAccountStatus Status { get; private set; }

    public DateTimeOffset? ConnectedAt { get; private set; }

    public void Connect(string externalUserId, string? publicKey, string accessCipher, string? refreshCipher, DateTimeOffset expiresAt, bool liveMode, DateTimeOffset now)
    {
        ExternalUserId = externalUserId;
        PublicKey = publicKey;
        ConnectedAt = now;
        Renew(publicKey, accessCipher, refreshCipher, expiresAt, liveMode);
    }

    public void Renew(string? publicKey, string accessCipher, string? refreshCipher, DateTimeOffset expiresAt, bool liveMode)
    {
        PublicKey = publicKey ?? PublicKey;
        AccessTokenCipher = accessCipher;
        RefreshTokenCipher = refreshCipher;
        TokenExpiresAt = expiresAt;
        LiveMode = liveMode;
        Status = PaymentAccountStatus.Connected;
    }

    public void MarkNeedsAttention()
    {
        if (Status == PaymentAccountStatus.Connected)
        {
            Status = PaymentAccountStatus.NeedsAttention;
        }
    }

    public bool CanCharge(DateTimeOffset now) => Status != PaymentAccountStatus.Disconnected && AccessTokenCipher is not null && TokenExpiresAt > now;

    /// <summary>Some da loja na hora; as credenciais ficam só enquanto houver cobrança a acompanhar (RN-PAY-08).</summary>
    public void Disconnect() => Status = PaymentAccountStatus.Disconnected;

    public void EraseCredentials()
    {
        AccessTokenCipher = null;
        RefreshTokenCipher = null;
        TokenExpiresAt = null;
        PublicKey = null;
    }
}

/// <summary>Pedido de autorização em andamento: vale uma vez, por 10 minutos, para quem o iniciou (RN-PAY-05).</summary>
public sealed class PaymentOAuthState : AggregateRoot<Guid>
{
    public static readonly TimeSpan Validity = TimeSpan.FromMinutes(10);

    private PaymentOAuthState()
    {
    }

    public PaymentOAuthState(Guid tenantId, Guid userId, string stateHash, string verifierCipher, DateTimeOffset now)
        : base(Ids.New(), tenantId)
    {
        UserId = userId;
        StateHash = stateHash;
        VerifierCipher = verifierCipher;
        ExpiresAt = now + Validity;
    }

    public Guid UserId { get; private set; }

    public string StateHash { get; private set; } = string.Empty;

    public string VerifierCipher { get; private set; } = string.Empty;

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? UsedAt { get; private set; }

    public bool TryUse(Guid userId, DateTimeOffset now)
    {
        if (UsedAt is not null || now >= ExpiresAt || UserId != userId)
        {
            return false;
        }

        UsedAt = now;
        return true;
    }
}

/// <summary>
/// Índice global "cobrança → empresa" (sem RLS, ADR-008): o webhook chega sem login e só assim se descobre a empresa.
/// Guarda apenas os dois ids; quem confirma o pagamento é a consulta ao PSP com a conta daquela empresa (RN-PAY-09).
/// </summary>
[TenantExempt]
public sealed class ChargeIndex
{
    private ChargeIndex()
    {
    }

    public ChargeIndex(Guid chargeId, Guid tenantId)
    {
        ChargeId = chargeId;
        TenantId = tenantId;
    }

    public Guid ChargeId { get; private set; }

    public Guid TenantId { get; private set; }
}
