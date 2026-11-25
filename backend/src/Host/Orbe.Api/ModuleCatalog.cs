using Orbe.Modules.Template.Infrastructure;
using Orbe.Web.Modules;

namespace Orbe.Api;

/// <summary>Lista de módulos compostos neste host. Novo módulo = uma linha aqui.</summary>
public static class ModuleCatalog
{
    public static IReadOnlyList<IModule> All { get; } =
    [
        new TemplateModule(),
    ];
}
