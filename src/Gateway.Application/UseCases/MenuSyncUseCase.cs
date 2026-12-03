using System.Diagnostics;
using Gateway.Application.Diagnostics;
using Gateway.Application.Ports;
using Gateway.Application.Repositories;
using Gateway.Domain.Menu;
using Microsoft.Extensions.DependencyInjection;

namespace Gateway.Application.UseCases;

/// <summary>Answers Order Harmony's <c>GET /menu</c> — reshapes the POS catalogue on
/// every call, no persisted mapping in between (ARCHITECTURE.md §7).</summary>
public sealed class MenuSyncUseCase(
    IStoreRepository storeRepository,
    IStoreItemAvailabilityRepository availability,
    IServiceProvider serviceProvider)
{
    public async Task<CanonicalMenu?> GetMenuAsync(Guid storeId, CancellationToken ct)
    {
        var menu = await GetMenuUnfilteredAsync(storeId, ct);
        if (menu is null)
        {
            return null;
        }

        var blocked = (await availability.ListActiveAsync(storeId, DateTimeOffset.UtcNow, ct))
            .Select(a => a.ExternalProductId)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (blocked.Count == 0)
        {
            return menu;
        }

        foreach (var category in menu.Categories)
        {
            category.Products = category.Products
                .Where(p => !blocked.Contains(p.ExternalId))
                .ToList();
        }

        menu.Categories = menu.Categories.Where(c => c.Products.Count > 0).ToList();
        return menu;
    }

    public async Task<CanonicalMenu?> GetMenuUnfilteredAsync(Guid storeId, CancellationToken ct)
    {
        var connection = await storeRepository.GetPosConnectionAsync(storeId, ct);
        if (connection is null)
        {
            return null;
        }

        using var activity = GatewayTelemetry.Start("pos.get_menu", ActivityKind.Client);
        activity?.SetTag(GatewayTelemetry.Tags.StoreId, storeId);
        activity?.SetTag(GatewayTelemetry.Tags.PosType, connection.PosType.ToString());
        try
        {
            var adapter = serviceProvider.GetRequiredKeyedService<IPosMenuAdapter>(connection.PosType);
            var menu = await adapter.GetMenuAsync(connection, ct);
            activity.SetOutcome(menu is null ? "empty" : "success");
            return menu;
        }
        catch (Exception ex)
        {
            activity.RecordException(ex);
            throw;
        }
    }
}
