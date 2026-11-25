using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Orbe.Application;
using Orbe.Application.Messaging;
using Orbe.Infrastructure.Outbox;
using Orbe.Infrastructure.Persistence;
using Orbe.Modules.Template.Application.Items;
using Orbe.Modules.Template.Contracts;
using Orbe.Modules.Template.Domain.Items;
using Orbe.Modules.Template.Infrastructure.Persistence;
using Orbe.Web.Auth;
using Orbe.Web.Http;
using Orbe.Web.Idempotency;
using Orbe.Web.Modules;

namespace Orbe.Modules.Template.Infrastructure;

/// <summary>Registro do módulo modelo. Copie e renomeie ao criar um módulo novo.</summary>
public sealed class TemplateModule : IModule, IModuleMigrator
{
    public string Code => TemplateModuleInfo.Code;

    public bool IsCore => true;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddModuleDbContext<TemplateDbContext>(
            TemplateModuleInfo.Schema,
            sp => sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString);
        services.AddScoped<ITemplateItemRepository, TemplateItemRepository>();
        services.AddScoped<ITemplateItemQueries, TemplateItemQueries>();
        services.AddHandlersFromAssembly(typeof(ITemplateItemQueries).Assembly);
        services.AddScoped<ISeeder, TemplateSeeder>();
        if (configuration.GetValue("Outbox:Enabled", true))
        {
            services.AddSingleton<IHostedService, OutboxProcessor<TemplateDbContext>>();
        }
    }

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        var group = api.MapGroup("/template/items").WithTags("Template");

        group.MapGet("/", async (string? q, int? page, int? pageSize, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListTemplateItemsQuery(q, page ?? 1, pageSize ?? 25), ct)).ToHttp())
            .RequirePermission(TemplatePermissions.ItemsRead)
            .WithName("ListTemplateItems");

        group.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new GetTemplateItemQuery(id), ct)).ToHttp())
            .RequirePermission(TemplatePermissions.ItemsRead)
            .WithName("GetTemplateItem");

        group.MapPost("/", async (CreateTemplateItemRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new CreateTemplateItemCommand(body.Name, body.Description, body.Price), ct))
                    .ToCreated(id => $"/api/v1/template/items/{id}"))
            .RequirePermission(TemplatePermissions.ItemsWrite)
            .WithIdempotency(required: false)
            .WithName("CreateTemplateItem");

        group.MapPut("/{id:guid}", async (Guid id, CreateTemplateItemRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UpdateTemplateItemCommand(id, body.Name, body.Description, body.Price), ct)).ToHttp())
            .RequirePermission(TemplatePermissions.ItemsWrite)
            .WithName("UpdateTemplateItem");

        group.MapDelete("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DeleteTemplateItemCommand(id), ct)).ToHttp())
            .RequirePermission(TemplatePermissions.ItemsWrite)
            .WithName("DeleteTemplateItem");
    }

    public async Task MigrateAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var db = services.GetRequiredService<TemplateDbContext>();
        await db.Database.MigrateAsync(cancellationToken);
    }
}

public sealed record CreateTemplateItemRequest(string Name, string? Description, decimal Price);
