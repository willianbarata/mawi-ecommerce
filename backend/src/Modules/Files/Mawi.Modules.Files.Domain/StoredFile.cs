using Mawi.SharedKernel.Domain;
using Mawi.SharedKernel.Results;

namespace Mawi.Modules.Files.Domain;

public enum FileStatus
{
    Pending = 0,
    Ready = 1,
}

/// <summary>Regra por finalidade: tipos aceitos, tamanho máximo e se gera as versões WebP.</summary>
/// <summary>Regras por finalidade; <paramref name="ReadPermission"/> restringe quem abre/apaga (ex.: fotos clínicas).</summary>
public sealed record FilePolicy(string Purpose, IReadOnlyList<string> ContentTypes, long MaxBytes, bool ProcessImage, string? ReadPermission = null, bool IsPublic = false);

/// <summary>Tipos permitidos por contexto (docs/20 §20.12).</summary>
public static class FilePolicies
{
    public const long MB = 1024 * 1024;

    private static readonly string[] Images = ["image/jpeg", "image/png", "image/webp", "image/gif"];

    public static readonly IReadOnlyDictionary<string, FilePolicy> All = new Dictionary<string, FilePolicy>
    {
        ["catalog_image"] = new("catalog_image", Images, 10 * MB, true),
        // Logo e ícone da aba: aparecem na loja, então qualquer visitante abre.
        ["logo"] = new("logo", Images, 5 * MB, true, IsPublic: true),
        ["avatar"] = new("avatar", Images, 2 * MB, true),
        ["attachment"] = new("attachment", [.. Images, "application/pdf"], 20 * MB, false),
        ["document"] = new("document", ["application/pdf", "application/xml", "text/xml"], 10 * MB, false),

        // Fotos antes/depois da evolução (F9-BE-10): dado sensível — só quem lê fichas abre ou apaga.
        ["clinical_photo"] = new("clinical_photo", Images, 10 * MB, true, "scheduling.records.read"),

        // Fotos e assinaturas dos checklists da OS (F10-BE-03): só quem vê OS abre.
        ["service_order_photo"] = new("service_order_photo", Images, 10 * MB, true, "serviceorders.orders.read"),
    };

    public static Result<FilePolicy> For(string? purpose) =>
        purpose is not null && All.TryGetValue(purpose.Trim().ToLowerInvariant(), out var policy) ? policy : FileErrors.UnknownPurpose;

