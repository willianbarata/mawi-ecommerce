using Mawi.Application.Abstractions;
using Mawi.Application.Events;
using Mawi.Application.Messaging;
using Mawi.Application.Pagination;
using Mawi.Modules.Customers.Contracts;
using Mawi.Modules.Customers.Domain;
using Mawi.SharedKernel.Results;
using Mawi.SharedKernel.Time;
using Mawi.SharedKernel.ValueObjects;

namespace Mawi.Modules.Customers.Application;

// ---------- Portas ----------

public interface ICustomerRepository
{
    Task<Customer?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Ativos com a data de cadastro (diretório do CRM).</summary>
    Task<IReadOnlyList<(Customer Customer, DateTimeOffset CreatedAt)>> ListActiveAsync(IReadOnlyCollection<Guid>? ids, int take, CancellationToken cancellationToken);

    Task<PagedResult<Customer>> SearchAsync(string? text, string? tag, bool includeInactive, PageRequest page, CancellationToken cancellationToken);

    /// <summary>Possíveis duplicados por documento, celular ou e-mail (RN-CUS-02).</summary>
    Task<IReadOnlyList<Customer>> FindDuplicatesAsync(string? document, string? phone, string? email, Guid? exceptId, CancellationToken cancellationToken);

    void Add(Customer customer);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

// ---------- DTOs ----------

public sealed record AddressDto(string ZipCode, string Street, string Number, string? Complement, string District, string City, string State, string? Reference);

public sealed record CustomerAddressDto(Guid Id, string Label, AddressDto Address, bool IsDefault);

public sealed record AssetDto(Guid Id, string AssetType, string Name, IReadOnlyDictionary<string, string> Fields, bool IsActive);

public sealed record ConsentDto(string Purpose, bool Granted, DateTimeOffset At, string Channel, string? Text);

public sealed record CustomerListItemDto(Guid Id, string Type, string Name, string? Nickname, string? Document, string? Phone, string? Email, IReadOnlyList<string> Tags, int Assets, string Status);

public sealed record CustomerDto(
    Guid Id,
    string Type,
    string Name,
    string? Nickname,
    string? Document,
    string? StateRegistration,
    DateOnly? BirthDate,
    string? Phone,
    string? SecondaryPhone,
    string? Email,
    string? Notes,
    string? Origin,
    decimal? CreditLimit,
    Guid? PriceListId,
    string Status,
    Guid? MergedIntoId,
    IReadOnlyList<string> Tags,
    IReadOnlyDictionary<string, string> CustomFields,
    IReadOnlyList<CustomerAddressDto> Addresses,
    IReadOnlyList<AssetDto> Assets,
    IReadOnlyList<ConsentDto> Consents,
    IReadOnlyDictionary<string, bool> ActiveConsents);

internal static class CustomerMapping
{
    public static CustomerListItemDto ToListItem(Customer c) =>
        new(c.Id, c.Type.ToString(), c.Name, c.Nickname, c.Document, c.Phone, c.Email, c.Tags, c.Assets.Count(a => a.IsActive), c.Status.ToString());

