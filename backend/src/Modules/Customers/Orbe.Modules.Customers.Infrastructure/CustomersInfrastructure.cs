using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Orbe.Application;
using Orbe.Application.Abstractions;
using Orbe.Application.Messaging;
using Orbe.Application.Pagination;
using Orbe.Infrastructure;
using Orbe.Infrastructure.Outbox;
using Orbe.Infrastructure.Persistence;
using Orbe.Modules.Customers.Application;
using Orbe.Modules.Customers.Contracts;
using Orbe.Modules.Customers.Domain;
using Orbe.SharedKernel.ValueObjects;
using Orbe.Web.Auth;
using Orbe.Web.Http;
using Orbe.Web.Modules;

namespace Orbe.Modules.Customers.Infrastructure;

public sealed class CustomersDbContext(DbContextOptions<CustomersDbContext> options, IServiceProvider services) : ModuleDbContext(options, services)
{
    public const string SearchText = "SearchText";

    public override string Schema => CustomersModuleInfo.Schema;

    public DbSet<Customer> Customers => Set<Customer>();

    /// <summary>Texto de busca: nome, apelido, documento, telefones (com e sem DDI), e-mail, placa/IMEI/nome do pet.</summary>
    public static string BuildSearchText(Customer c)
    {
        var phones = new[] { c.Phone, c.SecondaryPhone }.Where(p => p is not null).SelectMany(p => new[] { p!, p![2..] });
        var parts = new[] { c.Name, c.Nickname, c.Document, c.Email }
            .Concat(phones)
            .Concat(c.Assets.Select(a => a.SearchKey))
            .Where(p => !string.IsNullOrWhiteSpace(p));
        return Normalize.RemoveDiacritics(string.Join(' ', parts!)).ToLowerInvariant();
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        foreach (var entry in ChangeTracker.Entries<Customer>().Where(e => e.State is EntityState.Added or EntityState.Modified))
        {
            entry.Property(SearchText).CurrentValue = BuildSearchText(entry.Entity);
        }

        // Ativos adicionados/alterados também mudam a busca do dono.
        foreach (var asset in ChangeTracker.Entries<CustomerAsset>().Where(e => e.State is EntityState.Added or EntityState.Modified))
        {
            var owner = ChangeTracker.Entries<Customer>().FirstOrDefault(c => c.Entity.Assets.Contains(asset.Entity));
            if (owner is not null)
            {
                owner.Property(SearchText).CurrentValue = BuildSearchText(owner.Entity);
            }
        }

        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    protected override void BeforeConfigurations(ModelBuilder modelBuilder)
    {
        modelBuilder.Ignore<CustomerAddress>();
        modelBuilder.Ignore<Consent>();
        modelBuilder.Ignore<Address>();
    }
}

internal sealed record AddressRow(Guid Id, string Label, bool IsDefault, string ZipCode, string Street, string Number, string? Complement, string District, string City, string State, string? Reference, string? CityIbgeCode);

internal sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public void Configure(EntityTypeBuilder<Customer> b)
    {
        b.ToTable("customers");
        b.HasKey(x => x.Id);
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(x => x.Name).HasMaxLength(160);
        b.Property(x => x.Nickname).HasMaxLength(120);
        b.Property(x => x.Document).HasMaxLength(14);
        b.Property(x => x.StateRegistration).HasMaxLength(20);
        b.Property(x => x.Phone).HasMaxLength(20);
        b.Property(x => x.SecondaryPhone).HasMaxLength(20);
        b.Property(x => x.Email).HasMaxLength(254);
        b.Property(x => x.Notes).HasMaxLength(4000);
        b.Property(x => x.Origin).HasMaxLength(60);
        b.Property(x => x.CreditLimit).HasPrecision(18, 2);
        b.Property<string>(CustomersDbContext.SearchText).HasMaxLength(4000);

        // Endereços em jsonb, convertidos para linhas simples e reconstruídos pelo value object (validação incluída).
        b.Property<List<CustomerAddress>>("_addresses").HasColumnName("addresses").HasColumnType("jsonb").HasConversion(
            v => JsonSerializer.Serialize(v.Select(a => new AddressRow(a.Id, a.Label, a.IsDefault, a.Address.ZipCode, a.Address.Street, a.Address.Number, a.Address.Complement, a.Address.District, a.Address.City, a.Address.State, a.Address.Reference, a.Address.CityIbgeCode)), Json),
            s => (JsonSerializer.Deserialize<List<AddressRow>>(s, Json) ?? new List<AddressRow>())
                .Select(r => new CustomerAddress(r.Id, r.Label, Address.Create(r.ZipCode, r.Street, r.Number, r.District, r.City, r.State, r.Complement, r.Reference, r.CityIbgeCode, null, null).Value, r.IsDefault))
                .ToList(),
            new ValueComparer<List<CustomerAddress>>(
                (x, y) => JsonSerializer.Serialize(x!.Select(a => a.Id), Json) == JsonSerializer.Serialize(y!.Select(a => a.Id), Json) && x!.Count == y!.Count && x.Zip(y).All(p => p.First == p.Second),
                v => v.Count,
                v => v.ToList()));
        b.Property<List<Consent>>("_consents").HasColumnName("consents").HasJsonConversion();
        b.Property<Dictionary<string, string>>("_customFields").HasColumnName("custom_fields").HasJsonConversion();
        b.PrimitiveCollection<List<string>>("_tags").HasColumnName("tags");
        b.Ignore(x => x.Addresses);
        b.Ignore(x => x.Consents);
        b.Ignore(x => x.CustomFields);
        b.Ignore(x => x.Tags);

        b.HasMany(x => x.Assets).WithOne().HasForeignKey("CustomerId").OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Assets).HasField("_assets").AutoInclude();

