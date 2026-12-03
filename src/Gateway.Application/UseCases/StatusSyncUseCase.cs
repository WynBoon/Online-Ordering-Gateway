using System.Diagnostics;
using Gateway.Application.Diagnostics;
using System.Text.Json;
using Gateway.Application.Repositories;
using Gateway.Domain.Enums;
using Gateway.Domain.Events;
using Gateway.Domain.Orders;
using Gateway.Domain.Outbox;
using Microsoft.Extensions.Logging;

namespace Gateway.Application.UseCases;

/// <summary>
/// Feeds from Pilot callbacks, the GAAP Completed/Cancelled backstop, and
/// in-store device taps into one canonical vocabulary. Neither the order
/// pipeline nor Order Harmony can tell the difference — that's the point of
/// the capability-flag design (ARCHITECTURE.md §3, §5).
/// </summary>
public sealed class StatusSyncUseCase(
    IOrderRepository orderRepository,
    IOutboxRepository outboxRepository,
    ILogger<StatusSyncUseCase> logger)
{
    public async Task<bool> ApplyStatusAsync(
        Guid storeId,
        string orderRef,
        OrderStatus newStatus,
        CancelReason? cancelReason,
        CancellationToken ct,
        string? detail = null)
    {
        using var activity = GatewayTelemetry.Start("order.status_sync");
        activity?.SetTag(GatewayTelemetry.Tags.StoreId, storeId);
        activity?.SetTag(GatewayTelemetry.Tags.OrderRef, orderRef);
        activity?.SetTag(GatewayTelemetry.Tags.ToStatus, newStatus.ToString());
        try
        {
            return await ApplyStatusCoreAsync(activity, storeId, orderRef, newStatus, cancelReason, ct, detail);
        }
        catch (Exception ex)
        {
            activity.RecordException(ex);
            throw;
        }
    }

    private async Task<bool> ApplyStatusCoreAsync(
        Activity? activity,
        Guid storeId,
        string orderRef,
        OrderStatus newStatus,
        CancelReason? cancelReason,
        CancellationToken ct,
        string? detail)
    {
        var order = await orderRepository.GetByOrderRefAsync(orderRef, ct);
        if (order is null)
        {
            logger.LogWarning("Status update for unknown order {OrderRef}", orderRef);
            activity.SetOutcome("rejected", "unknown_order");
            return false;
        }

        activity?.SetTag(GatewayTelemetry.Tags.FromStatus, order.Status.ToString());
        if (!OrderStatusTransition.CanTransition(order.Status, newStatus))
        {
            // Expected under out-of-order delivery, so recorded as an outcome, not a span error.
            activity.SetOutcome("illegal_transition");
            // Never regress a terminal status — ordering isn't guaranteed on delivery,
            // so a stale retried event must not undo a later one (ARCHITECTURE.md §6).
            logger.LogInformation(
                "Ignoring illegal transition {From} -> {To} for order {OrderRef}", order.Status, newStatus, orderRef);
            return false;
        }

        if (order.Status == newStatus)
        {
            // Idempotent replay — nothing changed, nothing to re-announce.
            activity.SetOutcome("no_change");
            return true;
        }

        order.Status = newStatus;
        order.CancelReason = cancelReason;
        await orderRepository.SaveAsync(order, ct);

        var statusEvent = new OrderEvent
        {
            StoreId = storeId,
            OrderRef = orderRef,
            EventId = Guid.NewGuid().ToString(),
            EventType = "order.status_changed",
            Status = newStatus,
            Outcome = "success",
            Detail = detail
        };
        await orderRepository.AppendEventAsync(statusEvent, ct);

        await outboxRepository.EnqueueAsync(new OutboxMessage
        {
            SessionId = storeId.ToString(),
            MessageType = "order.status_changed",
            PayloadJson = JsonSerializer.Serialize(statusEvent)
        }, ct);

        activity.SetOutcome("success");
        return true;
    }
}
