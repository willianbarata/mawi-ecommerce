namespace Mawi.Modules.Files.Contracts;

public static class FilesModuleInfo
{
    public const string Code = "files";
    public const string Schema = "files";
}

public static class FilesPermissions
{
    /// <summary>Enviar e ver arquivos do próprio tenant (qualquer usuário do painel que edita cadastros).</summary>
    public const string Upload = "files.files.write";
    public const string Read = "files.files.read";
}

public sealed record FileVariantUrl(string Name, Uri Url, int Width, int Height);

public sealed record FileSummary(Guid Id, string Purpose, string FileName, string ContentType, long Bytes, bool Ready, Uri? Url, IReadOnlyList<FileVariantUrl> Variants);

/// <summary>Consulta para outros módulos (ex.: catálogo valida a imagem do item e monta as URLs).</summary>
public interface IFileQueries
{
    Task<IReadOnlyList<FileSummary>> GetAsync(IEnumerable<Guid> fileIds, CancellationToken cancellationToken);
}
