namespace Orbe.Application.Abstractions;

/// <summary>
/// Rotina periódica de um módulo executada para cada empresa ativa pelo Worker (lembretes, OS preventivas, campanhas,
/// NPS, vencimento de pontos...). Roda num escopo com o tenant definido (filtro global + RLS) e deve ser idempotente:
/// pode repetir depois de um reinício do Worker.
/// </summary>
public interface ITenantRoutine
{
    /// <summary>Nome estável (registro de execução e logs).</summary>
    string Name { get; }

    /// <summary>Intervalo mínimo entre execuções para a mesma empresa.</summary>
    TimeSpan Interval { get; }

    Task RunAsync(CancellationToken cancellationToken);
}

/// <summary>Empresas que recebem as rotinas (ativas, em teste ou com pagamento pendente).</summary>
public interface IActiveTenantDirectory
{
    Task<IReadOnlyList<Guid>> ListActiveAsync(CancellationToken cancellationToken);
}
