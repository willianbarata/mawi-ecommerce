using Orbe.SharedKernel.Domain;
using Orbe.SharedKernel.Results;
using Orbe.SharedKernel.ValueObjects;

namespace Orbe.Modules.Template.Domain.Items;

/// <summary>Id fortemente tipado (docs/11-convencoes.md §3).</summary>
public readonly record struct TemplateItemId(Guid Value)
{
    public static TemplateItemId New() => new(Ids.New());

    public override string ToString() => Value.ToString();
}

public enum TemplateItemStatus
{
    Active = 0,
    Inactive = 1,
}

public sealed record TemplateItemCreated(TemplateItemId ItemId, string Name) : DomainEvent;

/// <summary>
/// Agregado de exemplo. Copie este módulo ao criar um novo bounded context
/// e troque "Template"/"TemplateItem" pelos nomes do domínio.
/// </summary>
public sealed class TemplateItem : AggregateRoot<TemplateItemId>
{
    public const int NameMaxLength = 120;

    private TemplateItem()
    {
    }

    private TemplateItem(TemplateItemId id, Guid tenantId, string name, string? description, Money price)
        : base(id, tenantId)
    {
        Name = name;
        Description = description;
        Price = price;
        Status = TemplateItemStatus.Active;
    }

    public string Name { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    public Money Price { get; private set; }

    public TemplateItemStatus Status { get; private set; }

    public static Result<TemplateItem> Create(Guid tenantId, string name, string? description, decimal price)
    {
        var validation = Validate(name, price);
        if (validation.IsFailure)
        {
            return validation.Error;
        }

        var item = new TemplateItem(TemplateItemId.New(), tenantId, name.Trim(), Clean(description), Money.Brl(price));
        item.Raise(new TemplateItemCreated(item.Id, item.Name));
        return item;
    }

    public Result Update(string name, string? description, decimal price)
    {
        var validation = Validate(name, price);
        if (validation.IsFailure)
        {
            return validation;
        }

        Name = name.Trim();
        Description = Clean(description);
        Price = Money.Brl(price);
        return Result.Success();
    }

    public void Deactivate() => Status = TemplateItemStatus.Inactive;

    public void Activate() => Status = TemplateItemStatus.Active;

    private static Result Validate(string name, decimal price)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > NameMaxLength)
        {
            return TemplateItemErrors.InvalidName;
        }

        if (price < 0)
        {
            return TemplateItemErrors.NegativePrice;
        }

        return Result.Success();
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}

public static class TemplateItemErrors
{
    public static readonly Error InvalidName = Error.Validation("template.item.invalid_name", $"O nome é obrigatório e deve ter até {TemplateItem.NameMaxLength} caracteres.");
    public static readonly Error NegativePrice = Error.Validation("template.item.negative_price", "O preço não pode ser negativo.");
    public static readonly Error NotFound = Error.NotFound("template.item.not_found", "Item não encontrado.");
    public static readonly Error NameDuplicated = Error.Conflict("template.item.name_duplicated", "Já existe um item com este nome.");
}

/// <summary>Repositório de escrita do agregado.</summary>
public interface ITemplateItemRepository
{
    Task<TemplateItem?> GetAsync(TemplateItemId id, CancellationToken cancellationToken);

    Task<bool> NameExistsAsync(string name, TemplateItemId? exceptId, CancellationToken cancellationToken);

    void Add(TemplateItem item);

    void Remove(TemplateItem item);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