        b.HasIndex(x => new { x.TenantId, x.Document }).HasFilter("document IS NOT NULL");
        b.HasIndex(x => new { x.TenantId, x.Phone }).HasFilter("phone IS NOT NULL");
        b.HasIndex(x => new { x.TenantId, x.Email }).HasFilter("email IS NOT NULL");
    }
}

internal sealed class CustomerAssetConfiguration : IEntityTypeConfiguration<CustomerAsset>
{
    public void Configure(EntityTypeBuilder<CustomerAsset> b)
    {
        b.ToTable("assets");
        b.HasKey(x => x.Id);
        b.Property(x => x.AssetType).HasMaxLength(40);
        b.Property(x => x.Name).HasMaxLength(120);
        b.Property<Dictionary<string, string>>("_fields").HasColumnName("fields").HasJsonConversion();
        b.Ignore(x => x.Fields);
        b.Ignore(x => x.SearchKey);
    }
}

internal sealed class CustomerRepository(CustomersDbContext db) : ICustomerRepository
{
    public Task<Customer?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Customers.SingleOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<IReadOnlyList<(Customer Customer, DateTimeOffset CreatedAt)>> ListActiveAsync(IReadOnlyCollection<Guid>? ids, int take, CancellationToken cancellationToken)
    {
        var q = db.Customers.AsNoTracking().Where(c => c.Status == CustomerStatus.Active);
        if (ids is not null)
        {
            var list = ids.ToList();
            q = q.Where(c => list.Contains(c.Id));
        }

        var rows = await q.OrderBy(c => c.Name).Take(take).Select(c => new { Customer = c, CreatedAt = EF.Property<DateTimeOffset>(c, "created_at") }).ToListAsync(cancellationToken);
        return rows.Select(r => (r.Customer, r.CreatedAt)).ToList();
    }

