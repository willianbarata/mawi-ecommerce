using Mawi.Application.Abstractions;
using Mawi.Application.Messaging;
using Mawi.Modules.Files.Contracts;
using Mawi.Modules.Files.Domain;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.Time;

namespace Mawi.Modules.Files.Application;

// ---------- Portas ----------

public interface IFileRepository
{
    Task<StoredFile?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<StoredFile>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Espaço usado pelo tenant (originais + versões), incluindo envios pendentes.</summary>
    Task<long> UsedBytesAsync(CancellationToken cancellationToken);

    void Add(StoredFile file);

    void Remove(StoredFile file);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public sealed record ImageVariantSpec(string Name, int MaxSize);

public sealed record ProcessedImage(int Width, int Height, IReadOnlyList<(ImageVariantSpec Spec, byte[] Webp, int Width, int Height)> Variants);

/// <summary>Gera as versões WebP (RN-CAT-05), corrigindo a orientação da câmera (EXIF).</summary>
public interface IImageProcessor
{
    ProcessedImage? Process(byte[] content, IReadOnlyList<ImageVariantSpec> specs);
}

/// <summary>Limite de espaço por tenant (plano). Implementação padrão por configuração.</summary>
public interface IStorageQuota
{
    Task<long> GetQuotaBytesAsync(CancellationToken cancellationToken);
}

public static class ImageSizes
{
    public static readonly IReadOnlyList<ImageVariantSpec> Default = [new("thumb", 200), new("medium", 600), new("large", 1200)];
}

// ---------- DTOs ----------

public sealed record FileDto(Guid Id, string Purpose, string FileName, string ContentType, long Bytes, string Status, int? Width, int? Height, Uri? Url, IReadOnlyList<FileVariantUrl> Variants);

public sealed record UploadTicketDto(Guid FileId, Uri UploadUrl, string Method, IReadOnlyDictionary<string, string> Headers, DateTimeOffset ExpiresAt);

public sealed record StorageUsageDto(long UsedBytes, long QuotaBytes);

internal sealed class FileMapper(IFileStorage storage)
{
    private static readonly TimeSpan Validity = TimeSpan.FromHours(1);

    public async Task<FileDto> ToDtoAsync(StoredFile f, CancellationToken cancellationToken)
    {
        var ready = f.Status == FileStatus.Ready;
        var url = ready ? await storage.GetDownloadUrlAsync(f.Key, Validity, cancellationToken) : null;
        var variants = new List<FileVariantUrl>();
        if (ready)
        {
            foreach (var v in f.Variants)
            {
                variants.Add(new FileVariantUrl(v.Name, await storage.GetDownloadUrlAsync(v.Key, Validity, cancellationToken), v.Width, v.Height));
            }
        }

        return new FileDto(f.Id, f.Purpose, f.FileName, f.ContentType, f.TotalBytes, f.Status.ToString(), f.Width, f.Height, url, variants);
    }
}

/// <summary>Validação do conteúdo e geração das versões — comum ao upload pré-assinado e ao direto.</summary>
internal sealed class FileFinisher(IFileStorage storage, IImageProcessor images)
{
    public async Task<Result> FinishAsync(StoredFile file, byte[] content, CancellationToken cancellationToken)
    {
        var policy = FilePolicies.For(file.Purpose).Value;
        var detected = FilePolicies.DetectContentType(content.AsSpan(0, Math.Min(content.Length, 16)));
        var allowed = detected is not null && (policy.ContentTypes.Contains(detected) || (detected == "application/xml" && policy.ContentTypes.Contains("text/xml")));
        if (!allowed)
        {
            await storage.DeleteAsync(file.Key, cancellationToken);
            return FileErrors.ContentMismatch;
        }

        if (content.LongLength > policy.MaxBytes)
        {
            await storage.DeleteAsync(file.Key, cancellationToken);
            return FileErrors.TooLarge(policy);
        }

        var variants = new List<FileVariant>();
        int? width = null, height = null;
        if (policy.ProcessImage || detected!.StartsWith("image/", StringComparison.Ordinal))
        {
            var processed = images.Process(content, policy.ProcessImage ? ImageSizes.Default : []);
            if (processed is null)
            {
                await storage.DeleteAsync(file.Key, cancellationToken);
                return FileErrors.InvalidImage;
            }

            width = processed.Width;
            height = processed.Height;
            foreach (var (spec, webp, w, h) in processed.Variants)
            {
                var key = file.VariantKey(spec.Name);
                await storage.WriteAsync(key, webp, "image/webp", cancellationToken);
                variants.Add(new FileVariant(spec.Name, key, w, h, webp.LongLength));
            }
        }

        return file.MarkReady(content.LongLength, detected!, width, height, variants);
    }
}

internal static class Quota
{
    public static async Task<Result> CheckAsync(IFileRepository repository, IStorageQuota quota, long incoming, CancellationToken cancellationToken)
    {
        var used = await repository.UsedBytesAsync(cancellationToken);
        return used + incoming > await quota.GetQuotaBytesAsync(cancellationToken) ? FileErrors.QuotaExceeded : Result.Success();
    }
}

// ---------- Upload pré-assinado ----------

/// <summary>1º passo: reserva o arquivo e devolve a URL para o navegador enviar direto ao storage.</summary>
public sealed record CreateUploadCommand(string Purpose, string FileName, string ContentType, long Size) : ICommand<UploadTicketDto>;

internal sealed class CreateUploadHandler(ITenantContext tenant, ICurrentUser user, IFileRepository repository, IStorageQuota quota, IFileStorage storage, IClock clock) : ICommandHandler<CreateUploadCommand, UploadTicketDto>
{
    private static readonly TimeSpan Validity = TimeSpan.FromMinutes(15);

