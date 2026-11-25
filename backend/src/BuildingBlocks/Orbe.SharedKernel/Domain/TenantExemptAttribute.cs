namespace Orbe.SharedKernel.Domain;

/// <summary>
/// Marca uma entidade global da plataforma, que NÃO pertence a um tenant
/// (ex.: planos, perfis de negócio, o próprio cadastro de tenants).
/// Uso excepcional: exige revisão no PR e justificativa na spec.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class TenantExemptAttribute : Attribute
{
}