    /// <summary>Confere a assinatura do arquivo (não confia na extensão nem no Content-Type do navegador).</summary>
    public static string? DetectContentType(ReadOnlySpan<byte> head)
    {
        if (head.Length >= 3 && head[0] == 0xFF && head[1] == 0xD8 && head[2] == 0xFF)
        {
            return "image/jpeg";
        }

        if (head.Length >= 8 && head[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
        {
            return "image/png";
        }

        if (head.Length >= 12 && head[..4].SequenceEqual("RIFF"u8) && head[8..12].SequenceEqual("WEBP"u8))
        {
            return "image/webp";
        }

        if (head.Length >= 4 && head[..4].SequenceEqual("GIF8"u8))
        {
            return "image/gif";
        }

        if (head.Length >= 5 && head[..5].SequenceEqual("%PDF-"u8))
        {
            return "application/pdf";
        }

        var start = head.Length >= 3 && head[0] == 0xEF && head[1] == 0xBB && head[2] == 0xBF ? 3 : 0;
        return head.Length > start && head[start] == (byte)'<' ? "application/xml" : null;
    }
}

/// <summary>Versão gerada (thumb 200, médio 600, grande 1200 — RN-CAT-05).</summary>
public sealed record FileVariant(string Name, string Key, int Width, int Height, long Bytes);

/// <summary>Arquivo do tenant. A chave no storage sempre começa por <c>{tenantId}/</c>.</summary>
public sealed class StoredFile : AggregateRoot<Guid>
{
    private List<FileVariant> _variants = [];

    private StoredFile()
    {
    }

    private StoredFile(Guid tenantId, string purpose, string fileName, string contentType, long declaredBytes, Guid? uploadedBy)
        : base(Ids.New(), tenantId)
    {
        Purpose = purpose;
        FileName = fileName;
        ContentType = contentType;
        Bytes = declaredBytes;
        UploadedBy = uploadedBy;
        Status = FileStatus.Pending;
        Key = $"{tenantId}/files/{Id}/original{Extension(contentType)}";
    }

    public string Purpose { get; private set; } = string.Empty;

    public string FileName { get; private set; } = string.Empty;

    public string ContentType { get; private set; } = string.Empty;

    public long Bytes { get; private set; }

    public string Key { get; private set; } = string.Empty;

    public FileStatus Status { get; private set; }

    public int? Width { get; private set; }

    public int? Height { get; private set; }

    public Guid? UploadedBy { get; private set; }

    public IReadOnlyList<FileVariant> Variants => _variants;

    public long TotalBytes => Bytes + _variants.Sum(v => v.Bytes);

    public static Result<StoredFile> Start(Guid tenantId, FilePolicy policy, string? fileName, string? contentType, long declaredBytes, Guid? uploadedBy)
    {
        var type = contentType?.Split(';')[0].Trim().ToLowerInvariant() ?? string.Empty;
        if (!policy.ContentTypes.Contains(type))
        {
            return FileErrors.TypeNotAllowed(policy);
        }

        if (declaredBytes <= 0 || declaredBytes > policy.MaxBytes)
        {
            return FileErrors.TooLarge(policy);
        }

        var name = Path.GetFileName(fileName ?? string.Empty).Trim();
        name = name.Length == 0 ? "arquivo" : name.Length > 200 ? name[^200..] : name;
        return new StoredFile(tenantId, policy.Purpose, name, type, declaredBytes, uploadedBy);
    }

    public string VariantKey(string name) => $"{TenantId}/files/{Id}/{name}.webp";

    public Result MarkReady(long actualBytes, string detectedType, int? width, int? height, IEnumerable<FileVariant> variants)
    {
        if (Status == FileStatus.Ready)
        {
            return FileErrors.AlreadyCompleted;
        }

        Bytes = actualBytes;
        ContentType = detectedType;
        Width = width;
        Height = height;
        _variants = variants.ToList();
        Status = FileStatus.Ready;
        return Result.Success();
    }

    public IEnumerable<string> AllKeys() => _variants.Select(v => v.Key).Prepend(Key);

    private static string Extension(string contentType) => contentType switch
    {
        "image/jpeg" => ".jpg",
        "image/png" => ".png",
        "image/webp" => ".webp",
        "image/gif" => ".gif",
        "application/pdf" => ".pdf",
        "application/xml" or "text/xml" => ".xml",
        _ => string.Empty,
    };
}

public static class FileErrors
{
    public static readonly Error UnknownPurpose = Error.Validation("files.unknown_purpose", "Finalidade do arquivo desconhecida.");
    public static readonly Error NotFound = Error.NotFound("files.not_found", "Arquivo não encontrado.");
    public static readonly Error NotUploaded = Error.Validation("files.not_uploaded", "O arquivo ainda não foi enviado ao armazenamento.");
    public static readonly Error AlreadyCompleted = Error.Conflict("files.already_completed", "Este envio já foi concluído.");
    public static readonly Error ContentMismatch = Error.Validation("files.content_mismatch", "O conteúdo do arquivo não corresponde a um tipo permitido.");
    public static readonly Error InvalidImage = Error.Validation("files.invalid_image", "Não foi possível ler a imagem. Envie JPG, PNG, WebP ou GIF.");
    public static readonly Error QuotaExceeded = Error.Conflict("files.quota_exceeded", "O espaço de arquivos do seu plano acabou. Apague arquivos antigos ou mude de plano.");

    public static Error TypeNotAllowed(FilePolicy policy) =>
        Error.Validation("files.type_not_allowed", $"Tipo de arquivo não permitido aqui. Aceitos: {string.Join(", ", policy.ContentTypes.Select(t => t.Split('/')[1].ToUpperInvariant()).Distinct())}.");

    public static Error TooLarge(FilePolicy policy) =>
        Error.Validation("files.too_large", $"Arquivo maior que o permitido ({policy.MaxBytes / FilePolicies.MB} MB).");
}
