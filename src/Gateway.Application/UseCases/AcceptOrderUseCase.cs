using System.Diagnostics;
using Gateway.Application.Diagnostics;
using Gateway.Application.Ports;
using Gateway.Application.Repositories;
using Gateway.Domain.Enums;
using Gateway.Domain.Orders;
using Gateway.Domain.Tenancy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Gateway.Application.UseCases;

/// <summary>Staff Accept: inject the held order into the POS, then webhook accepted.</summary>
public sealed class AcceptOrderUseCase(
    IStoreRepository storeRepository,
    IOrderRepository orderRepository,
    OrderInjectionUseCase injection,
    ILogger<AcceptOrderUseCase> logger)
{
    public async Task ExecuteAsync(Guid storeId, string orderRef, string? detail, CancellationToken ct)
    {
        using var activity = GatewayTelemetry.Start("order.accept");
        activity?.SetTag(GatewayTelemetry.Tags.StoreId, storeId);
        activity?.SetTag(GatewayTelemetry.Tags.OrderRef, orderRef);
        try
        {
            await ExecuteCoreAsync(storeId, orderRef, ct);
            activity.SetOutcome("success");
        }
        catch (Exception ex)
        {
            activity.RecordException(ex);
            throw;
        }
    }

    private async Task ExecuteCoreAsync(Guid storeId, string orderRef, CancellationToken ct)
    {
        var store = await storeRepository.GetByIdAsync(storeId, ct)
            ?? throw new InvalidOperationException("Store not found.");
        var connection = await storeRepository.GetPosConnectionAsync(storeId, ct)
            ?? throw new InvalidOperationException("Store has no POS connection configured.");
        var order = await orderRepository.GetByOrderRefAsync(orderRef, ct)
            ?? throw new InvalidOperationException($"Order {orderRef} was not found.");
        if (order.StoreId != storeId)
        {
            throw new InvalidOperationException($"Order {orderRef} was not found for this store.");
        }

        if (order.Status == OrderStatus.Accepted && !string.IsNullOrWhiteSpace(order.PosOrderId))
        {
            return;
        }

        if (order.Status != OrderStatus.Received)
        {
            throw new InvalidOperationException($"Order {orderRef} is {order.Status}, not waiting for accept.");
        }

        var result = await injection.InjectAndAcceptAsync(order, store, connection, ct);
        if (!result.Success)
        {
            logger.LogWarning("Accept POS inject failed for {OrderRef}: {Code} {Message}", orderRef, result.ErrorCode, result.ErrorMessage);
            throw new InvalidOperationException(result.ErrorMessage ?? "POS injection failed. Order is still waiting.");
        }
    }
}
