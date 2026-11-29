namespace Orbe.Application.Abstractions;

/// <summary>
/// Criptografia de dados sensíveis em coluna (docs/10 — segurança: AES-GCM, chave por ambiente): dados de saúde,
/// anamnese, evolução de atendimento. O texto cifrado fica amarrado a um contexto (ex.: o id da empresa): copiado
/// para outra empresa ou adulterado, não decifra.
/// </summary>
public interface ISensitiveDataProtector
{
    string Protect(string plaintext, string context);

    /// <summary>Texto original, ou null quando não decifra (chave errada, valor adulterado ou outro contexto).</summary>
    string? Unprotect(string protectedValue, string context);
}
