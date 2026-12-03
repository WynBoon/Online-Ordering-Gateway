using Gateway.Domain.Enums;

namespace Gateway.Adapters.Pilot;

/// <summary>
/// Status strings Pilot posts on the live callback. Confirmed on DC Test
/// (vendor 715 / store 13305): Received, Accepted, Ready, Collected.
/// Collected is handover. Cancel is not mapped until the till sends one.
/// </summary>
public static class PilotCallbackStatus
{
    private static readonly OrderStatus[] Ladder =
    [
        OrderStatus.Received,
        OrderStatus.Accepted,
        OrderStatus.Preparing,
        OrderStatus.Ready,
        OrderStatus.Completed
    ];

    public static bool TryMap(string? status, out OrderStatus mapped)
    {
        switch (status?.Trim().ToLowerInvariant())
        {
            case "received":
                mapped = OrderStatus.Received;
                return true;
            case "accepted":
                mapped = OrderStatus.Accepted;
                return true;
            case "preparing":
                mapped = OrderStatus.Preparing;
                return true;
            case "ready":
                mapped = OrderStatus.Ready;
                return true;
            case "collected":
                mapped = OrderStatus.Completed;
                return true;
            default:
                mapped = default;
                return false;
        }
    }

    /// <summary>
    /// Forward steps from <paramref name="current"/> to <paramref name="target"/>.
    /// Pilot jumps Accepted to Ready, so Preparing is included on that walk.
    /// A step backwards is empty — the caller records it and does not move the order.
    /// </summary>
    public static IReadOnlyList<OrderStatus> Steps(OrderStatus current, OrderStatus target)
    {
        var from = Array.IndexOf(Ladder, current);
        var to = Array.IndexOf(Ladder, target);
        if (from < 0 || to <= from)
        {
            return [];
        }

        var steps = new OrderStatus[to - from];
        for (var i = 0; i < steps.Length; i++)
        {
            steps[i] = Ladder[from + 1 + i];
        }

        return steps;
    }
}
