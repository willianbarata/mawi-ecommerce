using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Mawi.Application;
using Mawi.Application.Abstractions;
using Mawi.Application.Messaging;
using Mawi.Infrastructure;
using Mawi.Infrastructure.Outbox;
using Mawi.Infrastructure.Persistence;
using Mawi.Modules.Organization.Application;
using Mawi.Modules.Organization.Contracts;
using Mawi.Modules.Organization.Domain;
using Mawi.Web.Auth;
using Mawi.Web.Http;
using Mawi.Web.Modules;

namespace Mawi.Modules.Organization.Infrastructure;

public sealed class OrganizationDbContext(DbContextOptions<OrganizationDbContext> options, IServiceProvider services)
    : ModuleDbContext(options, services)
{
    public override string Schema => OrganizationModuleInfo.Schema;

    public DbSet<OrganizationSettings> Settings => Set<OrganizationSettings>();

    public DbSet<Establishment> Establishments => Set<Establishment>();

    public DbSet<CustomFieldDefinition> CustomFields => Set<CustomFieldDefinition>();

    public DbSet<AssetType> AssetTypes => Set<AssetType>();

    protected override void BeforeConfigurations(ModelBuilder modelBuilder)
    {
        modelBuilder.Ignore<AssetFieldDefinition>();
        modelBuilder.Ignore<OpeningRange>();
        modelBuilder.Ignore<CalendarException>();
    }
}

internal sealed class SettingsConfiguration : IEntityTypeConfiguration<OrganizationSettings>
{
    public void Configure(EntityTypeBuilder<OrganizationSettings> b)
    {
        b.ToTable("settings");
        b.HasKey(x => x.Id);
        b.HasIndex(x => x.TenantId).IsUnique();
        b.Property(x => x.LogoUrl).HasMaxLength(500);
        b.Property(x => x.PrimaryColor).HasMaxLength(7);
        b.Property(x => x.SecondaryColor).HasMaxLength(7);
        b.Property(x => x.FontFamily).HasMaxLength(40);
        b.Property<Dictionary<string, string>>("_terminology").HasColumnName("terminology").HasJsonConversion();
        b.Ignore(x => x.Terminology);
    }
}

internal sealed class EstablishmentConfiguration : IEntityTypeConfiguration<Establishment>
{
    public void Configure(EntityTypeBuilder<Establishment> b)
    {
        b.ToTable("establishments");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasConversion(v => v.Value, v => new EstablishmentId(v));
        b.Property(x => x.Name).HasMaxLength(120);
        b.Property(x => x.Document).HasMaxLength(14);
        b.Property(x => x.StateRegistration).HasMaxLength(20);
        b.Property(x => x.MunicipalRegistration).HasMaxLength(20);
        b.Property(x => x.TaxRegime).HasConversion<string>().HasMaxLength(30);
        b.Property(x => x.Phone).HasMaxLength(20);
        b.Property(x => x.Email).HasMaxLength(254);
        b.Property(x => x.TimeZone).HasMaxLength(60);
        b.OwnsOne(x => x.Address, a =>
        {
            a.Property(p => p.ZipCode).HasMaxLength(8);
            a.Property(p => p.Street).HasMaxLength(200);
            a.Property(p => p.Number).HasMaxLength(20);
            a.Property(p => p.Complement).HasMaxLength(100);
            a.Property(p => p.District).HasMaxLength(100);
            a.Property(p => p.City).HasMaxLength(100);
            a.Property(p => p.CityIbgeCode).HasMaxLength(7);
            a.Property(p => p.State).HasMaxLength(2);
            a.Property(p => p.Reference).HasMaxLength(200);
        });
        b.Property<List<OpeningRange>>("_openingHours").HasColumnName("opening_hours").HasJsonConversion();
        b.Property<List<CalendarException>>("_exceptions").HasColumnName("calendar_exceptions").HasJsonConversion();
        b.Ignore(x => x.OpeningHours);
        b.Ignore(x => x.Exceptions);
    }
}

internal sealed class CustomFieldConfiguration : IEntityTypeConfiguration<CustomFieldDefinition>
{
    public void Configure(EntityTypeBuilder<CustomFieldDefinition> b)
    {
        b.ToTable("custom_fields");
        b.HasKey(x => x.Id);
        b.Property(x => x.Target).HasMaxLength(30);
        b.Property(x => x.Key).HasMaxLength(40);
        b.Property(x => x.Label).HasMaxLength(60);
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
        b.PrimitiveCollection<List<string>>("_options").HasColumnName("options");
        b.Ignore(x => x.Options);
        b.HasIndex(x => new { x.TenantId, x.Target, x.Key }).IsUnique();
    }
}

