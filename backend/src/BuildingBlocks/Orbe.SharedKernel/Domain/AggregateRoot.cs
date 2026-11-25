namespace Orbe.SharedKernel.Domain;

/// <summary>
/// Raiz de agregado: única porta de entrada para alterar o agregado.
/// Pertence sempre a um tenant (docs/10-arquitetura.md §6).
/// </summary>
public abstract class AggregateRoot<TId> : Entity<TId>, IHasDomainEvents, IMultiTenant
    where TId : notnull
{
    private readonly List<IDomainEvent> _domainEvents = [];

    protected AggregateRoot(TId id, Guid tenantId)
        : base(id)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("TenantId é obrigatório.", nameof(tenantId));
        }

        TenantId = tenantId;
    }

    protected AggregateRoot()
    {
    }

    public Guid TenantId { get; private set; }

    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    protected void Raise(IDomainEvent domainEvent) => _domainEvents.Add(domainEvent);
}
