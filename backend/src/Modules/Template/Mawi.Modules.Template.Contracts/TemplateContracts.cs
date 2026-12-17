using Mawi.SharedKernel.Events;

namespace Mawi.Modules.Template.Contracts;

/// <summary>Código do módulo (usado em RequireModule e no licenciamento).</summary>
public static class TemplateModuleInfo
{
    public const string Code = "template";
    public const string Schema = "template";
}

/// <summary>Permissões do módulo (formato &lt;modulo&gt;.&lt;recurso&gt;.&lt;acao&gt;).</summary>
public static class TemplatePermissions
{
    public const string ItemsRead = "template.items.read";
    public const string ItemsWrite = "template.items.write";
}

/// <summary>Evento de integração publicado para outros módulos.</summary>
public sealed record TemplateItemCreatedIntegrationEvent(Guid TenantId, Guid ItemId, string Name) : IntegrationEvent(TenantId);
