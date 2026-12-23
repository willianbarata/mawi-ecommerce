using System.Globalization;
using System.Text;
using Mawi.SharedKernel.Domain;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.ValueObjects;

namespace Mawi.Modules.Payments.Domain;

public enum ChargeStatus
{
    Pending,
    Paid,
    Expired,
    Canceled,
}

/// <summary>
/// Cobrança (docs/20 §20.8). Confirmada só pelo PSP (webhook verificado ou consulta — RN-PAY-01),
/// nunca pelo navegador. Confirmação repetida é ignorada (RN-PAY-02).
/// </summary>
public sealed class Charge : AggregateRoot<Guid>
{
    private Charge()
    {
    }

    private Charge(Guid tenantId, Guid orderId, string method, decimal amount, string provider, DateTimeOffset now, TimeSpan validity)
        : base(Ids.New(), tenantId)
    {
        OrderId = orderId;
        Method = method;
        Amount = amount;
        Provider = provider;
        CreatedOn = now;
        ExpiresAt = now.Add(validity);
        TxId = Id.ToString("N")[..25];
    }

    public Guid OrderId { get; private set; }

    public string Method { get; private set; } = "Pix";

    public decimal Amount { get; private set; }

    public ChargeStatus Status { get; private set; }

    /// <summary>PSP que emitiu (ex.: "simulated", "asaas").</summary>
    public string Provider { get; private set; } = string.Empty;

    public string? ProviderChargeId { get; private set; }

    /// <summary>Identificador da transação Pix (até 25 caracteres alfanuméricos).</summary>
    public string TxId { get; private set; } = string.Empty;

    /// <summary>Pix copia e cola (BR Code).</summary>
    public string? PixCode { get; private set; }

    public DateTimeOffset CreatedOn { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? PaidAt { get; private set; }

    public static Result<Charge> CreatePix(Guid tenantId, Guid orderId, decimal amount, string provider, DateTimeOffset now, TimeSpan validity)
    {
        if (amount <= 0 || decimal.Round(amount, 2) != amount)
        {
            return PaymentErrors.InvalidAmount;
        }

        return new Charge(tenantId, orderId, "Pix", amount, provider, now, validity);
    }

    public void Issued(string providerChargeId, string pixCode)
    {
        ProviderChargeId = providerChargeId;
        PixCode = pixCode;
    }

    /// <summary>true = acabou de ser paga (registrar no pedido); false = já estava paga (webhook repetido).</summary>
    public Result<bool> ConfirmPaid(DateTimeOffset at)
    {
        if (Status == ChargeStatus.Paid)
        {
            return false;
        }

        if (Status == ChargeStatus.Canceled)
        {
            return PaymentErrors.NotPending;
        }

        // Pago depois de vencer ainda vale: o dinheiro entrou.
        Status = ChargeStatus.Paid;
        PaidAt = at;
        Raise(new ChargePaid(Id, OrderId, Method, Amount));
        return true;
    }

    /// <summary>Encerra a cobrança não paga, depois de o PSP confirmar que ela não vale mais (RN-PAY-13).</summary>
    public bool Close()
    {
        if (Status != ChargeStatus.Pending)
        {
            return false;
        }

        Status = ChargeStatus.Expired;
        return true;
    }
}

public sealed record ChargePaid(Guid ChargeId, Guid OrderId, string Method, decimal Amount) : DomainEvent;

public static class PaymentErrors
{
    public static readonly Error NotFound = Error.NotFound("payments.charge_not_found", "Cobrança não encontrada.");
    public static readonly Error InvalidAmount = Error.Validation("payments.invalid_amount", "Valor da cobrança inválido.");
    public static readonly Error NotPending = Error.Conflict("payments.charge_not_pending", "Esta cobrança não está mais pendente.");
    public static readonly Error NothingToCharge = Error.Conflict("payments.nothing_to_charge", "Este pedido não tem valor a receber.");
    public static readonly Error NotConnected = Error.Conflict("payments.not_connected", "Esta loja ainda não recebe pagamentos online.");
    public static readonly Error ProviderUnavailable = Error.Failure("payments.provider_unavailable", "O meio de pagamento está indisponível. Tente de novo em instantes.");
    public static readonly Error ProviderRejected = Error.Conflict("payments.provider_rejected", "O Mercado Pago não aceitou esta cobrança. Confira os dados e tente de novo.");
    public static readonly Error AlreadyIssuing = Error.Conflict("payments.already_issuing", "O Pix deste pedido já está sendo gerado. Tente de novo em instantes.");
    public static readonly Error PayerEmailRequired = Error.Validation("payments.payer_email_required", "Informe o e-mail para pagar online.");
    public static readonly Error ProviderMismatch = Error.Failure("payments.provider_mismatch", "O pagamento não confere com a cobrança.");
    public static readonly Error SimulationDisabled = Error.Forbidden("payments.simulation_disabled", "Simulação de pagamento só existe no PSP de testes.");
}

/// <summary>
/// BR Code do Pix (Manual de Padrões para Iniciação do Pix, Bacen): campos EMV "ID + tamanho + valor"
/// e CRC16-CCITT (0x1021, início 0xFFFF) no fim. É o texto do "copia e cola" e o conteúdo do QR Code.
/// </summary>
public static class PixBrCode
{
    public static string Build(string pixKey, string merchantName, string merchantCity, decimal amount, string txId)
    {
        var account = Field("00", "br.gov.bcb.pix") + Field("01", pixKey);
        var payload = new StringBuilder()
            .Append(Field("00", "01"))
            .Append(Field("26", account))
            .Append(Field("52", "0000"))
            .Append(Field("53", "986"))
            .Append(Field("54", amount.ToString("0.00", CultureInfo.InvariantCulture)))
            .Append(Field("58", "BR"))
            .Append(Field("59", Clean(merchantName, 25)))
            .Append(Field("60", Clean(merchantCity, 15)))
            .Append(Field("62", Field("05", Clean(txId, 25).Replace(" ", string.Empty, StringComparison.Ordinal))))
            .Append("6304")
            .ToString();
        return payload + Crc16(payload);
    }

    /// <summary>CRC16/CCITT-FALSE em hexadecimal maiúsculo (4 dígitos).</summary>
    public static string Crc16(string payload)
    {
        ushort crc = 0xFFFF;
        foreach (var b in Encoding.UTF8.GetBytes(payload))
        {
            crc ^= (ushort)(b << 8);
            for (var i = 0; i < 8; i++)
            {
                crc = (crc & 0x8000) != 0 ? (ushort)((crc << 1) ^ 0x1021) : (ushort)(crc << 1);
            }
        }

        return crc.ToString("X4", CultureInfo.InvariantCulture);
    }

    private static string Field(string id, string value) => $"{id}{value.Length:D2}{value}";

    /// <summary>Sem acento e maiúsculo, como os bancos exibem; cortado no limite do campo.</summary>
    private static string Clean(string value, int max)
    {
        var plain = Normalize.RemoveDiacritics(value).ToUpperInvariant();
        var only = new string(plain.Where(c => char.IsLetterOrDigit(c) || c == ' ').ToArray()).Trim();
        return only.Length <= max ? only : only[..max];
    }
}