    public async Task<Result<UploadTicketDto>> Handle(CreateUploadCommand r, CancellationToken cancellationToken)
    {
        var policy = FilePolicies.For(r.Purpose);
        if (policy.IsFailure)
        {
            return policy.Error;
        }

        var started = StoredFile.Start(tenant.RequireTenantId(), policy.Value, r.FileName, r.ContentType, r.Size, user.UserId);
        if (started.IsFailure)
        {
            return started.Error;
        }

        var quotaCheck = await Quota.CheckAsync(repository, quota, r.Size, cancellationToken);
        if (quotaCheck.IsFailure)
        {
            return quotaCheck.Error;
        }

        var file = started.Value;
        repository.Add(file);
        await repository.SaveChangesAsync(cancellationToken);
        var url = await storage.GetUploadUrlAsync(file.Key, file.ContentType, Validity, cancellationToken);
        return new UploadTicketDto(file.Id, url, "PUT", new Dictionary<string, string> { ["Content-Type"] = file.ContentType }, clock.UtcNow.Add(Validity));
    }
}

/// <summary>2º passo: confere o que chegou ao storage, valida o conteúdo e gera as versões.</summary>
public sealed record CompleteUploadCommand(Guid FileId) : ICommand<FileDto>;

internal sealed class CompleteUploadHandler(IFileRepository repository, IFileStorage storage, FileFinisher finisher, FileMapper mapper) : ICommandHandler<CompleteUploadCommand, FileDto>
{
    public async Task<Result<FileDto>> Handle(CompleteUploadCommand r, CancellationToken cancellationToken)
    {
        var file = await repository.GetAsync(r.FileId, cancellationToken);
        if (file is null)
        {
            return FileErrors.NotFound;
        }

        if (file.Status == FileStatus.Ready)
        {
            return await mapper.ToDtoAsync(file, cancellationToken);
        }

        var policy = FilePolicies.For(file.Purpose).Value;
        var size = await storage.GetSizeAsync(file.Key, cancellationToken);
        if (size is null)
        {
            return FileErrors.NotUploaded;
        }

        if (size > policy.MaxBytes)
        {
            await storage.DeleteAsync(file.Key, cancellationToken);
            return FileErrors.TooLarge(policy);
        }

        var content = await storage.ReadAsync(file.Key, policy.MaxBytes, cancellationToken);
        if (content is null)
        {
            return FileErrors.NotUploaded;
        }

        var finished = await finisher.FinishAsync(file, content, cancellationToken);
        if (finished.IsFailure)
        {
            return finished.Error;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return await mapper.ToDtoAsync(file, cancellationToken);
    }
}

// ---------- Upload direto (arquivos pequenos, ex.: logo) ----------

public sealed record UploadFileCommand(string Purpose, string FileName, string ContentType, byte[] Content) : ICommand<FileDto>;

internal sealed class UploadFileHandler(ITenantContext tenant, ICurrentUser user, IFileRepository repository, IStorageQuota quota, IFileStorage storage, FileFinisher finisher, FileMapper mapper) : ICommandHandler<UploadFileCommand, FileDto>
{
    public async Task<Result<FileDto>> Handle(UploadFileCommand r, CancellationToken cancellationToken)
    {
        var policy = FilePolicies.For(r.Purpose);
        if (policy.IsFailure)
        {
            return policy.Error;
        }

        var started = StoredFile.Start(tenant.RequireTenantId(), policy.Value, r.FileName, r.ContentType, r.Content.LongLength, user.UserId);
        if (started.IsFailure)
        {
            return started.Error;
        }

        var quotaCheck = await Quota.CheckAsync(repository, quota, r.Content.LongLength, cancellationToken);
        if (quotaCheck.IsFailure)
        {
            return quotaCheck.Error;
        }

        var file = started.Value;
        await storage.WriteAsync(file.Key, r.Content, file.ContentType, cancellationToken);
        var finished = await finisher.FinishAsync(file, r.Content, cancellationToken);
        if (finished.IsFailure)
        {
            return finished.Error;
        }

        repository.Add(file);
        await repository.SaveChangesAsync(cancellationToken);
        return await mapper.ToDtoAsync(file, cancellationToken);
    }
}

// ---------- Consulta e exclusão ----------

public sealed record GetFileQuery(Guid Id) : IQuery<FileDto>;

internal sealed class GetFileHandler(IFileRepository repository, FileMapper mapper, ICurrentUser user) : IQueryHandler<GetFileQuery, FileDto>
{
    public async Task<Result<FileDto>> Handle(GetFileQuery r, CancellationToken cancellationToken) =>
        await repository.GetAsync(r.Id, cancellationToken) is { } f && FileAccess.CanOpen(f, user) ? await mapper.ToDtoAsync(f, cancellationToken) : FileErrors.NotFound;
}

/// <summary>Finalidades restritas (fotos clínicas): sem a permissão, o arquivo "não existe" para o usuário.</summary>
internal static class FileAccess
{
    public static bool CanOpen(StoredFile file, ICurrentUser user) =>
        FilePolicies.For(file.Purpose) is { IsSuccess: true } policy && (policy.Value.ReadPermission is null || user.HasPermission(policy.Value.ReadPermission));
}

/// <summary>Link assinado de um arquivo público (logo) da empresa do domínio. O endereço da rota é permanente; o link, não.</summary>
public sealed record GetPublicFileUrlQuery(Guid Id, string? Size) : IQuery<Uri>;

internal sealed class GetPublicFileUrlHandler(ITenantContext tenant, IFileRepository repository, FileMapper mapper) : IQueryHandler<GetPublicFileUrlQuery, Uri>
{
    public async Task<Result<Uri>> Handle(GetPublicFileUrlQuery r, CancellationToken cancellationToken)
    {
        if (!tenant.HasTenant
            || await repository.GetAsync(r.Id, cancellationToken) is not { Status: FileStatus.Ready } file
            || FilePolicies.For(file.Purpose) is not { IsSuccess: true, Value.IsPublic: true })
        {
            return FileErrors.NotFound;
        }

        var dto = await mapper.ToDtoAsync(file, cancellationToken);
        return (dto.Variants.FirstOrDefault(v => v.Name == (r.Size ?? "medium"))?.Url ?? dto.Url)!;
    }
}

public sealed record DeleteFileCommand(Guid Id) : ICommand;

internal sealed class DeleteFileHandler(IFileRepository repository, IFileStorage storage, ICurrentUser user) : ICommandHandler<DeleteFileCommand>
{
    public async Task<Result> Handle(DeleteFileCommand r, CancellationToken cancellationToken)
    {
        var file = await repository.GetAsync(r.Id, cancellationToken);
        if (file is null || !FileAccess.CanOpen(file, user))
        {
            return FileErrors.NotFound;
        }

        foreach (var key in file.AllKeys())
        {
            await storage.DeleteAsync(key, cancellationToken);
        }

        repository.Remove(file);
        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed record GetStorageUsageQuery : IQuery<StorageUsageDto>;

internal sealed class GetStorageUsageHandler(IFileRepository repository, IStorageQuota quota) : IQueryHandler<GetStorageUsageQuery, StorageUsageDto>
{
    public async Task<Result<StorageUsageDto>> Handle(GetStorageUsageQuery r, CancellationToken cancellationToken) =>
        new StorageUsageDto(await repository.UsedBytesAsync(cancellationToken), await quota.GetQuotaBytesAsync(cancellationToken));
}

internal sealed class FileQueries(IFileRepository repository, FileMapper mapper) : IFileQueries
{
    public async Task<IReadOnlyList<FileSummary>> GetAsync(IEnumerable<Guid> fileIds, CancellationToken cancellationToken)
    {
        var files = await repository.GetManyAsync(fileIds.Distinct().ToList(), cancellationToken);
        var result = new List<FileSummary>();
        foreach (var f in files)
        {
            var dto = await mapper.ToDtoAsync(f, cancellationToken);
            result.Add(new FileSummary(f.Id, f.Purpose, f.FileName, f.ContentType, f.TotalBytes, f.Status == FileStatus.Ready, dto.Url, dto.Variants));
        }

        return result;
    }
}
