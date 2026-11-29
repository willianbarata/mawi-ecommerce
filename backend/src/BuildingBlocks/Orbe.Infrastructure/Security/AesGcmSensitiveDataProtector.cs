using System.Security.Cryptography;
using System.Text;
using Orbe.Application.Abstractions;

namespace Orbe.Infrastructure.Security;

/// <summary>
/// AES-256-GCM com nonce aleatório de 96 bits por valor. Formato: <c>v1.</c> + base64url(nonce ‖ tag ‖ cifrado).
/// O contexto (ex.: id da empresa) entra como dado associado: autenticado, mas não cifrado. O prefixo de versão
/// permite trocar a chave depois (rotação) sem perder o que já foi gravado.
/// </summary>
public sealed class AesGcmSensitiveDataProtector : ISensitiveDataProtector
{
    public const string ConfigurationKey = "Security:DataEncryptionKey";

    /// <summary>Chave só de desenvolvimento (a mesma do appsettings.json): recusada em produção.</summary>
    public const string DevelopmentKey = "ZGV2LW9ubHktZGF0YS1rZXktY2hhbmdlLW1lLTAxMjM=";

    private const string Version = "v1.";
    private const int NonceSize = 12;
    private const int TagSize = 16;

    private readonly byte[] _key;

    public AesGcmSensitiveDataProtector(byte[] key)
    {
        if (key.Length != 32)
        {
            throw new InvalidOperationException($"{ConfigurationKey} deve ter 32 bytes (base64).");
        }

        _key = key;
    }

    /// <summary>Lê a chave da configuração; em produção exige uma chave própria (nunca a de desenvolvimento).</summary>
    public static AesGcmSensitiveDataProtector FromConfiguration(string? base64Key, bool isProduction)
    {
        if (string.IsNullOrWhiteSpace(base64Key))
        {
            throw new InvalidOperationException($"Configure {ConfigurationKey} (32 bytes em base64).");
        }

        if (isProduction && base64Key == DevelopmentKey)
        {
            throw new InvalidOperationException($"{ConfigurationKey} de desenvolvimento não pode ser usada em produção.");
        }

        byte[] key;
        try
        {
            key = Convert.FromBase64String(base64Key);
        }
        catch (FormatException)
        {
            throw new InvalidOperationException($"{ConfigurationKey} deve estar em base64.");
        }

        return new AesGcmSensitiveDataProtector(key);
    }

    public string Protect(string plaintext, string context)
    {
        var plain = Encoding.UTF8.GetBytes(plaintext);
        var payload = new byte[NonceSize + TagSize + plain.Length];
        var nonce = payload.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(_key, TagSize);
        aes.Encrypt(nonce, plain, payload.AsSpan(NonceSize + TagSize), payload.AsSpan(NonceSize, TagSize), Encoding.UTF8.GetBytes(context));
        return Version + Convert.ToBase64String(payload).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public string? Unprotect(string protectedValue, string context)
    {
        if (string.IsNullOrEmpty(protectedValue) || !protectedValue.StartsWith(Version, StringComparison.Ordinal))
        {
            return null;
        }

        try
        {
            var body = protectedValue[Version.Length..].Replace('-', '+').Replace('_', '/');
            var payload = Convert.FromBase64String(body.PadRight(body.Length + ((4 - (body.Length % 4)) % 4), '='));
            if (payload.Length < NonceSize + TagSize)
            {
                return null;
            }

            var plain = new byte[payload.Length - NonceSize - TagSize];
            using var aes = new AesGcm(_key, TagSize);
            aes.Decrypt(payload.AsSpan(0, NonceSize), payload.AsSpan(NonceSize + TagSize), payload.AsSpan(NonceSize, TagSize), plain, Encoding.UTF8.GetBytes(context));
            return Encoding.UTF8.GetString(plain);
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            return null;
        }
    }
}
