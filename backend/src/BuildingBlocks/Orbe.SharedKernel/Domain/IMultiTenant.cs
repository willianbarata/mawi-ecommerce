namespace Orbe.SharedKernel.Domain;

/// <summary>Marca entidades isoladas por tenant (filtro global + RLS).</summary>
public interface IMultiTenant
{
    Guid TenantId { get; }
}
