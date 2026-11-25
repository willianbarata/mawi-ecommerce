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

    public async Task<long?> GetSizeAsync(string key, CancellationToken cancellationToken = default)
    {
        try
        {
            var meta = await _client.GetObjectMetadataAsync(_options.Bucket, key, cancellationToken);
            return meta.ContentLength;
        }
        catch (AmazonS3Exception e) when (e.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task<byte[]?> ReadAsync(string key, long maxBytes, CancellationToken cancellationToken = default)
    {
        var size = await GetSizeAsync(key, cancellationToken);
        if (size is null || size > maxBytes)
        {
            return null;
        }

        using var response = await _client.GetObjectAsync(_options.Bucket, key, cancellationToken);
        using var buffer = new MemoryStream((int)size.Value);
        await response.ResponseStream.CopyToAsync(buffer, cancellationToken);
        return buffer.ToArray();
    }

    public async Task WriteAsync(string key, byte[] content, string contentType, CancellationToken cancellationToken = default)
    {
        try
        {
            await PutAsync(key, content, contentType, cancellationToken);
        }
        catch (AmazonS3Exception e) when (e.ErrorCode == "NoSuchBucket")
        {
            // Ambiente novo (dev/teste): cria o bucket na primeira gravação e tenta de novo.
            await _client.PutBucketAsync(new PutBucketRequest { BucketName = _options.Bucket }, cancellationToken);
            await PutAsync(key, content, contentType, cancellationToken);
        }
    }

    private async Task PutAsync(string key, byte[] content, string contentType, CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream(content);
        await _client.PutObjectAsync(new PutObjectRequest { BucketName = _options.Bucket, Key = key, InputStream = stream, ContentType = contentType }, cancellationToken);
    }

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
