using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Gateway.Application.Repositories;
using Gateway.Application.UseCases;
using Gateway.Domain.Enums;
using Gateway.Domain.Events;
using Gateway.Domain.Outbox;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Gateway.Adapters.Pilot.Controllers;

/// <summary>
/// Receives Pilot's push to the callbackUrl we hand them per order.
/// Live payload is a flat object with a string <c>status</c>
/// (Received, Accepted, Ready, Collected). Every post is stored as
/// <c>pilot.callback</c>. Route carries our own order_ref.
/// </summary>
[ApiController]
[Route("pilot/callback")]
public sealed class PilotCallbackController(
    IOrderRepository orderRepository,
    IOutboxRepository outboxRepository,
    StatusSyncUseCase statusSync,
    ILogger<PilotCallbackController> logger) : ControllerBase
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    [HttpPost("{orderRef}")]
    public async Task<IActionResult> ReceiveAsync(string orderRef, CancellationToken ct)
    {
        var order = await orderRepository.GetByOrderRefAsync(orderRef, ct);
        if (order is null)
        {
            return NotFound();
        }

        var raw = await ReadBodyAsync(ct);
        var payload = TryRead(raw);
        var pilotStatus = payload?.Status?.Trim();
        var hadStatus = !string.IsNullOrWhiteSpace(pilotStatus);
        var mapped = PilotCallbackStatus.TryMap(pilotStatus, out var target);
        var outcome = PilotCallbackObservation.Outcome(hadStatus, mapped, order.Status, target);
        var detail = PilotCallbackObservation.FormatDetail(pilotStatus, payload?.TransactionId, payload?.InvoiceNumber, outcome, raw);

        if (outcome is PilotCallbackObservation.Unmapped or PilotCallbackObservation.MissingStatus)
        {
            logger.LogWarning("Pilot callback {Outcome} status {Status} for order {OrderRef}", outcome, pilotStatus, orderRef);
        }
        else
        {
            logger.LogInformation("Pilot callback {Outcome} status {Status} for order {OrderRef}", outcome, pilotStatus, orderRef);
        }

        var observation = new OrderEvent
        {
            StoreId = order.StoreId,
            OrderRef = orderRef,
            EventId = Guid.NewGuid().ToString(),
            EventType = "pilot.callback",
            Outcome = outcome,
            Detail = detail
        };
        await orderRepository.AppendEventAsync(observation, ct);
        await outboxRepository.EnqueueAsync(new OutboxMessage
        {
            SessionId = order.StoreId.ToString(),
            MessageType = "pilot.callback",
            PayloadJson = JsonSerializer.Serialize(observation)
        }, ct);

        if (outcome == PilotCallbackObservation.Applied)
        {
            var source = $"source=pilot_callback; status={pilotStatus}";
            foreach (var step in PilotCallbackStatus.Steps(order.Status, target))
            {
                await statusSync.ApplyStatusAsync(order.StoreId, orderRef, step, cancelReason: null, ct, source);
            }
        }

        return Ok();
    }

    private async Task<string> ReadBodyAsync(CancellationToken ct)
    {
        Request.EnableBuffering();
        Request.Body.Position = 0;
        using var reader = new StreamReader(Request.Body, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
        return await reader.ReadToEndAsync(ct);
    }

    private static PilotCallbackBody? TryRead(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<PilotCallbackBody>(raw, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed class PilotCallbackBody
    {
        public string? Status { get; set; }
        public string? TransactionId { get; set; }
        public string? InvoiceNumber { get; set; }
    }
}
