using Azure.Monitor.OpenTelemetry.Exporter;
using Gateway.Adapters.Gaap;
using Gateway.Adapters.OrderHarmony;
using Gateway.Adapters.Pilot;
using Gateway.Application.Diagnostics;
using Gateway.Application.UseCases;
using Gateway.Infrastructure.DependencyInjection;
using Gateway.Infrastructure.Persistence;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Azure.Functions.Worker.OpenTelemetry;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenTelemetry;
using OpenTelemetry.Trace;

// The async worker (ARCHITECTURE.md §8): everything reading off Service Bus —
// webhook delivery/retry, GAAP status synthesis, scheduled menu re-pull. Runs
// as Azure Functions on Flex Consumption rather than a hand-rolled
// BackgroundService, so drain-on-deploy and PeekLock complete/abandon come
// from the platform (ARCHITECTURE.md §14).
var builder = FunctionsApplication.CreateBuilder(args);

builder.ConfigureFunctionsWebApplication();

// CreateBuilder already loads appsettings + environment. Re-adding JSON here
// would overlay empty ConnectionStrings:Gateway from appsettings.json and wipe
// Azure app settings (outbox then never publishes).
if (builder.Environment.IsDevelopment())
{
    builder.Configuration.AddUserSecrets(typeof(Program).Assembly, optional: true);
}

builder.Services.AddGatewayInfrastructure(builder.Configuration);
builder.Services.AddOrderHarmonyChannel();
builder.Services.AddGaapAdapter(builder.Configuration);
builder.Services.AddPilotAdapter(builder.Configuration);
builder.Services.AddScoped<StatusSyncUseCase>();
builder.Services.AddScoped<MenuSyncUseCase>();
builder.Services.AddScoped<ItemAvailabilityUseCase>();

if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("APPLICATIONINSIGHTS_CONNECTION_STRING")))
{
    builder.Services.AddOpenTelemetry()
        .UseFunctionsWorkerDefaults()
        .WithTracing(tracing => tracing
            .AddSource(GatewayTelemetry.SourceName)
            .AddHttpClientInstrumentation()) // Pilot/GAAP calls and Order Harmony webhooks as dependencies
        .UseAzureMonitorExporter();
}

var host = builder.Build();
await DevelopmentHost.InitializeAsync(
    host.Services,
    host.Services.GetRequiredService<IConfiguration>(),
    host.Services.GetRequiredService<IHostEnvironment>().IsDevelopment());
host.Run();