internal sealed class AssetTypeConfiguration : IEntityTypeConfiguration<AssetType>
{
    public void Configure(EntityTypeBuilder<AssetType> b)
    {
        b.ToTable("asset_types");
        b.HasKey(x => x.Id);
        b.Property(x => x.Code).HasMaxLength(40);
        b.Property(x => x.Name).HasMaxLength(60);
        b.Property<List<AssetFieldDefinition>>("_fields").HasColumnName("fields").HasJsonConversion();
        b.Ignore(x => x.Fields);
        b.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
    }
}

internal sealed class OrganizationRepository(OrganizationDbContext db) : IOrganizationRepository
{
    public Task<OrganizationSettings?> GetSettingsAsync(CancellationToken cancellationToken) => db.Settings.SingleOrDefaultAsync(cancellationToken);

    public void AddSettings(OrganizationSettings settings) => db.Settings.Add(settings);

    public async Task<IReadOnlyList<Establishment>> GetEstablishmentsAsync(CancellationToken cancellationToken) => await db.Establishments.ToListAsync(cancellationToken);

    public Task<Establishment?> GetEstablishmentAsync(EstablishmentId id, CancellationToken cancellationToken) => db.Establishments.SingleOrDefaultAsync(e => e.Id == id, cancellationToken);

    public void AddEstablishment(Establishment establishment) => db.Establishments.Add(establishment);

    public async Task<IReadOnlyList<CustomFieldDefinition>> GetCustomFieldsAsync(string? target, CancellationToken cancellationToken) =>
        await db.CustomFields.Where(f => target == null || f.Target == target).ToListAsync(cancellationToken);

    public Task<CustomFieldDefinition?> GetCustomFieldAsync(Guid id, CancellationToken cancellationToken) => db.CustomFields.SingleOrDefaultAsync(f => f.Id == id, cancellationToken);

    public void AddCustomField(CustomFieldDefinition field) => db.CustomFields.Add(field);

    public async Task<IReadOnlyList<AssetType>> GetAssetTypesAsync(CancellationToken cancellationToken) => await db.AssetTypes.ToListAsync(cancellationToken);

    public Task<AssetType?> GetAssetTypeAsync(Guid id, CancellationToken cancellationToken) => db.AssetTypes.SingleOrDefaultAsync(a => a.Id == id, cancellationToken);

    public void AddAssetType(AssetType type) => db.AssetTypes.Add(type);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

/// <summary>
/// BrasilAPI (CNPJ e CEP) com ViaCEP de reserva e cache de 24 h. Falhas externas viram "não encontrado"
/// (o formulário continua manual) e são registradas em log.
/// </summary>
internal sealed class BrasilApiLookup(HttpClient http, IMemoryCache cache, ILogger<BrasilApiLookup> logger) : IBrazilLookup
{
    public Task<CompanyLookup?> FindCompanyAsync(string cnpj, CancellationToken cancellationToken) =>
        cache.GetOrCreateAsync($"lookup:cnpj:{cnpj}", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(24);
            try
            {
                var r = await http.GetFromJsonAsync<BrasilApiCnpj>($"https://brasilapi.com.br/api/cnpj/v1/{cnpj}", cancellationToken);
                return r is null
                    ? null
                    : new CompanyLookup(
                        cnpj,
                        r.RazaoSocial ?? string.Empty,
                        string.IsNullOrWhiteSpace(r.NomeFantasia) ? null : r.NomeFantasia,
                        r.Cep is null ? null : new AddressLookupDto(r.Cep, $"{r.DescricaoTipoDeLogradouro} {r.Logradouro}".Trim(), r.Bairro ?? string.Empty, r.Municipio ?? string.Empty, r.Uf ?? string.Empty, r.CodigoMunicipioIbge?.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                        r.DddTelefone1,
                        r.Email);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
            {
                logger.LogWarning(ex, "Consulta de CNPJ falhou");
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1);
                return null;
            }
        });

