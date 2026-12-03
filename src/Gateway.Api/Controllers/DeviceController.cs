using Gateway.Api.Auth;
using Gateway.Application.Repositories;
using Gateway.Application.UseCases;
using Gateway.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Gateway.Api.Controllers;

[ApiController]
[Route("device")]
public sealed class DeviceController(
    DeviceEnrollmentUseCase enrollment,
    DeviceOrderActionUseCase actions,
    ItemAvailabilityUseCase availability,
    IStoreRepository stores) : ControllerBase
{
    private Guid CurrentDeviceId =>
        Guid.Parse(User.FindFirst(DeviceTokenAuthenticationDefaults.DeviceIdClaimType)!.Value);

    [AllowAnonymous]
    [HttpPost("enroll")]
    public async Task<IActionResult> EnrollAsync([FromBody] EnrollRequest body, CancellationToken ct)
    {
        try
        {
            var claimed = await enrollment.ClaimAsync(
                body.EnrollmentCode ?? "",
                body.DeviceName,
                body.HardwareFingerprint,
                ct);
            return Ok(claimed);
        }
        catch (InvalidOperationException ex)
        {
            return Error(ex.Message);
        }
    }

    [Authorize(AuthenticationSchemes = DeviceTokenAuthenticationDefaults.Scheme)]
    [HttpPost("heartbeat")]
    public async Task<IActionResult> HeartbeatAsync(CancellationToken ct)
    {
        try
        {
            await enrollment.HeartbeatAsync(CurrentDeviceId, ct);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return Error(ex.Message);
        }
    }

    [Authorize(AuthenticationSchemes = DeviceTokenAuthenticationDefaults.Scheme)]
    [HttpGet("me")]
    public async Task<IActionResult> MeAsync(CancellationToken ct)
    {
        try
        {
            return Ok(await enrollment.ToSessionAsync(CurrentDeviceId, ct));
        }
        catch (InvalidOperationException ex)
        {
            return Error(ex.Message);
        }
    }

    [Authorize(AuthenticationSchemes = DeviceTokenAuthenticationDefaults.Scheme)]
    [HttpGet("orders")]
    public async Task<IActionResult> OrdersAsync(CancellationToken ct)
    {
        try
        {
            return Ok(await actions.ListOpenOrdersAsync(CurrentDeviceId, ct));
        }
        catch (InvalidOperationException ex)
        {
            return Error(ex.Message);
        }
    }

    [Authorize(AuthenticationSchemes = DeviceTokenAuthenticationDefaults.Scheme)]
    [HttpPost("orders/{orderRef}/actions")]
    public async Task<IActionResult> ActionAsync(string orderRef, [FromBody] DeviceActionRequest body, CancellationToken ct)
    {
        if (!TryParseAction(body.Action, out var kind))
        {
            return Error("Unknown action.");
        }

        CancelReason? cancelReason = null;
        if (!string.IsNullOrWhiteSpace(body.CancelReason))
        {
            if (!Enum.TryParse<CancelReason>(body.CancelReason, ignoreCase: true, out var parsed))
            {
                return Error("Unknown cancel reason.");
            }

            cancelReason = parsed;
        }

        try
        {
            await actions.ApplyAsync(CurrentDeviceId, orderRef, kind, cancelReason, body.DelayMinutes, ct);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return Error(ex.Message);
        }
    }

    [Authorize(AuthenticationSchemes = DeviceTokenAuthenticationDefaults.Scheme)]
    [HttpGet("availability")]
    public async Task<IActionResult> ListAvailabilityAsync(CancellationToken ct)
    {
        try
        {
            var session = await enrollment.ToSessionAsync(CurrentDeviceId, ct);
            var rows = await availability.ListAsync(session.StoreId, ct);
            return Ok(rows.Select(r => new
            {
                r.ExternalProductId,
                r.Name,
                r.UpdatedAtUtc,
                r.UnavailableUntilUtc
            }));
        }
        catch (InvalidOperationException ex)
        {
            return Error(ex.Message);
        }
    }

    [Authorize(AuthenticationSchemes = DeviceTokenAuthenticationDefaults.Scheme)]
    [HttpGet("menu/search")]
    public async Task<IActionResult> SearchMenuAsync([FromQuery] string? q, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(q) || q.Trim().Length < 3)
        {
            return Ok(Array.Empty<object>());
        }

        try
        {
            var session = await enrollment.ToSessionAsync(CurrentDeviceId, ct);
            var hits = await availability.SearchMenuAsync(session.StoreId, q, ct);
            return Ok(hits.Select(h => new
            {
                externalProductId = h.ExternalId,
                h.Name,
                alreadyOutOfStock = h.AlreadyOutOfStock
            }));
        }
        catch (InvalidOperationException ex)
        {
            return Error(ex.Message);
        }
    }

    [Authorize(AuthenticationSchemes = DeviceTokenAuthenticationDefaults.Scheme)]
    [HttpPost("availability")]
    public async Task<IActionResult> FlagAvailabilityAsync([FromBody] FlagAvailabilityRequest body, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(body.ExternalProductId))
        {
            return Error("externalProductId is required.");
        }

        var duration = ParseDuration(body.Duration);
        try
        {
            var session = await enrollment.ToSessionAsync(CurrentDeviceId, ct);
            var store = await stores.GetByIdAsync(session.StoreId, ct)
                ?? throw new InvalidOperationException("Store not found.");
            if (!session.Functions.HasFlag(Gateway.Domain.Devices.DeviceFunction.ManageAvailability))
            {
                return Error("This device is not granted ManageAvailability.");
            }

            await availability.FlagAsync(
                session.StoreId,
                body.ExternalProductId,
                body.Name ?? body.ExternalProductId,
                duration,
                store.Timezone,
                ct);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return Error(ex.Message);
        }
    }

    [Authorize(AuthenticationSchemes = DeviceTokenAuthenticationDefaults.Scheme)]
    [HttpDelete("availability/{plu}")]
    public async Task<IActionResult> ClearAvailabilityAsync(string plu, CancellationToken ct)
    {
        try
        {
            var session = await enrollment.ToSessionAsync(CurrentDeviceId, ct);
            if (!session.Functions.HasFlag(Gateway.Domain.Devices.DeviceFunction.ManageAvailability))
            {
                return Error("This device is not granted ManageAvailability.");
            }

            await availability.ClearAsync(session.StoreId, plu, ct);
            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return Error(ex.Message);
        }
    }

    private static AvailabilityDuration ParseDuration(string? duration) =>
        duration?.Trim().ToLowerInvariant() switch
        {
            "one_hour" or "onehour" or "1h" => AvailabilityDuration.OneHour,
            "end_of_day" or "endofday" or "eod" => AvailabilityDuration.EndOfDay,
            _ => AvailabilityDuration.UntilCleared
        };

    private BadRequestObjectResult Error(string message) =>
        BadRequest(new { error = message });

    private static bool TryParseAction(string? action, out DeviceOrderActionKind kind)
    {
        kind = default;
        if (string.IsNullOrWhiteSpace(action))
        {
            return false;
        }

        return Enum.TryParse(action, ignoreCase: true, out kind);
    }

    public sealed record EnrollRequest(string? EnrollmentCode, string? DeviceName, string? HardwareFingerprint);

    public sealed record DeviceActionRequest(string? Action, string? CancelReason, int? DelayMinutes);

    public sealed record FlagAvailabilityRequest(string? ExternalProductId, string? Name, string? Duration);
}
