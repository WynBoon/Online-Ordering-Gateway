using Azure.Monitor.OpenTelemetry.AspNetCore;
using Gateway.Adapters.Gaap;
using Gateway.Adapters.Pilot;
using Gateway.Application.Diagnostics;
using Gateway.Application.UseCases;
using Gateway.Infrastructure.DependencyInjection;
using Gateway.Infrastructure.Health;
using Gateway.Infrastructure.Persistence;
using Gateway.Portal.Components;
using Gateway.Portal.Services;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Identity.Web;
using Microsoft.Identity.Web.UI;
using MudBlazor.Services;
using OpenTelemetry.Instrumentation.AspNetCore;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(args);

// A separate App Service Plan from Gateway.Api by design — an internal Blazor
// app with stateful circuits doesn't belong sharing compute with the
// latency-sensitive, partner-facing API (ARCHITECTURE.md §8, UI-ARCHITECTURE.md).
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddMudServices();

// Internal-only: Microsoft Entra ID gives Authenticator MFA and Conditional
// Access without building any of it ourselves (ARCHITECTURE.md §13).
// Skipped when AzureAd:ClientId is empty so the portal can start locally
// before an app registration exists (docs/LOCAL-DEV.md).
var azureAd = builder.Configuration.GetSection("AzureAd");
var entraConfigured = !string.IsNullOrWhiteSpace(azureAd["ClientId"]);
if (entraConfigured)
{
    builder.Services
        .AddAuthentication(OpenIdConnectDefaults.AuthenticationScheme)
        .AddMicrosoftIdentityWebApp(azureAd);
    builder.Services.AddControllersWithViews().AddMicrosoftIdentityUI();
    builder.Services.AddAuthorization(options =>
    {
        options.FallbackPolicy = options.DefaultPolicy;
    });
}
else
{
    builder.Services.AddControllersWithViews();
    builder.Services.AddAuthorization();
}

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<AuthenticationStateProvider, PortalAuthenticationStateProvider>();
builder.Services.AddCascadingAuthenticationState();

// Direct DB access per the decided architecture — no internal API layer
// between the portal and its own database (UI-ARCHITECTURE.md, "Decided").
builder.Services.AddGatewayInfrastructure(builder.Configuration);
builder.Services.AddGatewayHealthChecks();

// Application Insights via OpenTelemetry (ARCHITECTURE.md §12). Off unless
// APPLICATIONINSIGHTS_CONNECTION_STRING is set on the App Service.
if (!string.IsNullOrWhiteSpace(builder.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"]))
{
    builder.Services.AddOpenTelemetry()
        .UseAzureMonitor()
        .WithTracing(tracing => tracing.AddSource(GatewayTelemetry.SourceName));

    builder.Services.Configure<AspNetCoreTraceInstrumentationOptions>(options =>
        options.Filter = ctx => !ctx.Request.Path.StartsWithSegments("/healthz"));
}

// Needed for the onboarding wizard's "test connection" step, which calls the
// POS health adapters directly (UI-ARCHITECTURE.md, decision 6).
builder.Services.AddGaapAdapter(builder.Configuration);
builder.Services.AddPilotAdapter(builder.Configuration);
builder.Services.AddScoped<StatusSyncUseCase>();
builder.Services.AddScoped<MenuSyncUseCase>();
builder.Services.AddScoped<ItemAvailabilityUseCase>();
builder.Services.AddScoped<OrderInjectionUseCase>();
builder.Services.AddScoped<AcceptOrderUseCase>();
builder.Services.AddScoped<DeviceEnrollmentUseCase>();
builder.Services.AddScoped<DeviceOrderActionUseCase>();

// Live feed: Service Bus topic subscription fanned out in-process to connected
// Blazor circuits — no Azure SignalR Service backplane while the portal runs
// as a single instance (UI-ARCHITECTURE.md, "Decided").
builder.Services.AddSingleton<LiveOrderFeedService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<LiveOrderFeedService>());
builder.Services.AddScoped<PlatformHealthService>();
builder.Services.AddScoped<PortalDbGate>();

var app = builder.Build();

await DevelopmentHost.InitializeAsync(app.Services, app.Configuration, app.Environment.IsDevelopment());

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();

app.UseStaticFiles();
app.UseAntiforgery();

// Anonymous so App Service Health Check works once Entra's fallback policy is on.
app.MapHealthChecks(GatewayHealthChecks.LivePath, new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks(GatewayHealthChecks.ReadyPath, new HealthCheckOptions { Predicate = r => r.Tags.Contains(GatewayHealthChecks.ReadyTag) }).AllowAnonymous();

app.MapControllers();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
