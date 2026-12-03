using Gateway.Application.Ports;
using Gateway.Domain.Capabilities;
using Gateway.Domain.Enums;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Gateway.Adapters.Pilot;

public static class PilotServiceCollectionExtensions
{
    /// <summary>Registers the same Pilot adapter for UAT and Live. The store's
    /// <c>PosType</c> selects <see cref="PilotOptions.UatBaseUrl"/> or
    /// <see cref="PilotOptions.LiveBaseUrl"/>.</summary>
    public static IServiceCollection AddPilotAdapter(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<PilotOptions>(configuration.GetSection(PilotOptions.SectionName));
        services.AddHttpClient<PilotTokenProvider>();
        services.AddHttpClient<PilotApiClient>();

        foreach (var posType in new[] { PosType.Pilot, PosType.PilotLive })
        {
            services.AddKeyedScoped<IPosOrderAdapter, PilotOrderAdapter>(posType);
            services.AddKeyedScoped<IPosMenuAdapter, PilotMenuAdapter>(posType);
            services.AddKeyedScoped<IPosHealthAdapter, PilotHealthAdapter>(posType);
            services.AddKeyedSingleton<IPosCapabilities, PilotCapabilities>(posType);
        }

        return services;
    }
}