    public Task<AddressLookupDto?> FindAddressAsync(string cep, CancellationToken cancellationToken) =>
        cache.GetOrCreateAsync($"lookup:cep:{cep}", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(24);
            try
            {
                var r = await http.GetFromJsonAsync<BrasilApiCep>($"https://brasilapi.com.br/api/cep/v2/{cep}", cancellationToken);
                if (r is not null)
                {
                    return new AddressLookupDto(cep, r.Street ?? string.Empty, r.Neighborhood ?? string.Empty, r.City ?? string.Empty, r.State ?? string.Empty, null);
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
            {
                logger.LogInformation(ex, "BrasilAPI CEP indisponível, tentando ViaCEP");
            }

            try
            {
                var v = await http.GetFromJsonAsync<ViaCep>($"https://viacep.com.br/ws/{cep}/json/", cancellationToken);
                return v is null || v.Erro == true ? null : new AddressLookupDto(cep, v.Logradouro ?? string.Empty, v.Bairro ?? string.Empty, v.Localidade ?? string.Empty, v.Uf ?? string.Empty, v.Ibge);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
            {
                logger.LogWarning(ex, "Consulta de CEP falhou");
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1);
                return null;
            }
        });

    private sealed record BrasilApiCnpj(
        [property: JsonPropertyName("razao_social")] string? RazaoSocial,
        [property: JsonPropertyName("nome_fantasia")] string? NomeFantasia,
        [property: JsonPropertyName("cep")] string? Cep,
        [property: JsonPropertyName("descricao_tipo_de_logradouro")] string? DescricaoTipoDeLogradouro,
        [property: JsonPropertyName("logradouro")] string? Logradouro,
        [property: JsonPropertyName("bairro")] string? Bairro,
        [property: JsonPropertyName("municipio")] string? Municipio,
        [property: JsonPropertyName("uf")] string? Uf,
        [property: JsonPropertyName("codigo_municipio_ibge")] int? CodigoMunicipioIbge,
        [property: JsonPropertyName("ddd_telefone_1")] string? DddTelefone1,
        [property: JsonPropertyName("email")] string? Email);

    private sealed record BrasilApiCep(string? Street, string? Neighborhood, string? City, string? State);

    private sealed record ViaCep(string? Logradouro, string? Bairro, string? Localidade, string? Uf, string? Ibge, bool? Erro);
}

/// <summary>Unidade do cabeçalho X-Establishment-Id pertence à empresa (consulta sob RLS, com cache de 5 min).</summary>
internal sealed class EstablishmentValidator(OrganizationDbContext db, IMemoryCache cache) : IEstablishmentValidator
{
    public async Task<bool> BelongsToTenantAsync(Guid tenantId, Guid establishmentId, CancellationToken cancellationToken)
    {
        var key = $"org.establishment:{tenantId}:{establishmentId}";
        if (cache.TryGetValue(key, out bool known))
        {
            return known;
        }

        var exists = await db.Establishments.AsNoTracking().AnyAsync(e => e.Id == new EstablishmentId(establishmentId), cancellationToken);
        cache.Set(key, exists, TimeSpan.FromMinutes(exists ? 5 : 1));
        return exists;
    }
}

internal sealed class OrganizationDbContextDesignFactory : IDesignTimeDbContextFactory<OrganizationDbContext>
{
    public OrganizationDbContext CreateDbContext(string[] args)
    {
        var services = new ServiceCollection().AddMawiInfrastructure().BuildServiceProvider();
        var options = new DbContextOptionsBuilder<OrganizationDbContext>()
            .UseNpgsql("Host=localhost;Database=mawi", o => o.MigrationsHistoryTable("__ef_migrations_history", OrganizationModuleInfo.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        return new OrganizationDbContext(options, services);
    }
}

public sealed class OrganizationModule : IModule, IModuleMigrator
{
    public string Code => OrganizationModuleInfo.Code;

    public bool IsCore => true;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<OrganizationDbContext>(
            OrganizationModuleInfo.Schema,
            sp => sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString);
        services.AddScoped<IOrganizationRepository, OrganizationRepository>();
        services.AddScoped<IOrganizationQueries, OrganizationQueries>();
        services.AddMemoryCache();
        services.AddScoped<IEstablishmentValidator, EstablishmentValidator>();
        services.AddHttpClient<IBrazilLookup, BrasilApiLookup>(c => c.Timeout = TimeSpan.FromSeconds(8));
        services.AddHandlersFromAssembly(typeof(IOrganizationRepository).Assembly);

        if (configuration.GetValue("Outbox:Enabled", true))
        {
            services.AddSingleton<IHostedService, OutboxProcessor<OrganizationDbContext>>();
        }
    }

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        var org = api.MapGroup("/org").WithTags("Organization");

        org.MapGet("/settings", async (IDispatcher d, CancellationToken ct) => (await d.Send(new GetSettingsQuery(), ct)).ToHttp())
            .RequireAuthorization()
            .Produces<SettingsDto>()
            .WithName("GetOrgSettings");

        org.MapPut("/settings", async (UpdateSettingsCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(OrganizationPermissions.SettingsWrite)
            .Produces<SettingsDto>()
            .ProducesValidationProblem()
            .WithName("UpdateOrgSettings");

        org.MapGet("/establishments", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ListEstablishmentsQuery(), ct)).ToHttp())
            .RequireAuthorization()
            .Produces<IReadOnlyList<EstablishmentDto>>()
            .WithName("ListEstablishments");

        org.MapPost("/establishments", async (SaveEstablishmentRequest body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(body.ToCommand(null), ct)).ToCreated(id => $"/api/v1/org/establishments/{id}"))
            .RequirePermission(OrganizationPermissions.EstablishmentsWrite)
            .Produces<Guid>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .WithName("CreateEstablishment");

        org.MapPut("/establishments/{id:guid}", async (Guid id, SaveEstablishmentRequest body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(body.ToCommand(id), ct)).ToHttp())
            .RequirePermission(OrganizationPermissions.EstablishmentsWrite)
            .Produces<Guid>()
            .ProducesValidationProblem()
            .WithName("UpdateEstablishment");

        org.MapPut("/establishments/{id:guid}/hours", async (Guid id, OpeningHoursRequest body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new SetOpeningHoursCommand(id, body.Hours, body.Exceptions), ct)).ToHttp())
            .RequirePermission(OrganizationPermissions.EstablishmentsWrite)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .WithName("SetOpeningHours");

