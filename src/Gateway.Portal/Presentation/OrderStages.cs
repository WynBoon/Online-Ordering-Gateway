using Gateway.Domain.Enums;
using Gateway.Domain.Events;

namespace Gateway.Portal.Presentation;

/// <param name="Name">Stage label.</param>
/// <param name="ReachedAtUtc">When it happened, or null if not (yet).</param>
/// <param name="SincePrevious">Time since the previous reached stage.</param>
/// <param name="FilledIn">The gateway walked through this step; no POS/device reported it.</param>
public sealed record OrderStage(string Name, DateTimeOffset? ReachedAtUtc, TimeSpan? SincePrevious, bool FilledIn)
{
    public bool Reached => ReachedAtUtc is not null;
}

/// <summary>
/// Stage bar for one order, built only from events that actually arrived — never
/// projected (CLAUDE.md "Never fake status"; UX-REVIEW.md item 17).
/// </summary>
public static class OrderStages
{
    public static IReadOnlyList<OrderStage> Build(IEnumerable<OrderEvent> events, OrderStatus current)
    {
        var ordered = events.OrderBy(e => e.EventTimeUtc).ToList();

        DateTimeOffset? FirstStatus(OrderStatus status) =>
            ordered.FirstOrDefault(e => e.EventType == "order.status_changed" && e.Status == status)?.EventTimeUtc;

        var received = ordered.FirstOrDefault(e => e.EventType == "order.received"
            || (e.EventType == "order.status_changed" && e.Status == OrderStatus.Received))?.EventTimeUtc;
        var accepted = FirstStatus(OrderStatus.Accepted);
        var tillOpened = ordered.FirstOrDefault(e =>
            e.EventType == "pilot.callback"
            && string.Equals(EventPresentation.Field(EventPresentation.ParseDetail(e.Detail).Fields, "status"), "Accepted",
                StringComparison.OrdinalIgnoreCase))?.EventTimeUtc;
        var preparingEvent = ordered.FirstOrDefault(e => e.EventType == "order.status_changed" && e.Status == OrderStatus.Preparing);
        var preparingFilledIn = preparingEvent is not null && EventPresentation.Describe(preparingEvent).IsFilledInStep;
        var ready = FirstStatus(OrderStatus.Ready);
        var completed = FirstStatus(OrderStatus.Completed);
        var cancelled = FirstStatus(OrderStatus.Cancelled);

        var stages = new List<(string Name, DateTimeOffset? At, bool FilledIn)>();
        if (received is not null && (accepted is null || received < accepted))
        {
            stages.Add(("Received", received, false));
        }

        stages.Add(("Accepted", accepted, false));
        if (tillOpened is not null)
        {
            stages.Add(("Till opened", tillOpened, false));
        }

        stages.Add(("Preparing", preparingEvent?.EventTimeUtc, preparingFilledIn));
        stages.Add(("Ready", ready, false));
        if (cancelled is not null || current == OrderStatus.Cancelled)
        {
            stages.Add(("Cancelled", cancelled, false));
        }
        else
        {
            stages.Add(("Collected", completed, false));
        }

        var result = new List<OrderStage>(stages.Count);
        DateTimeOffset? previous = null;
        foreach (var (name, at, filledIn) in stages)
        {
            TimeSpan? since = at is not null && previous is not null && !filledIn ? at - previous : null;
            result.Add(new OrderStage(name, at, since, filledIn));
            if (at is not null && !filledIn)
            {
                previous = at;
            }
        }

        return result;
    }

    /// <summary>Accepted (or received) → collected, when both happened.</summary>
    public static TimeSpan? TotalTime(IReadOnlyList<OrderStage> stages)
    {
        var start = stages.FirstOrDefault(s => s.Reached)?.ReachedAtUtc;
        var end = stages.LastOrDefault(s => s.Reached && s.Name is "Collected" or "Cancelled")?.ReachedAtUtc;
        return start is not null && end is not null ? end - start : null;
    }
}
