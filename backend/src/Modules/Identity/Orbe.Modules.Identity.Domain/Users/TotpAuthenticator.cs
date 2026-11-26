using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Orbe.Modules.Identity.Domain.Users;

/// <summary>
/// Algoritmo TOTP RFC 6238 (HMAC-SHA1, 6 dígitos, passo de 30 s) e codificação Base32 RFC 4648.
/// Compatível com Google Authenticator, Microsoft Authenticator, Authy e 1Password.
/// </summary>
public static class TotpAuthenticator
{
    public const int Digits = 6;
    public const int PeriodSeconds = 30;
    public const int SecretLengthBytes = 20;
    private const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    /// <summary>Gera um segredo aleatório de 160 bits codificado em Base32 (32 caracteres).</summary>
    public static string GenerateSecret() => EncodeBase32(RandomNumberGenerator.GetBytes(SecretLengthBytes));

    /// <summary>Monta a URI otpauth://totp/... para leitura por QR Code nos aplicativos autenticadores.</summary>
    public static string BuildOtpAuthUri(string issuer, string accountName, string base32Secret)
    {
        var safeIssuer = Uri.EscapeDataString(issuer.Trim());
        var safeAccount = Uri.EscapeDataString(accountName.Trim());
        return $"otpauth://totp/{safeIssuer}:{safeAccount}?secret={base32Secret}&issuer={safeIssuer}&algorithm=SHA1&digits={Digits}&period={PeriodSeconds}";
    }

    /// <summary>Calcula o código TOTP de 6 dígitos para o instante informado.</summary>
    public static string ComputeCode(string base32Secret, DateTimeOffset timestamp) =>
        ComputeCodeForStep(DecodeBase32(base32Secret), GetTimeStep(timestamp));

    /// <summary>
    /// Verifica um código TOTP de 6 dígitos aceitando uma janela de tolerância de relógio (padrão ±1 passo = ±30s).
    /// </summary>
    public static bool VerifyCode(string? base32Secret, string? code, DateTimeOffset timestamp, int allowedDriftSteps = 1)
    {
        if (string.IsNullOrWhiteSpace(base32Secret) || string.IsNullOrWhiteSpace(code))
        {
            return false;
        }

        var normalizedCode = code.Trim().Replace(" ", string.Empty, StringComparison.Ordinal).Replace("-", string.Empty, StringComparison.Ordinal);
        if (normalizedCode.Length != Digits || !normalizedCode.All(char.IsAsciiDigit))
        {
            return false;
        }

        byte[] key;
        try
        {
            key = DecodeBase32(base32Secret);
        }
        catch (FormatException)
        {
            return false;
        }

        if (key.Length == 0)
        {
            return false;
        }

        var currentStep = GetTimeStep(timestamp);
        var codeBytes = Encoding.ASCII.GetBytes(normalizedCode);
        for (var offset = -allowedDriftSteps; offset <= allowedDriftSteps; offset++)
        {
            var candidate = ComputeCodeForStep(key, currentStep + offset);
            if (CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(candidate), codeBytes))
            {
                return true;
            }
        }

        return false;
    }

    public static long GetTimeStep(DateTimeOffset timestamp) => timestamp.ToUnixTimeSeconds() / PeriodSeconds;

    public static string EncodeBase32(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty)
        {
            return string.Empty;
        }

        var outputLength = ((data.Length * 8) + 4) / 5;
        var sb = new StringBuilder(outputLength);
        var buffer = 0;
        var bitsLeft = 0;

        foreach (var b in data)
        {
            buffer = (buffer << 8) | b;
            bitsLeft += 8;
            while (bitsLeft >= 5)
            {
                var index = (buffer >> (bitsLeft - 5)) & 0x1F;
                bitsLeft -= 5;
                sb.Append(Base32Alphabet[index]);
            }
        }

        if (bitsLeft > 0)
        {
            var index = (buffer << (5 - bitsLeft)) & 0x1F;
            sb.Append(Base32Alphabet[index]);
        }

        return sb.ToString();
    }

    public static byte[] DecodeBase32(string base32)
    {
        if (string.IsNullOrWhiteSpace(base32))
        {
            return [];
        }

        var clean = base32.Trim().TrimEnd('=').ToUpperInvariant();
        var output = new List<byte>((clean.Length * 5) / 8);
        var buffer = 0;
        var bitsLeft = 0;

        foreach (var c in clean)
        {
            if (c is ' ' or '-')
            {
                continue;
            }

            var val = Base32Alphabet.IndexOf(c, StringComparison.Ordinal);
            if (val < 0)
            {
                throw new FormatException($"Caractere Base32 inválido: '{c}'.");
            }

            buffer = (buffer << 5) | val;
            bitsLeft += 5;
            if (bitsLeft >= 8)
            {
                output.Add((byte)((buffer >> (bitsLeft - 8)) & 0xFF));
                bitsLeft -= 8;
            }
        }

        return [.. output];
    }

    private static string ComputeCodeForStep(byte[] key, long step)
    {
        Span<byte> counter = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, step);

        Span<byte> hash = stackalloc byte[20];
        HMACSHA1.HashData(key, counter, hash);

        var offset = hash[^1] & 0x0F;
        var binaryCode =
            ((hash[offset] & 0x7F) << 24) |
            ((hash[offset + 1] & 0xFF) << 16) |
            ((hash[offset + 2] & 0xFF) << 8) |
            (hash[offset + 3] & 0xFF);

        var otp = binaryCode % 1_000_000;
        return otp.ToString("D6", CultureInfo.InvariantCulture);
    }
}
