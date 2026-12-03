using Gateway.Application.Ports;
using Gateway.Domain.Enums;

namespace Gateway.Adapters.Pilot;

/// <summary>
/// Every Pilot callback is recorded, including statuses we already map and
/// statuses that do not move the order. The raw body stays on the event.
/// </summary>
internal static class PilotCallbackObservation
{
    public const string Applied = "applied";
    public const string Unchanged = "unchanged";
    public const string Ignored = "ignored";
    public const string Unmapped = "unmapped";
    public const string MissingStatus = "missing_status";

    public static string Outcome(bool hadStatus, bool mapped, OrderStatus current, OrderStatus target)
    {
        if (!hadStatus)
        {
            return MissingStatus;
        }

        if (!mapped)
        {
            return Unmapped;
        }

        if (current == target)
        {
            return Unchanged;
        }

        return PilotCallbackStatus.Steps(current, target).Count > 0 ? Applied : Ignored;
    }

    public static string FormatDetail(string? status, string? transactionId, string? invoiceNumber, string outcome, string? rawBody)
    {
        var head = $"status={status ?? "—"}; transactionId={transactionId ?? "—"}; invoice={invoiceNumber ?? "—"}; outcome={outcome}";
        if (string.IsNullOrWhiteSpace(rawBody))
        {
            return head;
        }

        return PosOrderResult.Truncate(head + "\n" + rawBody.Trim()) ?? head;
    }
}
