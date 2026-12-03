using System.Diagnostics;
using Azure.Monitor.OpenTelemetry.AspNetCore;
using Gateway.Adapters.Gaap;
using Gateway.Adapters.OrderHarmony;
using Gateway.Adapters.Pilot;
using Gateway.Api.Auth;
using Gateway.Application.Diagnostics;
using Gateway.Application.UseCases;
using Gateway.Infrastructure.DependencyInjection;
using Gateway.Infrastructure.Health;
using Gateway.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using OpenTelemetry.Instrumentation.AspNetCore;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(args);

// The Order Harmony-facing surface — App Service, min 1 instance, hard timeouts
// (10s injection, 30s menu pull) mean this stays always-warm rather than
// scale-to-zero. See docs/architecture/ARCHITECTURE.md §8.
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddGatewayInfrastructure(builder.Configuration);
builder.Services.AddGatewayHealthChecks();

// Application Insights via OpenTelemetry (ARCHITECTURE.md §12). Off unless the App Service
// has APPLICATIONINSIGHTS_CONNECTION_STRING, so local dev and tests need nothing.
if (!string.IsNullOrWhiteSpace(builder.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"]))
{
    builder.Services.AddOpenTelemetry()
        .UseAzureMonitor()
        .WithTracing(tracing => tracing.AddSource(GatewayTelemetry.SourceName));

    // App Service pings /healthz every minute per instance — keep that out of telemetry.
    builder.Services.Configure<AspNetCoreTraceInstrumentationOptions>(options =>
        options.Filter = ctx => !ctx.Request.Path.StartsWithSegments("/healthz"));
}
builder.Services.AddOrderHarmonyChannel();
builder.Services.AddGaapAdapter(builder.Configuration);
builder.Services.AddPilotAdapter(builder.Configuration);

builder.Services.AddScoped<OrderInjectionUseCase>();
builder.Services.AddScoped<AcceptOrderUseCase>();
builder.Services.AddScoped<MenuSyncUseCase>();
builder.Services.AddScoped<HealthCheckUseCase>();
builder.Services.AddScoped<StatusSyncUseCase>();
builder.Services.AddScoped<DeviceEnrollmentUseCase>();
builder.Services.AddScoped<DeviceOrderActionUseCase>();
builder.Services.AddScoped<ItemAvailabilityUseCase>();

// Additional scheme — do not set DeviceToken as the default or LocationKey
// (Order Harmony certification) breaks. Device endpoints set this explicitly.
builder.Services
    .AddAuthentication()
    .AddScheme<DeviceTokenAuthenticationSchemeOptions, DeviceTokenAuthenticationHandler>(
        DeviceTokenAuthenticationDefaults.Scheme, _ => { });

var app = builder.Build();

await DevelopmentHost.InitializeAsync(app.Services, app.Configuration, app.Environment.IsDevelopment());

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

app.UseAuthentication();

// Tag the request span with the caller's store once auth has run (location key or
// device token both carry a store_id claim), so App Insights requests filter by store.
app.Use(async (context, next) =>
{
    await next();
    var storeId = context.User.FindFirst(GatewayTelemetry.Tags.StoreId)?.Value;
    if (storeId is not null)
    {
        Activity.Current?.SetTag(GatewayTelemetry.Tags.StoreId, storeId);
    }
});

app.UseAuthorization();

app.MapHealthChecks(GatewayHealthChecks.LivePath, new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks(GatewayHealthChecks.ReadyPath, new HealthCheckOptions { Predicate = r => r.Tags.Contains(GatewayHealthChecks.ReadyTag) }).AllowAnonymous();

app.MapControllers();

app.Run();

// Exposed for Gateway.Api.CertificationTests via WebApplicationFactory<Program>.
public partial class Program;
