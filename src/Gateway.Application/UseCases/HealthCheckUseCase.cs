using System.Diagnostics;
using Gateway.Application.Diagnostics;
using Gateway.Application.Ports;
using Gateway.Application.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace Gateway.Application.UseCases;

/// <summary>Answers Order Harmony's <c>GET /health</c> — used for their connection
/// card, alerting, and before auto-pausing a location (doc 04 §2).</summary>
public sealed class HealthCheckUseCase(IStoreRepository storeRepository, IServiceProvider serviceProvider)
{
    public async Task<HealthResult> CheckAsync(Guid storeId, CancellationToken ct)
    {
        using var activity = GatewayTelemetry.Start("pos.health", ActivityKind.Client);
        activity?.SetTag(GatewayTelemetry.Tags.StoreId, storeId);

        var connection = await storeRepository.GetPosConnectionAsync(storeId, ct);
        if (connection is null)
        {
            activity.SetOutcome("unhealthy", "no_pos_connection");
            return new HealthResult { Healthy = false, Detail = "No POS connection configured." };
        }

        activity?.SetTag(GatewayTelemetry.Tags.PosType, connection.PosType.ToString());
        var adapter = serviceProvider.GetRequiredKeyedService<IPosHealthAdapter>(connection.PosType);
        var result = await adapter.PingAsync(connection, ct);
        if (result.Healthy)
        {
            activity.SetOutcome("healthy");
        }
        else
        {
            activity.SetOutcome("unhealthy", "pos_unreachable");
        }

        return result;
    }
}