    public async Task<PagedResult<Customer>> SearchAsync(string? text, string? tag, bool includeInactive, PageRequest page, CancellationToken cancellationToken)
    {
        var query = db.Customers.AsNoTracking().Where(c => c.Status != CustomerStatus.Merged && c.Status != CustomerStatus.Anonymized);
        if (!includeInactive)
        {
            query = query.Where(c => c.Status == CustomerStatus.Active);
        }

        if (!string.IsNullOrWhiteSpace(text))
        {
            var normalizedText = Normalize.RemoveDiacritics(text.Trim()).ToLowerInvariant();

            // Sem letras (telefone, CPF/CNPJ formatados): um único termo só com os dígitos.
            var terms = !normalizedText.Any(char.IsLetter) && Normalize.DigitsOnly(normalizedText).Length >= 4
                ? [Normalize.DigitsOnly(normalizedText)]
                : normalizedText.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            foreach (var raw in terms)
            {
                // Telefones e documentos: compara só os dígitos ("(11) 98765" → "1198765").
                var digits = Normalize.DigitsOnly(raw);
                var term = digits.Length >= 4 && digits.Length >= raw.Count(char.IsLetterOrDigit) - 1 ? digits : raw.Replace("-", string.Empty, StringComparison.Ordinal);
                var like = $"%{term}%";
                query = query.Where(c => EF.Functions.Like(EF.Property<string>(c, CustomersDbContext.SearchText), like));
            }
        }

        if (!string.IsNullOrWhiteSpace(tag))
        {
            var normalized = tag.Trim().ToLowerInvariant();
            query = query.Where(c => EF.Property<List<string>>(c, "_tags").Contains(normalized));
        }

        var total = await query.LongCountAsync(cancellationToken);
        var items = await query.OrderBy(c => c.Name).Skip(page.Skip).Take(page.SafePageSize).ToListAsync(cancellationToken);
        return new PagedResult<Customer>(items, page.SafePage, page.SafePageSize, total);
    }

    public async Task<IReadOnlyList<Customer>> FindDuplicatesAsync(string? document, string? phone, string? email, Guid? exceptId, CancellationToken cancellationToken)
    {
        if (document is null && phone is null && email is null)
        {
            return [];
        }

        return await db.Customers.AsNoTracking()
            .Where(c => c.Id != exceptId && c.Status != CustomerStatus.Merged && c.Status != CustomerStatus.Anonymized)
            .Where(c => (document != null && c.Document == document) || (phone != null && (c.Phone == phone || c.SecondaryPhone == phone)) || (email != null && c.Email == email))
            .Take(10)
            .ToListAsync(cancellationToken);
    }

    public void Add(Customer customer) => db.Customers.Add(customer);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

internal sealed class CustomersDbContextDesignFactory : IDesignTimeDbContextFactory<CustomersDbContext>
{
    public CustomersDbContext CreateDbContext(string[] args)
    {
        var services = new ServiceCollection().AddOrbeInfrastructure().BuildServiceProvider();
        var options = new DbContextOptionsBuilder<CustomersDbContext>()
            .UseNpgsql("Host=localhost;Database=orbe", o => o.MigrationsHistoryTable("__ef_migrations_history", CustomersModuleInfo.Schema))
            .UseSnakeCaseNamingConvention()
            .Options;
        return new CustomersDbContext(options, services);
    }
}

public sealed class CustomersModule : IModule, IModuleMigrator
{
    public string Code => CustomersModuleInfo.Code;

    public bool IsCore => true;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<CustomersDbContext>(CustomersModuleInfo.Schema, sp => sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString);
        services.AddScoped<ICustomerRepository, CustomerRepository>();
        services.AddScoped<ICustomerQueries>(sp => new CustomerQueriesAdapter(sp.GetRequiredService<ICustomerRepository>(), sp.GetRequiredService<ITenantContext>()));
        services.AddHandlersFromAssembly(typeof(ICustomerRepository).Assembly);

        if (configuration.GetValue("Outbox:Enabled", true))
        {
            services.AddSingleton<IHostedService, OutboxProcessor<CustomersDbContext>>();
        }
    }

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        var g = api.MapGroup("/customers").WithTags("Customers");

