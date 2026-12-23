using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Mawi.Application;
using Mawi.Application.Messaging;
using Mawi.Infrastructure;
using Mawi.Infrastructure.Persistence;
using Mawi.Modules.Files.Application;
using Mawi.Modules.Files.Contracts;
using Mawi.Modules.Files.Domain;
using Mawi.Web.Auth;
using Mawi.Web.Http;
using Mawi.Web.Modules;
using SkiaSharp;

namespace Mawi.Modules.Files.Infrastructure;

public sealed class FilesDbContext(DbContextOptions<FilesDbContext> options, IServiceProvider services) : ModuleDbContext(options, services)
{
    public override string Schema => FilesModuleInfo.Schema;

    public DbSet<StoredFile> Files => Set<StoredFile>();

    protected override void BeforeConfigurations(ModelBuilder modelBuilder) => modelBuilder.Ignore<FileVariant>();
}

internal sealed class StoredFileConfiguration : IEntityTypeConfiguration<StoredFile>
{
    public void Configure(EntityTypeBuilder<StoredFile> b)
    {
        b.ToTable("files");
        b.HasKey(x => x.Id);
        b.Property(x => x.Purpose).HasMaxLength(30);
        b.Property(x => x.FileName).HasMaxLength(200);
        b.Property(x => x.ContentType).HasMaxLength(100);
        b.Property(x => x.Key).HasMaxLength(300);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property<List<FileVariant>>("_variants").HasColumnName("variants").HasJsonConversion();
        b.Ignore(x => x.Variants);
        b.Ignore(x => x.TotalBytes);
        b.Property<long>("VariantBytes");
        b.HasIndex(x => new { x.TenantId, x.Purpose });
    }
}

internal sealed class FileRepository(FilesDbContext db) : IFileRepository
{
    public Task<StoredFile?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Files.SingleOrDefaultAsync(f => f.Id == id, cancellationToken);

    public async Task<IReadOnlyList<StoredFile>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        await db.Files.AsNoTracking().Where(f => ids.Contains(f.Id)).ToListAsync(cancellationToken);

    public async Task<long> UsedBytesAsync(CancellationToken cancellationToken) =>
        await db.Files.SumAsync(f => f.Bytes + EF.Property<long>(f, "VariantBytes"), cancellationToken);

    public void Add(StoredFile file) => db.Files.Add(file);

