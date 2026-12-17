using Microsoft.Extensions.DependencyInjection;
using Mawi.Application.Messaging;
using Mawi.Modules.Template.Application.Items;
using Mawi.Modules.Template.Contracts;
using Mawi.Web.Modules;

namespace Mawi.Modules.Template.Infrastructure;

/// <summary>Dados de exemplo por perfil. Usa os próprios comandos (mesmas validações da API).</summary>
public sealed class TemplateSeeder : ISeeder
{
    private static readonly Dictionary<string, (string Name, decimal Price)[]> Samples = new(StringComparer.OrdinalIgnoreCase)
    {
        ["pizzaria"] = [("Pizza Calabresa", 49.90m), ("Pizza Marguerita", 47.90m), ("Refrigerante 2L", 14m)],
        ["varejo"] = [("Camiseta Básica", 59.90m), ("Calça Jeans", 149.90m)],
        ["barbearia"] = [("Corte masculino", 45m), ("Barba", 35m)],
    };

    public string Module => TemplateModuleInfo.Code;

    public async Task SeedAsync(IServiceProvider services, Guid tenantId, string profile, CancellationToken cancellationToken)
    {
        if (!Samples.TryGetValue(profile, out var items))
        {
            return;
        }

        var dispatcher = services.GetRequiredService<IDispatcher>();
        foreach (var (name, price) in items)
        {
            // Duplicado retorna conflito e é ignorado: idempotente.
            await dispatcher.Send(new CreateTemplateItemCommand(name, null, price), cancellationToken);
        }
    }
}
