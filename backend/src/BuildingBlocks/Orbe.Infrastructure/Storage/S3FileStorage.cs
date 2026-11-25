using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Orbe.Application.Abstractions;

namespace Orbe.Infrastructure.Storage;

public sealed class StorageOptions
{
    public const string Section = "Storage";

    /// <summary>Ex.: http://localhost:9000 (MinIO) ou endpoint do Cloudflare R2.</summary>
    public string ServiceUrl { get; set; } = "http://localhost:9000";

    public string AccessKey { get; set; } = string.Empty;

    public string SecretKey { get; set; } = string.Empty;

    public string Bucket { get; set; } = "orbe";

    public string Region { get; set; } = "us-east-1";
}

/// <summary>
/// Armazenamento S3 compatível (MinIO local, R2/S3 em produção). O navegador envia e baixa
/// direto do storage por URL pré-assinada; o backend nunca trafega o arquivo.
/// As chaves sempre começam pelo tenant: <c>{tenantId}/...</c>.
/// </summary>
public sealed class S3FileStorage : IFileStorage, IDisposable
{
    private readonly AmazonS3Client _client;
    private readonly StorageOptions _options;

    public S3FileStorage(StorageOptions options)
    {
        _options = options;
        _client = new AmazonS3Client(
            new BasicAWSCredentials(options.AccessKey, options.SecretKey),
            new AmazonS3Config { ServiceURL = options.ServiceUrl, ForcePathStyle = true, AuthenticationRegion = options.Region });
    }

    public Task<Uri> GetUploadUrlAsync(string key, string contentType, TimeSpan validity, CancellationToken cancellationToken = default) =>
        PresignAsync(key, HttpVerb.PUT, validity, contentType);

    public Task<Uri> GetDownloadUrlAsync(string key, TimeSpan validity, CancellationToken cancellationToken = default) =>
        PresignAsync(key, HttpVerb.GET, validity, null);

    public Task DeleteAsync(string key, CancellationToken cancellationToken = default) =>
        _client.DeleteObjectAsync(_options.Bucket, key, cancellationToken);

    public void Dispose() => _client.Dispose();

    private async Task<Uri> PresignAsync(string key, HttpVerb verb, TimeSpan validity, string? contentType)
    {
        var request = new GetPreSignedUrlRequest
        {
            BucketName = _options.Bucket,
            Key = key,
            Verb = verb,
            Expires = DateTime.UtcNow.Add(validity),
            Protocol = _options.ServiceUrl.StartsWith("https", StringComparison.OrdinalIgnoreCase) ? Protocol.HTTPS : Protocol.HTTP,
        };
        if (contentType is not null)
        {
            request.ContentType = contentType;
        }

        return new Uri(await _client.GetPreSignedURLAsync(request));
    }
}
