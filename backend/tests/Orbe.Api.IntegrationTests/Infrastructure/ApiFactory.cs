using Microsoft.AspNetCore.TestHost;
using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Tokens;
using Orbe.Api;
using Orbe.Testing;
using Orbe.Web.Auth;

namespace Orbe.Api.IntegrationTests.Infrastructure;

/// <summary>
/// Sobe a API real contra um PostgreSQL de teste, já migrado com o usuário dono e
/// executando com o usuário <c>orbe_app</c> (RLS ativo).
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public const string SigningKey = "test-signing-key-0123456789-0123456789-abcdef";

    private readonly string _connectionString;

    private ApiFactory(string connectionString) => _connectionString = connectionString;

    public static async Task<ApiFactory> CreateAsync(PostgresFixture postgres)
    {
        var db = await postgres.CreateDatabaseAsync("api");

        await using (var migrator = new ApiFactory(db.AdminConnectionString))
        {
            var services = migrator.Services;
            await DatabaseMigrator.RunAsync(services, ModuleCatalog.All, NullLogger.Instance);
        }

        return new ApiFactory(db.AppConnectionString);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:ConnectionString"] = _connectionString,
            ["Database:MigrationsConnectionString"] = _connectionString,
            ["Jwt:SigningKey"] = SigningKey,
            ["Outbox:Enabled"] = "false",
            ["Serilog:WriteTo:0:Name"] = "Console",
            ["Platform:PlatformDomain"] = "orbe.test",
        }));
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<InMemoryFileStorage>();
            services.AddSingleton<Orbe.Application.Abstractions.IFileStorage>(sp => sp.GetRequiredService<InMemoryFileStorage>());
            services.AddSingleton<FakeDnsVerifier>();
            services.AddSingleton<Orbe.Modules.Platform.Application.Tenants.IDnsVerifier>(sp => sp.GetRequiredService<FakeDnsVerifier>());
            services.AddSingleton<Orbe.Modules.Organization.Application.IBrazilLookup, FakeBrazilLookup>();
            services.AddSingleton<Orbe.Modules.Foodservice.Application.IGeocoder, FakeGeocoder>();
        });
    }

    /// <summary>Token da equipe da plataforma (console, com MFA obrigatório).</summary>
    public HttpClient PlatformAdminClient(bool mfaVerified = true)
    {
        var claims = new List<Claim>
        {
            new(OrbeClaims.UserId, Guid.CreateVersion7().ToString()),
            new(OrbeClaims.Scope, PlatformAdmin.Scope),
        };
        if (mfaVerified)
        {
            claims.Add(new Claim(OrbeClaims.AuthenticationMethod, OrbeClaims.MfaAuthenticationMethod));
        }

        var token = new JwtSecurityToken(
            issuer: "orbe",
            audience: "orbe-api",
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(15),
            signingCredentials: new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey)), SecurityAlgorithms.HmacSha256));
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(token));
        return client;
    }

    /// <summary>Cliente autenticado como um usuário do tenant com as permissões dadas ("*" = proprietário).</summary>
    public HttpClient ClientFor(Guid tenantId, params string[] permissions)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CreateToken(tenantId, Guid.CreateVersion7(), permissions));
        return client;
    }

    /// <summary>Cria um tenant com proprietário real (usuário + senha) pelo módulo Identity.</summary>
    public async Task<Guid> CreateTenantWithOwnerAsync(string email, string password = "Senha123", string name = "Dono Teste", Guid? tenantId = null)
    {
        var tenant = tenantId ?? Guid.CreateVersion7();
        await using var scope = Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<Orbe.Application.Abstractions.ITenantContextSetter>().SetTenant(tenant);
        var identity = scope.ServiceProvider.GetRequiredService<Orbe.Modules.Identity.Contracts.IIdentityModule>();
        var result = await identity.CreateOwnerAsync(name, email, null, password, CancellationToken.None);
        if (result.IsFailure)
        {
            throw new InvalidOperationException(result.Error.Message);
        }

        return tenant;
    }

    public static string CreateToken(Guid tenantId, Guid userId, IEnumerable<string> permissions)
    {
        var claims = new List<Claim>
        {
            new(OrbeClaims.UserId, userId.ToString()),
            new(OrbeClaims.TenantId, tenantId.ToString()),
        };
        claims.AddRange(permissions.Select(p => new Claim(OrbeClaims.Permission, p)));

        var token = new JwtSecurityToken(
            issuer: "orbe",
            audience: "orbe-api",
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(15),
            signingCredentials: new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey)), SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}