        org.MapPost("/establishments/{id:guid}/{action}", async (Guid id, string action, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new SetEstablishmentStateCommand(id, action), ct)).ToHttp())
            .RequirePermission(OrganizationPermissions.EstablishmentsWrite)
            .Produces(StatusCodes.Status204NoContent)
            .WithName("SetEstablishmentState");

        org.MapGet("/custom-fields", async (string? target, IDispatcher d, CancellationToken ct) => (await d.Send(new ListCustomFieldsQuery(target), ct)).ToHttp())
            .RequireAuthorization()
            .Produces<IReadOnlyList<CustomFieldDto>>()
            .WithName("ListCustomFields");

        org.MapPost("/custom-fields", async (SaveCustomFieldCommand body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(body with { Id = null }, ct)).ToCreated(id => $"/api/v1/org/custom-fields/{id}"))
            .RequirePermission(OrganizationPermissions.CustomFieldsWrite)
            .Produces<Guid>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .WithName("CreateCustomField");

        org.MapPut("/custom-fields/{id:guid}", async (Guid id, SaveCustomFieldCommand body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(body with { Id = id }, ct)).ToHttp())
            .RequirePermission(OrganizationPermissions.CustomFieldsWrite)
            .Produces<Guid>()
            .WithName("UpdateCustomField");

        org.MapGet("/asset-types", async (IDispatcher d, CancellationToken ct) => (await d.Send(new ListAssetTypesQuery(), ct)).ToHttp())
            .RequireAuthorization()
            .Produces<IReadOnlyList<AssetTypeDto>>()
            .WithName("ListAssetTypes");

        org.MapPost("/asset-types/presets/{code}", async (string code, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new AddAssetTypeFromPresetCommand(code), ct)).ToHttp())
            .RequirePermission(OrganizationPermissions.SettingsWrite)
            .Produces<Guid>()
            .WithName("AddAssetTypePreset");

        org.MapGet("/lookup/cnpj/{cnpj}", async (string cnpj, IDispatcher d, CancellationToken ct) => (await d.Send(new LookupCompanyQuery(cnpj), ct)).ToHttp())
            .RequireAuthorization()
            .Produces<CompanyLookup>()
            .WithName("LookupCnpj");

        org.MapGet("/lookup/cep/{cep}", async (string cep, IDispatcher d, CancellationToken ct) => (await d.Send(new LookupAddressQuery(cep), ct)).ToHttp())
            .RequireAuthorization()
            .Produces<AddressLookupDto>()
            .WithName("LookupCep");
    }

    public async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        await services.GetRequiredService<OrganizationDbContext>().Database.MigrateAsync(cancellationToken);
}

public sealed record SaveEstablishmentRequest(string Name, string? Document, string? StateRegistration, string? MunicipalRegistration, string? TaxRegime, AddressDto? Address, string? Phone, string? Email)
{
    public SaveEstablishmentCommand ToCommand(Guid? id) => new(id, Name, Document, StateRegistration, MunicipalRegistration, TaxRegime, Address, Phone, Email);
}

public sealed record OpeningHoursRequest(IReadOnlyList<OpeningRangeDto> Hours, IReadOnlyList<CalendarExceptionDto>? Exceptions);
