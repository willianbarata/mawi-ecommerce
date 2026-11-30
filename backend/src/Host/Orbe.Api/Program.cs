using Orbe.Api;
using Orbe.Web;
using Scalar.AspNetCore;
using Serilog;

var modules = ModuleCatalog.All;
var migrateOnly = args.Contains("migrate", StringComparer.OrdinalIgnoreCase);
var seedOnly = args.Contains("seed", StringComparer.OrdinalIgnoreCase);

var builder = WebApplication.CreateBuilder(args);

if (migrateOnly)
{
    // Migrações usam o usuário dono dos schemas; a aplicação usa orbe_app (sem BYPASSRLS).
    builder.Configuration["Database:ConnectionString"] = builder.Configuration["Database:MigrationsConnectionString"];
    builder.Configuration["Outbox:Enabled"] = "false";
}

if (seedOnly)
{
    builder.Configuration["Outbox:Enabled"] = "false";
}

builder.Host.UseSerilog((context, configuration) => configuration
    .ReadFrom.Configuration(context.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console());

builder.Services.AddOrbeWeb(builder.Configuration, modules);

// Em produção as rotinas por empresa rodam no Worker; em desenvolvimento podem rodar na própria API.
if (builder.Configuration.GetValue("Jobs:Enabled", false))
{
    builder.Services.AddSingleton<Orbe.Infrastructure.Jobs.TenantRoutinesBackgroundService>();
    builder.Services.AddHostedService(sp => sp.GetRequiredService<Orbe.Infrastructure.Jobs.TenantRoutinesBackgroundService>());
}

var app = builder.Build();

if (migrateOnly)
{
    await DatabaseMigrator.RunAsync(app.Services, modules, app.Logger);
    return;
}

if (seedOnly)
{
    // dotnet run -- seed --tenant <guid> --profile pizzaria
    await DataSeeder.RunAsync(app.Services, args, app.Logger);
    return;
}

app.UseSerilogRequestLogging();
app.UseOrbeWeb(modules);

if (app.Environment.IsDevelopment())
{
    app.MapScalarApiReference();
}

await app.RunAsync();

/// <summary>Exposto para os testes de integração (WebApplicationFactory).</summary>
public partial class Program;
