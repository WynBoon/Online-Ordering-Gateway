using System.Diagnostics;
using System.Text.Json;
using Gateway.Application.Diagnostics;
using Gateway.Application.Ports;
using Gateway.Application.Repositories;
using Gateway.Domain.Enums;
using Gateway.Domain.Events;
using Gateway.Domain.Orders;
using Gateway.Domain.Outbox;
using Gateway.Domain.Tenancy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Gateway.Application.UseCases;

/// <summary>
/// Inbound POST /orders. Auto-accept stores inject the POS immediately.
/// Manual stores persist as Received and wait for AcceptOrderUseCase.
/// </summary>
public sealed class OrderInjectionUseCase(
    IStoreRepository storeRepository,
    IOrderRepository orderRepository,
    IOutboxRepository outboxRepository,
    IStoreItemAvailabilityRepository availability,
    IServiceProvider serviceProvider,
    ILogger<OrderInjectionUseCase> logger)
{
    public async Task<OrderInjectionResult> ExecuteAsync(CanonicalOrder order, CancellationToken ct)
    {
        using var activity = GatewayTelemetry.Start("order.inject");
        activity?.SetTag(GatewayTelemetry.Tags.StoreId, order.StoreId);
        activity?.SetTag(GatewayTelemetry.Tags.OrderRef, order.OrderRef);
        activity?.SetTag(GatewayTelemetry.Tags.ChannelType, order.SourceChannel);
        try
        {
            var result = await ExecuteCoreAsync(order, ct);
            RecordResult(activity, result);
            return result;
        }
        catch (Exception ex)
        {
            activity.RecordException(ex);
            throw;
        }
    }

    private async Task<OrderInjectionResult> ExecuteCoreAsync(CanonicalOrder order, CancellationToken ct)
    {
        var store = await storeRepository.GetByIdAsync(order.StoreId, ct);
        if (store is null)
        {
            return OrderInjectionResult.Fail("unknown_location", "Store not found.", retryable: false);
        }

        if (store.State != StoreState.Active)
        {
            logger.LogWarning("Rejected order {OrderRef} for store {StoreId} in state {State}", order.OrderRef, store.Id, store.State);
            return OrderInjectionResult.Fail("store_not_active", $"Store is {store.State}, not accepting orders.", retryable: false);
        }

        if (order.Items.Count == 0)
        {
            return OrderInjectionResult.Fail("invalid_payload", "Order must include at least one item.", retryable: false);
        }

        if (order.FulfillmentType == FulfillmentType.Delivery
            && (order.DeliveryAddress is null || string.IsNullOrWhiteSpace(order.DeliveryAddress.Line1)))
        {
            return OrderInjectionResult.Fail(
                "invalid_payload",
                "delivery_address.line1 is required for delivery orders.",
                retryable: false);
        }

        var connection = await storeRepository.GetPosConnectionAsync(store.Id, ct);
        if (connection is null)
        {
            return OrderInjectionResult.Fail("unknown_location", "Store has no POS connection configured.", retryable: false);
        }

        var unavailable = await RejectUnavailableAsync(order, ct);
        if (unavailable is not null)
        {
            return unavailable;
        }

        if (!store.AutoAcceptOrders)
        {
            order.Status = OrderStatus.Received;
            await orderRepository.SaveAsync(order, ct);
            await orderRepository.AppendEventAsync(new OrderEvent
            {
                StoreId = store.Id,
                OrderRef = order.OrderRef,
                EventId = Guid.NewGuid().ToString(),
                EventType = "order.received",
                Status = OrderStatus.Received,
                Outcome = "held",
                Detail = "Waiting for in-store accept before POS inject"
            }, ct);
            Activity.Current?.SetTag(GatewayTelemetry.Tags.ToStatus, nameof(OrderStatus.Received));
            return OrderInjectionResult.Ok();
        }

        return await InjectAndAcceptAsync(order, store, connection, ct);
    }

    private static void RecordResult(Activity? activity, OrderInjectionResult result)
    {
        if (result.Success)
        {
            activity.SetOutcome("success");
            return;
        }

        activity?.SetTag(GatewayTelemetry.Tags.Retryable, result.Retryable);
        activity.SetOutcome("rejected", result.ErrorCode ?? "unknown");
    }

    public async Task<OrderInjectionResult> InjectAndAcceptAsync(
        CanonicalOrder order,
        Store store,
        PosConnection connection,
        CancellationToken ct)
    {
        Activity.Current?.SetTag(GatewayTelemetry.Tags.PosType, connection.PosType.ToString());

        var unavailable = await RejectUnavailableAsync(order, ct);
        if (unavailable is not null)
        {
            return unavailable;
        }

        var adapter = serviceProvider.GetRequiredKeyedService<IPosOrderAdapter>(connection.PosType);
        var sw = Stopwatch.StartNew();
        PosOrderResult result;
        using (var posActivity = GatewayTelemetry.Start("pos.create_order", ActivityKind.Client))
        {
            posActivity?.SetTag(GatewayTelemetry.Tags.StoreId, store.Id);
            posActivity?.SetTag(GatewayTelemetry.Tags.OrderRef, order.OrderRef);
            posActivity?.SetTag(GatewayTelemetry.Tags.PosType, connection.PosType.ToString());
            try
            {
                result = await adapter.CreateOrderAsync(order, connection, ct);
            }
            catch (Exception ex)
            {
                posActivity.RecordException(ex);
                throw;
            }

            if (result.Success)
            {
                posActivity.SetOutcome("success");
            }
            else
            {
                posActivity?.SetTag(GatewayTelemetry.Tags.Retryable, result.Retryable);
                posActivity.SetOutcome("failed", result.ErrorCode ?? "pos_failure");
            }
        }

        sw.Stop();

        if (!result.Success)
        {
            logger.LogError(
                "Order {OrderRef} injection failed for store {StoreId} pos={PosType}: {ErrorCode} {ErrorMessage}",
                order.OrderRef, store.Id, connection.PosType, result.ErrorCode, result.ErrorMessage);

            var failed = new OrderEvent
            {
                StoreId = store.Id,
                OrderRef = order.OrderRef,
                EventId = Guid.NewGuid().ToString(),
                EventType = "order.injection_failed",
                Outcome = result.ErrorCode,
                Detail = PosOrderResult.Truncate(result.Detail ?? result.ErrorMessage),
                DurationMs = sw.ElapsedMilliseconds
            };
            await orderRepository.AppendEventAsync(failed, ct);
            await outboxRepository.EnqueueAsync(new OutboxMessage
            {
                SessionId = store.Id.ToString(),
                MessageType = "order.injection_failed",
                PayloadJson = JsonSerializer.Serialize(failed)
            }, ct);

            return OrderInjectionResult.Fail(result.ErrorCode ?? "pos_failure", result.ErrorMessage ?? "Injection failed.", result.Retryable);
        }

        order.PosOrderId = result.PosOrderId;
        order.Status = OrderStatus.Accepted;
        await orderRepository.SaveAsync(order, ct);

        var accepted = new OrderEvent
        {
            StoreId = store.Id,
            OrderRef = order.OrderRef,
            EventId = Guid.NewGuid().ToString(),
            EventType = "order.status_changed",
            Status = OrderStatus.Accepted,
            Outcome = "success",
            Detail = PosOrderResult.Truncate(result.Detail ?? $"posOrderId={result.PosOrderId}"),
            DurationMs = sw.ElapsedMilliseconds
        };
        await orderRepository.AppendEventAsync(accepted, ct);
        await outboxRepository.EnqueueAsync(new OutboxMessage
        {
            SessionId = store.Id.ToString(),
            MessageType = "order.status_changed",
            PayloadJson = JsonSerializer.Serialize(accepted)
        }, ct);

        return OrderInjectionResult.Ok(result.PosOrderId);
    }

    private async Task<OrderInjectionResult?> RejectUnavailableAsync(CanonicalOrder order, CancellationToken ct)
    {
        var flagged = await availability.ListActiveAsync(order.StoreId, DateTimeOffset.UtcNow, ct);
        if (flagged.Count == 0)
        {
            return null;
        }

        var blocked = flagged
            .Select(a => a.ExternalProductId)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var hits = order.Items
            .Select(i => i.ExternalProductId)
            .Where(id => blocked.Contains(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (hits.Count == 0)
        {
            return null;
        }

        logger.LogWarning(
            "Rejected order {OrderRef} for store {StoreId}: 86'd PLUs {Plus}",
            order.OrderRef, order.StoreId, string.Join(", ", hits));
        return OrderInjectionResult.Fail(
            "unknown_plu",
            $"Item {string.Join(", ", hits)} is not available (86'd).",
            retryable: false);
    }
}