    public static CustomerDto ToDto(Customer c) => new(
        c.Id,
        c.Type.ToString(),
        c.Name,
        c.Nickname,
        c.Document,
        c.StateRegistration,
        c.BirthDate,
        c.Phone,
        c.SecondaryPhone,
        c.Email,
        c.Notes,
        c.Origin,
        c.CreditLimit,
        c.PriceListId,
        c.Status.ToString(),
        c.MergedIntoId,
        c.Tags,
        c.CustomFields,
        c.Addresses.Select(a => new CustomerAddressDto(a.Id, a.Label, new AddressDto(a.Address.ZipCode, a.Address.Street, a.Address.Number, a.Address.Complement, a.Address.District, a.Address.City, a.Address.State, a.Address.Reference), a.IsDefault)).ToList(),
        c.Assets.Select(a => new AssetDto(a.Id, a.AssetType, a.Name, a.Fields, a.IsActive)).ToList(),
        c.Consents.OrderByDescending(x => x.At).Select(x => new ConsentDto(x.Purpose, x.Granted, x.At, x.Channel, x.Text)).ToList(),
        ConsentPurposes.All.ToDictionary(p => p, c.HasConsent));
}

// ---------- Cadastro ----------

public sealed record SaveCustomerCommand(
    Guid? Id,
    string Type,
    string Name,
    string? Nickname = null,
    string? Document = null,
    string? StateRegistration = null,
    DateOnly? BirthDate = null,
    string? Phone = null,
    string? SecondaryPhone = null,
    string? Email = null,
    string? Notes = null,
    string? Origin = null,
    decimal? CreditLimit = null,
    Guid? PriceListId = null,
    IReadOnlyList<string>? Tags = null,
    IReadOnlyDictionary<string, string>? CustomFields = null,
    bool AllowDuplicate = false) : ICommand<Guid>;

public sealed record DuplicateWarning(IReadOnlyList<CustomerListItemDto> Candidates);

internal sealed class SaveCustomerHandler(ITenantContext tenant, ICustomerRepository repository, IEventBus bus) : ICommandHandler<SaveCustomerCommand, Guid>
{
    public async Task<Result<Guid>> Handle(SaveCustomerCommand r, CancellationToken cancellationToken)
    {
        var type = Enum.TryParse<PersonType>(r.Type, true, out var t) ? t : PersonType.Individual;
        Customer customer;
        var isNew = r.Id is null;
        if (r.Id is { } id)
        {
            var found = await repository.GetAsync(id, cancellationToken);
            if (found is null || found.Status is CustomerStatus.Merged or CustomerStatus.Anonymized)
            {
                return CustomerErrors.NotFound;
            }

            customer = found;
        }
        else
        {
            var created = Customer.Create(tenant.RequireTenantId(), type, r.Name);
            if (created.IsFailure)
            {
                return created.Error;
            }

            customer = created.Value;
        }

        var profile = customer.UpdateProfile(type, r.Name, r.Nickname, r.Document, r.StateRegistration, r.BirthDate, r.Phone, r.SecondaryPhone, r.Email, r.Notes, r.Origin);
        if (profile.IsFailure)
        {
            return profile.Error;
        }

        var commercial = customer.SetCommercial(r.CreditLimit, r.PriceListId);
        if (commercial.IsFailure)
        {
            return commercial.Error;
        }

        customer.SetTags(r.Tags ?? customer.Tags);
        if (r.CustomFields is not null)
        {
            customer.SetCustomFields(r.CustomFields);
        }

        // RN-CUS-02: documento repetido é conflito; celular/e-mail repetido é aviso (pode confirmar).
        var duplicates = await repository.FindDuplicatesAsync(customer.Document, customer.Phone, customer.Email, isNew ? null : customer.Id, cancellationToken);
        if (customer.Document is not null && duplicates.Any(d => d.Document == customer.Document))
        {
            return CustomerErrors.DocumentDuplicated;
        }

        if (duplicates.Count > 0 && !r.AllowDuplicate)
        {
            return Error.Conflict("customers.possible_duplicate", $"Já existe cliente com o mesmo celular ou e-mail: {string.Join(", ", duplicates.Take(3).Select(d => d.Name))}. Confirme para cadastrar mesmo assim ou mescle os cadastros.");
        }

        if (isNew)
        {
            repository.Add(customer);
            bus.Publish(new CustomerCreatedIntegrationEvent(customer.TenantId, customer.Id, customer.Name));
        }

        await repository.SaveChangesAsync(cancellationToken);
        return customer.Id;
    }
}

public sealed record GetCustomerQuery(Guid Id) : IQuery<CustomerDto>;

internal sealed class GetCustomerHandler(ICustomerRepository repository) : IQueryHandler<GetCustomerQuery, CustomerDto>
{
    public async Task<Result<CustomerDto>> Handle(GetCustomerQuery request, CancellationToken cancellationToken) =>
        await repository.GetAsync(request.Id, cancellationToken) is { } c ? CustomerMapping.ToDto(c) : CustomerErrors.NotFound;
}

/// <summary>RN-CUS-03: busca por nome, telefone em qualquer formato, documento, e-mail, placa, IMEI, nome do pet.</summary>
public sealed record SearchCustomersQuery(string? Q, string? Tag, bool IncludeInactive = false, int Page = 1, int PageSize = 25) : IQuery<PagedResult<CustomerListItemDto>>;

internal sealed class SearchCustomersHandler(ICustomerRepository repository) : IQueryHandler<SearchCustomersQuery, PagedResult<CustomerListItemDto>>
{
    public async Task<Result<PagedResult<CustomerListItemDto>>> Handle(SearchCustomersQuery r, CancellationToken cancellationToken)
    {
        var page = await repository.SearchAsync(r.Q, r.Tag, r.IncludeInactive, new PageRequest(r.Page, r.PageSize), cancellationToken);
        return new PagedResult<CustomerListItemDto>(page.Items.Select(CustomerMapping.ToListItem).ToList(), page.Page, page.PageSize, page.TotalCount);
    }
}

public sealed record FindDuplicatesQuery(Guid CustomerId) : IQuery<IReadOnlyList<CustomerListItemDto>>;

internal sealed class FindDuplicatesHandler(ICustomerRepository repository) : IQueryHandler<FindDuplicatesQuery, IReadOnlyList<CustomerListItemDto>>
{
    public async Task<Result<IReadOnlyList<CustomerListItemDto>>> Handle(FindDuplicatesQuery request, CancellationToken cancellationToken)
    {
        var customer = await repository.GetAsync(request.CustomerId, cancellationToken);
        if (customer is null)
        {
            return CustomerErrors.NotFound;
        }

        IReadOnlyList<CustomerListItemDto> list = (await repository.FindDuplicatesAsync(customer.Document, customer.Phone, customer.Email, customer.Id, cancellationToken))
            .Select(CustomerMapping.ToListItem).ToList();
        return Result.Success(list);
    }
}

// ---------- Endereços, ativos e consentimentos ----------

public sealed record AddAddressCommand(Guid CustomerId, string Label, AddressDto Address, bool IsDefault) : ICommand<Guid>;

internal sealed class AddAddressHandler(ICustomerRepository repository) : ICommandHandler<AddAddressCommand, Guid>
{
    public async Task<Result<Guid>> Handle(AddAddressCommand r, CancellationToken cancellationToken)
    {
        var customer = await repository.GetAsync(r.CustomerId, cancellationToken);
        if (customer is null)
        {
            return CustomerErrors.NotFound;
        }

        var address = Address.Create(r.Address.ZipCode, r.Address.Street, r.Address.Number, r.Address.District, r.Address.City, r.Address.State, r.Address.Complement, r.Address.Reference);
        if (address.IsFailure)
        {
            return address.Error;
        }

        var added = customer.AddAddress(r.Label, address.Value, r.IsDefault);
        await repository.SaveChangesAsync(cancellationToken);
        return added.Id;
    }
}

public sealed record RemoveAddressCommand(Guid CustomerId, Guid AddressId) : ICommand;

internal sealed class RemoveAddressHandler(ICustomerRepository repository) : ICommandHandler<RemoveAddressCommand>
{
    public async Task<Result> Handle(RemoveAddressCommand r, CancellationToken cancellationToken)
    {
        var customer = await repository.GetAsync(r.CustomerId, cancellationToken);
        if (customer is null)
        {
            return CustomerErrors.NotFound;
        }

        var result = customer.RemoveAddress(r.AddressId);
        if (result.IsSuccess)
        {
            await repository.SaveChangesAsync(cancellationToken);
        }

        return result;
    }
}

public sealed record SaveAssetCommand(Guid CustomerId, Guid? AssetId, string AssetType, string Name, IReadOnlyDictionary<string, string> Fields, bool IsActive = true) : ICommand<Guid>;

internal sealed class SaveAssetHandler(ICustomerRepository repository) : ICommandHandler<SaveAssetCommand, Guid>
{
    public async Task<Result<Guid>> Handle(SaveAssetCommand r, CancellationToken cancellationToken)
    {
        var customer = await repository.GetAsync(r.CustomerId, cancellationToken);
        if (customer is null)
        {
            return CustomerErrors.NotFound;
        }

        Guid id;
        if (r.AssetId is { } assetId)
        {
            var updated = customer.UpdateAsset(assetId, r.Name, r.Fields, r.IsActive);
            if (updated.IsFailure)
            {
                return updated.Error;
            }

            id = assetId;
        }
        else
        {
            var added = customer.AddAsset(r.AssetType, r.Name, r.Fields);
            if (added.IsFailure)
            {
                return added.Error;
            }

            id = added.Value.Id;
        }

        await repository.SaveChangesAsync(cancellationToken);
        return id;
    }
}

public sealed record RecordConsentCommand(Guid CustomerId, string Purpose, bool Granted, string Channel, string? Text) : ICommand;

internal sealed class RecordConsentHandler(ICustomerRepository repository, IClock clock, IEventBus bus) : ICommandHandler<RecordConsentCommand>
{
    public async Task<Result> Handle(RecordConsentCommand r, CancellationToken cancellationToken)
    {
        if (!ConsentPurposes.All.Contains(r.Purpose))
        {
            return CustomerErrors.UnknownConsentPurpose;
        }

        var customer = await repository.GetAsync(r.CustomerId, cancellationToken);
        if (customer is null)
        {
            return CustomerErrors.NotFound;
        }

        customer.RecordConsent(r.Purpose, r.Granted, clock.UtcNow, string.IsNullOrWhiteSpace(r.Channel) ? "painel" : r.Channel, r.Text);
        bus.Publish(new CustomerConsentChangedIntegrationEvent(customer.TenantId, customer.Id, r.Purpose, r.Granted));
        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

// ---------- Mesclagem e LGPD ----------

public sealed record MergeCustomersCommand(Guid KeepId, Guid RemoveId) : ICommand;

internal sealed class MergeCustomersHandler(ICustomerRepository repository, IEventBus bus, IAuditLog audit) : ICommandHandler<MergeCustomersCommand>
{
    public async Task<Result> Handle(MergeCustomersCommand r, CancellationToken cancellationToken)
    {
        var keep = await repository.GetAsync(r.KeepId, cancellationToken);
        var remove = await repository.GetAsync(r.RemoveId, cancellationToken);
        if (keep is null || remove is null)
        {
            return CustomerErrors.NotFound;
        }

        var result = keep.MergeFrom(remove);
        if (result.IsFailure)
        {
            return result;
        }

        bus.Publish(new CustomersMergedIntegrationEvent(keep.TenantId, keep.Id, remove.Id));
        await repository.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync("customers.merged", "customer", keep.Id.ToString(), $"{remove.Name} mesclado em {keep.Name}", new { removed = remove.Id }, cancellationToken);
        return Result.Success();
    }
}

public sealed record AnonymizeCustomerCommand(Guid CustomerId) : ICommand;

internal sealed class AnonymizeCustomerHandler(ICustomerRepository repository, IClock clock, IAuditLog audit) : ICommandHandler<AnonymizeCustomerCommand>
{
    public async Task<Result> Handle(AnonymizeCustomerCommand r, CancellationToken cancellationToken)
    {
        var customer = await repository.GetAsync(r.CustomerId, cancellationToken);
        if (customer is null)
        {
            return CustomerErrors.NotFound;
        }

        customer.Anonymize(clock.UtcNow);
        await repository.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync("customers.anonymized", "customer", customer.Id.ToString(), "Dados do titular anonimizados (LGPD)", null, cancellationToken);
        return Result.Success();
    }
}

/// <summary>Exportação dos dados do titular (LGPD art. 18 — portabilidade).</summary>
public sealed record ExportCustomerDataQuery(Guid CustomerId) : IQuery<CustomerDto>;

internal sealed class ExportCustomerDataHandler(ICustomerRepository repository, IAuditLog audit) : IQueryHandler<ExportCustomerDataQuery, CustomerDto>
{
    public async Task<Result<CustomerDto>> Handle(ExportCustomerDataQuery r, CancellationToken cancellationToken)
    {
        var customer = await repository.GetAsync(r.CustomerId, cancellationToken);
        if (customer is null)
        {
            return CustomerErrors.NotFound;
        }

        await audit.RecordAsync("customers.data_exported", "customer", customer.Id.ToString(), "Exportação de dados do titular", null, cancellationToken);
        return CustomerMapping.ToDto(customer);
    }
}

public sealed record SetCustomerStatusCommand(Guid CustomerId, bool Active) : ICommand;

internal sealed class SetCustomerStatusHandler(ICustomerRepository repository) : ICommandHandler<SetCustomerStatusCommand>
{
    public async Task<Result> Handle(SetCustomerStatusCommand r, CancellationToken cancellationToken)
    {
        var customer = await repository.GetAsync(r.CustomerId, cancellationToken);
        if (customer is null)
        {
            return CustomerErrors.NotFound;
        }

        if (r.Active)
        {
            customer.Activate();
        }
        else
        {
            customer.Deactivate();
        }

        await repository.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