/// <summary>DNS falso: registros TXT definidos pelo próprio teste.</summary>
public sealed class FakeDnsVerifier : Orbe.Modules.Platform.Application.Tenants.IDnsVerifier
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _records = new();

    public void AddTxt(string name, string value) => _records[name] = value;

    public Task<bool> HasTxtRecordAsync(string name, string expectedValue, CancellationToken cancellationToken) =>
        Task.FromResult(_records.TryGetValue(name, out var value) && value == expectedValue);
}

/// <summary>Geocodificação de teste: CEP "04200xxx" fica a 4,2 km ao norte da unidade; "0100xxxx" a 1 km; demais, a 20 km.</summary>
public sealed class FakeGeocoder : Orbe.Modules.Foodservice.Application.IGeocoder
{
    public Task<Orbe.Modules.Foodservice.Domain.GeoPoint?> GeocodeAsync(Orbe.Modules.Foodservice.Domain.FoodAddress address, Orbe.Modules.Foodservice.Domain.GeoPoint? origin, CancellationToken cancellationToken)
    {
        if (origin is null)
        {
            return Task.FromResult<Orbe.Modules.Foodservice.Domain.GeoPoint?>(null);
        }

        var km = address.PostalCode.StartsWith("04200", StringComparison.Ordinal) ? 4.2 : address.PostalCode.StartsWith("0100", StringComparison.Ordinal) ? 1.0 : 20.0;
        return Task.FromResult<Orbe.Modules.Foodservice.Domain.GeoPoint?>(origin.Offset(km, 0));
    }
}

/// <summary>Consultas de CNPJ/CEP sem internet.</summary>
public sealed class FakeBrazilLookup : Orbe.Modules.Organization.Application.IBrazilLookup
{
    public Task<Orbe.Modules.Organization.Application.CompanyLookup?> FindCompanyAsync(string cnpj, CancellationToken cancellationToken) =>
        Task.FromResult<Orbe.Modules.Organization.Application.CompanyLookup?>(cnpj == "11222333000181"
            ? new("11222333000181", "Empresa Exemplo LTDA", "Exemplo", new("01001000", "Praça da Sé", "Sé", "São Paulo", "SP", "3550308"), null, null)
            : null);

    public Task<Orbe.Modules.Organization.Application.AddressLookupDto?> FindAddressAsync(string cep, CancellationToken cancellationToken) =>
        Task.FromResult<Orbe.Modules.Organization.Application.AddressLookupDto?>(cep == "01001000"
            ? new("01001000", "Praça da Sé", "Sé", "São Paulo", "SP", "3550308")
            : null);
}

/// <summary>Storage em memória: a "URL pré-assinada" é só um marcador e o teste grava direto pelo <see cref="WriteAsync"/>.</summary>
public sealed class InMemoryFileStorage : Orbe.Application.Abstractions.IFileStorage
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte[]> _objects = new();

    public IReadOnlyCollection<string> Keys => _objects.Keys.ToList();

    public Task<Uri> GetUploadUrlAsync(string key, string contentType, TimeSpan validity, CancellationToken cancellationToken = default) => Task.FromResult(new Uri($"http://storage.test/upload/{key}"));

    public Task<Uri> GetDownloadUrlAsync(string key, TimeSpan validity, CancellationToken cancellationToken = default) => Task.FromResult(new Uri($"http://storage.test/{key}"));

    public Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        _objects.TryRemove(key, out _);
        return Task.CompletedTask;
    }

    public Task<long?> GetSizeAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult(_objects.TryGetValue(key, out var v) ? v.LongLength : (long?)null);

    public Task<byte[]?> ReadAsync(string key, long maxBytes, CancellationToken cancellationToken = default) =>
        Task.FromResult(_objects.TryGetValue(key, out var v) && v.LongLength <= maxBytes ? v : null);

    public Task WriteAsync(string key, byte[] content, string contentType, CancellationToken cancellationToken = default)
    {
        _objects[key] = content;
        return Task.CompletedTask;
    }
}