        g.MapGet("/", async (string? q, string? tag, bool? includeInactive, int? page, int? pageSize, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new SearchCustomersQuery(q, tag, includeInactive ?? false, page ?? 1, pageSize ?? 25), ct)).ToHttp())
            .RequirePermission(CustomersPermissions.Read)
            .Produces<PagedResult<CustomerListItemDto>>()
            .WithName("SearchCustomers");

        g.MapGet("/{id:guid}", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new GetCustomerQuery(id), ct)).ToHttp())
            .RequirePermission(CustomersPermissions.Read)
            .Produces<CustomerDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithName("GetCustomer");

        g.MapPost("/", async (SaveCustomerCommand body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(body with { Id = null }, ct)).ToCreated(id => $"/api/v1/customers/{id}"))
            .RequirePermission(CustomersPermissions.Write)
            .Produces<Guid>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithName("CreateCustomer");

        g.MapPut("/{id:guid}", async (Guid id, SaveCustomerCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body with { Id = id }, ct)).ToHttp())
            .RequirePermission(CustomersPermissions.Write)
            .Produces<Guid>()
            .ProducesValidationProblem()
            .WithName("UpdateCustomer");

        g.MapPost("/{id:guid}/{action:regex(^(activate|deactivate)$)}", async (Guid id, string action, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new SetCustomerStatusCommand(id, action == "activate"), ct)).ToHttp())
            .RequirePermission(CustomersPermissions.Write)
            .Produces(StatusCodes.Status204NoContent)
            .WithName("SetCustomerStatus");

        g.MapGet("/{id:guid}/duplicates", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new FindDuplicatesQuery(id), ct)).ToHttp())
            .RequirePermission(CustomersPermissions.Read)
            .Produces<IReadOnlyList<CustomerListItemDto>>()
            .WithName("FindCustomerDuplicates");

        g.MapPost("/{id:guid}/addresses", async (Guid id, AddAddressRequest body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new AddAddressCommand(id, body.Label, body.Address, body.IsDefault), ct)).ToHttp())
            .RequirePermission(CustomersPermissions.Write)
            .Produces<Guid>()
            .ProducesValidationProblem()
            .WithName("AddCustomerAddress");

        g.MapDelete("/{id:guid}/addresses/{addressId:guid}", async (Guid id, Guid addressId, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new RemoveAddressCommand(id, addressId), ct)).ToHttp())
            .RequirePermission(CustomersPermissions.Write)
            .Produces(StatusCodes.Status204NoContent)
            .WithName("RemoveCustomerAddress");

        g.MapPost("/{id:guid}/assets", async (Guid id, SaveAssetRequest body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new SaveAssetCommand(id, null, body.AssetType, body.Name, body.Fields, true), ct)).ToHttp())
            .RequirePermission(CustomersPermissions.Write)
            .Produces<Guid>()
            .WithName("AddCustomerAsset");

        g.MapPut("/{id:guid}/assets/{assetId:guid}", async (Guid id, Guid assetId, SaveAssetRequest body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new SaveAssetCommand(id, assetId, body.AssetType, body.Name, body.Fields, body.IsActive ?? true), ct)).ToHttp())
            .RequirePermission(CustomersPermissions.Write)
            .Produces<Guid>()
            .WithName("UpdateCustomerAsset");

        g.MapPost("/{id:guid}/consents", async (Guid id, ConsentRequest body, IDispatcher d, CancellationToken ct) =>
                (await d.Send(new RecordConsentCommand(id, body.Purpose, body.Granted, body.Channel ?? "painel", body.Text), ct)).ToHttp())
            .RequirePermission(CustomersPermissions.Write)
            .Produces(StatusCodes.Status204NoContent)
            .WithName("RecordCustomerConsent");

        g.MapPost("/import", async (ImportCustomersCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(CustomersPermissions.Write)
            .Produces<CustomerImportResult>()
            .ProducesValidationProblem()
            .WithName("ImportCustomers");

        g.MapPost("/merge", async (MergeCustomersCommand body, IDispatcher d, CancellationToken ct) => (await d.Send(body, ct)).ToHttp())
            .RequirePermission(CustomersPermissions.Merge)
            .Produces(StatusCodes.Status204NoContent)
            .WithName("MergeCustomers");

        g.MapPost("/{id:guid}/anonymize", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new AnonymizeCustomerCommand(id), ct)).ToHttp())
            .RequirePermission(CustomersPermissions.Privacy)
            .Produces(StatusCodes.Status204NoContent)
            .WithName("AnonymizeCustomer");

        g.MapGet("/{id:guid}/export", async (Guid id, IDispatcher d, CancellationToken ct) => (await d.Send(new ExportCustomerDataQuery(id), ct)).ToHttp())
            .RequirePermission(CustomersPermissions.Privacy)
            .Produces<CustomerDto>()
            .WithName("ExportCustomerData");
    }

    public async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        await services.GetRequiredService<CustomersDbContext>().Database.MigrateAsync(cancellationToken);
}

