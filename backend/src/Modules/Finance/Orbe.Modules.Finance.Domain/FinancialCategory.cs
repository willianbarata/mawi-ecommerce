using Orbe.SharedKernel.Domain;

namespace Orbe.Modules.Finance.Domain;

public sealed class FinancialCategory : AggregateRoot<Guid>
{
    private FinancialCategory()
    {
    }

    public FinancialCategory(
        Guid tenantId,
        string name,
        CategoryType type,
        string? color = null)
        : base(Ids.New(), tenantId)
    {
        Name = string.IsNullOrWhiteSpace(name) ? throw new ArgumentException("Nome é obrigatório.", nameof(name)) : name.Trim();
        Type = type;
        IsActive = true;
        Color = string.IsNullOrWhiteSpace(color) ? null : color.Trim();
        CreatedAt = DateTimeOffset.UtcNow;
    }

    public string Name { get; private set; } = string.Empty;

    public CategoryType Type { get; private set; }

    public bool IsActive { get; private set; }

    public string? Color { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public void Update(string name, string? color)
    {
        Name = string.IsNullOrWhiteSpace(name) ? throw new ArgumentException("Nome é obrigatório.", nameof(name)) : name.Trim();
        Color = string.IsNullOrWhiteSpace(color) ? null : color.Trim();
    }

    public void Deactivate() => IsActive = false;

    public void Activate() => IsActive = true;
}
