namespace Orbe.SharedKernel.Events;

/// <summary>
/// Evento publicado para outros módulos (docs/10-arquitetura.md §5.1 e §7.1).
/// Gravado no Outbox na mesma transação e entregue pelo menos uma vez:
/// consumidores devem ser idempotentes.
/// </summary>
public interface IIntegrationEvent
{
    Guid EventId { get; }

    DateTimeOffset OccurredAt { get; }

    Guid TenantId { get; }
}

public abstract record IntegrationEvent(Guid TenantId) : IIntegrationEvent
{
    public Guid EventId { get; init; } = Guid.CreateVersion7();

    public DateTimeOffset OccurredAt { get; init; } = DateTimeOffset.UtcNow;
}
