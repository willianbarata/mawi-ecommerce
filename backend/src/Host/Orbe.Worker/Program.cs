using Orbe.Api;
using Orbe.Web;
using Quartz;
using Serilog;

// Worker: processa os Outbox de todos os módulos e os jobs agendados (Quartz).
// Em produção, a API roda com Outbox:Enabled=false e só o Worker entrega eventos.
var builder = WebApplication.CreateBuilder(args);
builder.Configuration["Outbox:Enabled"] = "true";

builder.Host.UseSerilog((context, configuration) => configuration
    .ReadFrom.Configuration(context.Configuration)
    .Enrich.FromLogContext()
    .WriteTo.Console());

builder.Services.AddOrbeWeb(builder.Configuration, ModuleCatalog.All);
builder.Services.AddQuartz();
builder.Services.AddQuartzHostedService(options => options.WaitForJobsToComplete = true);

var app = builder.Build();
app.MapHealthChecks("/health/live");
await app.RunAsync();