    public void Remove(StoredFile file) => db.Files.Remove(file);

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        // Coluna somada para o cálculo de espaço sem abrir o jsonb.
        foreach (var entry in db.ChangeTracker.Entries<StoredFile>().Where(e => e.State is EntityState.Added or EntityState.Modified))
        {
            entry.Property("VariantBytes").CurrentValue = entry.Entity.Variants.Sum(v => v.Bytes);
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>WebP com SkiaSharp (MIT): respeita a orientação EXIF e nunca amplia a imagem.</summary>
internal sealed class SkiaImageProcessor : IImageProcessor
{
    private const int Quality = 80;

    public ProcessedImage? Process(byte[] content, IReadOnlyList<ImageVariantSpec> specs)
    {
        using var data = SKData.CreateCopy(content);
        using var codec = SKCodec.Create(data);
        if (codec is null)
        {
            return null;
        }

        using var decoded = SKBitmap.Decode(codec);
        if (decoded is null)
        {
            return null;
        }

        using var oriented = Orient(decoded, codec.EncodedOrigin);
        var variants = new List<(ImageVariantSpec, byte[], int, int)>();
        foreach (var spec in specs)
        {
            var scale = Math.Min(1d, (double)spec.MaxSize / Math.Max(oriented.Width, oriented.Height));
            var w = Math.Max(1, (int)Math.Round(oriented.Width * scale));
            var h = Math.Max(1, (int)Math.Round(oriented.Height * scale));
            using var resized = scale < 1 ? oriented.Resize(new SKImageInfo(w, h), new SKSamplingOptions(SKCubicResampler.Mitchell)) : oriented.Copy();
            using var image = SKImage.FromBitmap(resized);
            using var webp = image.Encode(SKEncodedImageFormat.Webp, Quality);
            variants.Add((spec, webp.ToArray(), w, h));
        }

        return new ProcessedImage(oriented.Width, oriented.Height, variants);
    }

    private static SKBitmap Orient(SKBitmap source, SKEncodedOrigin origin)
    {
        if (origin is SKEncodedOrigin.TopLeft or SKEncodedOrigin.Default)
        {
            return source.Copy();
        }

        var swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var result = new SKBitmap(swap ? source.Height : source.Width, swap ? source.Width : source.Height);
        using var canvas = new SKCanvas(result);
        switch (origin)
        {
            case SKEncodedOrigin.TopRight: canvas.Scale(-1, 1, source.Width / 2f, 0); break;
            case SKEncodedOrigin.BottomRight: canvas.RotateDegrees(180, source.Width / 2f, source.Height / 2f); break;
            case SKEncodedOrigin.BottomLeft: canvas.Scale(1, -1, 0, source.Height / 2f); break;
            case SKEncodedOrigin.RightTop: canvas.Translate(result.Width, 0); canvas.RotateDegrees(90); break;
            case SKEncodedOrigin.LeftBottom: canvas.Translate(0, result.Height); canvas.RotateDegrees(270); break;
            case SKEncodedOrigin.LeftTop: canvas.Scale(-1, 1, result.Width / 2f, 0); canvas.Translate(result.Width, 0); canvas.RotateDegrees(90); break;
            case SKEncodedOrigin.RightBottom: canvas.Scale(-1, 1, result.Width / 2f, 0); canvas.Translate(0, result.Height); canvas.RotateDegrees(270); break;
        }

        canvas.DrawBitmap(source, 0, 0);
        return result;
    }
}

public sealed class FilesOptions
{
    public const string Section = "Files";

    /// <summary>Espaço padrão por tenant enquanto o limite por plano não vem do módulo Platform (1 GB).</summary>
    public long QuotaBytes { get; set; } = 1024L * 1024 * 1024;
}

internal sealed class ConfiguredStorageQuota(IOptions<FilesOptions> options) : IStorageQuota
{
    public Task<long> GetQuotaBytesAsync(CancellationToken cancellationToken) => Task.FromResult(options.Value.QuotaBytes);
}

internal sealed class FilesDbContextDesignFactory : IDesignTimeDbContextFactory<FilesDbContext>
{
    public FilesDbContext CreateDbContext(string[] args)
    {
        var services = new ServiceCollection().AddMawiInfrastructure().BuildServiceProvider();
        var options = new DbContextOptionsBuilder<FilesDbContext>()
            .UseNpgsql("Host=localhost;Database=mawi", o => o.MigrationsHistoryTable("__ef_migrations_history", FilesModuleInfo.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        return new FilesDbContext(options, services);
    }
}

public sealed record CreateUploadRequest(string Purpose, string FileName, string ContentType, long Size);

public sealed class FilesModule : IModule, IModuleMigrator
{
    /// <summary>Upload direto pelo backend só para arquivos pequenos; o resto vai por URL pré-assinada.</summary>
    private const long DirectUploadLimit = 10 * FilePolicies.MB;

    public string Code => FilesModuleInfo.Code;

    public bool IsCore => true;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<FilesDbContext>(FilesModuleInfo.Schema, sp => sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString);
        services.Configure<FilesOptions>(configuration.GetSection(FilesOptions.Section));
        services.AddScoped<IFileRepository, FileRepository>();
        services.AddSingleton<IImageProcessor, SkiaImageProcessor>();
        services.AddScoped<IStorageQuota, ConfiguredStorageQuota>();
        services.AddScoped<FileMapper>();
        services.AddScoped<FileFinisher>();
        services.AddScoped<IFileQueries, FileQueries>();
        services.AddHandlersFromAssembly(typeof(IFileRepository).Assembly);
    }

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        var g = api.MapGroup("/files").WithTags("Files");

        g.MapPost("/uploads", async (CreateUploadRequest body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new CreateUploadCommand(body.Purpose, body.FileName, body.ContentType, body.Size), ct)).ToHttp())
            .RequirePermission(FilesPermissions.Upload)
            .Produces<UploadTicketDto>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("CreateFileUpload");

        g.MapPost("/{id:guid}/complete", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new CompleteUploadCommand(id), ct)).ToHttp())
            .RequirePermission(FilesPermissions.Upload)
            .Produces<FileDto>()
            .ProducesValidationProblem()
            .WithName("CompleteFileUpload");

        g.MapPost("/", async (IFormFile file, string purpose, IDispatcher d, CancellationToken ct) =>
            {
                if (file.Length > DirectUploadLimit)
                {
                    return ResultExtensions.Problem(FileErrors.TooLarge(new FilePolicy("direct", [], DirectUploadLimit, false)));
                }

                using var buffer = new MemoryStream((int)file.Length);
                await file.CopyToAsync(buffer, ct);
                return (await d.Send(new UploadFileCommand(purpose, file.FileName, file.ContentType, buffer.ToArray()), ct)).ToCreated(f => $"/api/v1/files/{f.Id}");
            })
            .RequirePermission(FilesPermissions.Upload)
            .DisableAntiforgery()
            .Accepts<IFormFile>("multipart/form-data")
            .Produces<FileDto>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .WithName("UploadFile");

        g.MapGet("/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new GetFileQuery(id), ct)).ToHttp())
            .RequirePermission(FilesPermissions.Read)
            .Produces<FileDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("GetFile");

        g.MapDelete("/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new DeleteFileCommand(id), ct)).ToHttp())
            .RequirePermission(FilesPermissions.Upload)
            .Produces(StatusCodes.Status204NoContent)
            .WithName("DeleteFile");

        // Usada em <img>, não pelo cliente gerado: por isso fica fora do OpenAPI. O cache é menor que a validade do link (1 h).
        api.MapGet("/public/files/{id:guid}", async (Guid id, string? size, HttpContext http, IDispatcher d, CancellationToken ct) =>
            {
                var url = await d.Send(new GetPublicFileUrlQuery(id, size), ct);
                if (url.IsFailure)
                {
                    return url.ToHttp();
                }

                http.Response.Headers.CacheControl = "private, max-age=1800";
                return Results.Redirect(url.Value.ToString());
            })
            .AllowAnonymous()
            .ExcludeFromDescription();

        g.MapGet("/usage", async (IDispatcher d, CancellationToken ct) => (await d.Send(new GetStorageUsageQuery(), ct)).ToHttp())
            .RequirePermission(FilesPermissions.Read)
            .Produces<StorageUsageDto>()
            .WithName("GetStorageUsage");
    }

    public async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        await services.GetRequiredService<FilesDbContext>().Database.MigrateAsync(cancellationToken);
}