internal sealed class CustomerQueriesAdapter(ICustomerRepository repository, ITenantContext tenant) : ICustomerQueries
{
    public async Task<CustomerSummary?> GetAsync(Guid customerId, CancellationToken cancellationToken) =>
        await repository.GetAsync(customerId, cancellationToken) is { } c ? new CustomerSummary(c.Id, c.Name, c.Document, c.Phone, c.Email) : null;

    private static readonly string[] SensitiveAssetKeys = ["unlock", "password", "senha", "pin"];

    public async Task<IReadOnlyList<CustomerDirectoryEntry>> ListDirectoryAsync(IReadOnlyCollection<Guid>? ids, CancellationToken cancellationToken) =>
        (await repository.ListActiveAsync(ids, 100_000, cancellationToken))
            .Select(x => new CustomerDirectoryEntry(x.Customer.Id, x.Customer.Name, x.Customer.Phone, x.Customer.Email, x.Customer.BirthDate, x.Customer.Tags,
                ConsentPurposes.All.Where(x.Customer.HasConsent).ToList(), x.CreatedAt))
            .ToList();

    public async Task<CustomerAssetSummary?> GetAssetAsync(Guid customerId, Guid assetId, CancellationToken cancellationToken)
    {
        var asset = (await repository.GetAsync(customerId, cancellationToken))?.Assets.FirstOrDefault(a => a.Id == assetId);
        if (asset is null)
        {
            return null;
        }

        // Campos sensíveis (senha/padrão do aparelho: "unlock" no preset) nunca saem do módulo de clientes.
        var fields = asset.Fields.Where(f => !SensitiveAssetKeys.Any(k => f.Key.Contains(k, StringComparison.OrdinalIgnoreCase)))
            .ToDictionary(f => f.Key, f => f.Value);
        return new CustomerAssetSummary(asset.Id, customerId, asset.AssetType, asset.Name, fields);
    }

    public async Task<bool> HasConsentAsync(Guid customerId, string purpose, CancellationToken cancellationToken) =>
        await repository.GetAsync(customerId, cancellationToken) is { } c && c.HasConsent(purpose);

    public async Task<CustomerSummary?> FindByContactAsync(string? email, string? phone, string? document, CancellationToken cancellationToken)
    {
        var duplicates = await repository.FindDuplicatesAsync(document, phone, email, null, cancellationToken);
        var match = duplicates.FirstOrDefault();
        return match is not null ? new CustomerSummary(match.Id, match.Name, match.Document, match.Phone, match.Email) : null;
    }

    public async Task<Guid> GetOrCreateCustomerAsync(string name, string? email, string? phone, string? document, CancellationToken cancellationToken)
    {
        var existing = await FindByContactAsync(email, phone, document, cancellationToken);
        if (existing is not null)
            return existing.Id;

        var tenantId = tenant.RequireTenantId();
        var customerResult = Customer.Create(tenantId, PersonType.Individual, name);
        if (customerResult.IsFailure)
            throw new InvalidOperationException($"Não foi possível criar cliente: {customerResult.Error.Code}");

        var customer = customerResult.Value;
        customer.UpdateProfile(
            PersonType.Individual,
            name,
            nickname: null,
            document: document,
            stateRegistration: null,
            birthDate: null,
            phone: phone,
            secondaryPhone: null,
            email: email,
            notes: null,
            origin: "storefront");

        repository.Add(customer);
        await repository.SaveChangesAsync(cancellationToken);
        return customer.Id;
    }
}

public sealed record AddAddressRequest(string Label, AddressDto Address, bool IsDefault);

public sealed record SaveAssetRequest(string AssetType, string Name, IReadOnlyDictionary<string, string> Fields, bool? IsActive);

public sealed record ConsentRequest(string Purpose, bool Granted, string? Channel, string? Text);
