using Gateway.Domain.Enums;
using Gateway.Domain.Events;

namespace Gateway.Portal.Presentation;

/// <summary>How an event or status should read to a person. One meaning per tone,
/// used on every screen (UX-REVIEW.md item 2).</summary>
public enum Tone
{
    /// <summary>Worked as expected.</summary>
    Good,

    /// <summary>Informational, correct behaviour, nothing to do.</summary>
    Neutral,

    /// <summary>Waiting on a person or worth a look.</summary>
    Attention,

    /// <summary>Something failed and needs action.</summary>
    Problem
}

/// <summary>Which part of the pipeline an event belongs to.</summary>
public enum Lane
{
    Channel,
    Pos,
    Callback,
    Status,
    Menu,
    Other
}

/// <param name="Title">Plain-language one-liner ("Pilot: Ready · moved order to Ready").</param>
/// <param name="Hint">Why / what to do, or null.</param>
/// <param name="Label">Short chip text.</param>
/// <param name="Fields">Key/value pairs parsed from the event detail head line.</param>
/// <param name="Payload">Raw body after the head line (e.g. the Pilot callback JSON), or null.</param>
/// <param name="IsFilledInStep">A status step the gateway walked through on the way to a later
/// one (Pilot jumps Accepted → Ready, so Preparing is filled in).</param>
public sealed record EventView(
    Lane Lane,
    Tone Tone,
    string Title,
    string? Hint,
    string Label,
    IReadOnlyList<KeyValuePair<string, string>> Fields,
    string? Payload,
    bool IsFilledInStep)
{
    public bool IsProblem => Tone is Tone.Problem;
}

public static class EventPresentation
{
    public static EventView Describe(OrderEvent evt)
    {
        var (fields, payload) = ParseDetail(evt.Detail);
        return evt.EventType switch
        {
            "pilot.callback" => DescribeCallback(evt, fields, payload),
            "order.status_changed" => DescribeStatusChange(evt, fields, payload),
            "order.received" => new EventView(
                Lane.Channel,
                string.Equals(evt.Outcome, "held", StringComparison.OrdinalIgnoreCase) ? Tone.Attention : Tone.Good,
                string.Equals(evt.Outcome, "held", StringComparison.OrdinalIgnoreCase)
                    ? "Order received · held for staff to accept"
                    : "Order received",
                string.Equals(evt.Outcome, "held", StringComparison.OrdinalIgnoreCase)
                    ? "Manual-accept store: the till only gets it when staff accept on the tablet."
                    : null,
                string.Equals(evt.Outcome, "held", StringComparison.OrdinalIgnoreCase) ? "Held" : "Received",
                fields,
                payload,
                false),
            "order.injection_failed" => DescribeInjectionFailure(evt, fields, payload),
            "item.availability_changed" => new EventView(
                Lane.Menu,
                Tone.Neutral,
                string.Equals(evt.Outcome, "unavailable", StringComparison.OrdinalIgnoreCase)
                    ? "Item marked out of stock (86)"
                    : "Item back in stock",
                null,
                string.Equals(evt.Outcome, "unavailable", StringComparison.OrdinalIgnoreCase) ? "86" : "In stock",
                fields,
                payload ?? evt.Detail,
                false),
            _ => new EventView(
                Lane.Other,
                IsSuccess(evt.Outcome) ? Tone.Good : Tone.Neutral,
                evt.EventType,
                null,
                evt.Status?.ToString() ?? evt.Outcome ?? "—",
                fields,
                payload,
                false)
        };
    }

    private static EventView DescribeCallback(OrderEvent evt, IReadOnlyList<KeyValuePair<string, string>> fields, string? payload)
    {
        var status = Field(fields, "status");
        var meaning = status?.ToLowerInvariant() switch
        {
            "received" => "Pilot has the order",
            "accepted" => "staff opened it on the till",
            "ready" => "marked ready on the till",
            "collected" => "handed over at the till",
            _ => null
        };
        var title = $"Pilot: {status ?? "no status"}" + (meaning is null ? "" : $" · {meaning}");

        return evt.Outcome switch
        {
            "applied" => new EventView(Lane.Callback, Tone.Good, title, null, "Applied", fields, payload, false),
            "unchanged" => new EventView(Lane.Callback, Tone.Neutral, title,
                "The order was already at this status here, so nothing changed.", "No change", fields, payload, false),
            "ignored" => new EventView(Lane.Callback, Tone.Neutral, title,
                "Pilot sent an earlier status than the order is at. The gateway never moves an order backwards.",
                "Ignored", fields, payload, false),
            "unmapped" => new EventView(Lane.Callback, Tone.Problem, title,
                "Pilot sent a status the gateway doesn't know. Nothing changed; check with Pilot what it means.",
                "Unknown status", fields, payload, false),
            "missing_status" => new EventView(Lane.Callback, Tone.Problem, "Pilot callback without a status",
                "The callback body had no status. Nothing changed.", "No status", fields, payload, false),
            _ => new EventView(Lane.Callback, Tone.Neutral, title, null, evt.Outcome ?? "callback", fields, payload, false)
        };
    }

    private static EventView DescribeStatusChange(OrderEvent evt, IReadOnlyList<KeyValuePair<string, string>> fields, string? payload)
    {
        var source = Field(fields, "source");
        var sourceStatus = Field(fields, "status");
        var status = evt.Status;

        // Pilot jumps Accepted → Ready; StatusSync walks Preparing on the way. The event
        // carries the callback's status (Ready), which made it look like a duplicate.
        var filledIn = status is OrderStatus.Preparing
            && string.Equals(source, "pilot_callback", StringComparison.OrdinalIgnoreCase)
            && sourceStatus is not null
            && !string.Equals(sourceStatus, "preparing", StringComparison.OrdinalIgnoreCase);

        if (filledIn)
        {
            return new EventView(Lane.Status, Tone.Neutral, "Preparing · filled in on the way to Ready",
                "Pilot doesn't send Preparing, so the gateway walks through it when Ready arrives.",
                "Preparing", fields, payload, true);
        }

        if (source is null && status is OrderStatus.Accepted)
        {
            // Written by the injection use case after a successful POS create.
            var hasPos = Field(fields, "posOrderId") is not null;
            return new EventView(Lane.Pos, Tone.Good,
                hasPos ? "Sent to the till · POS accepted the order" : "Accepted",
                null, "Accepted", fields, payload, false);
        }

        var by = source?.ToLowerInvariant() switch
        {
            null => null,
            "pilot_callback" => "by the Pilot till",
            var s when s.StartsWith("store_device", StringComparison.Ordinal) => "from the in-store tablet",
            "portal" => "from the Portal",
            var s when s.StartsWith("gaap", StringComparison.Ordinal) => "from GAAP",
            _ => $"by {source}"
        };
        var title = $"Order {StatusWords(status)}" + (by is null ? "" : $" {by}");
        var tone = status switch
        {
            OrderStatus.Cancelled => Tone.Attention,
            OrderStatus.Received => Tone.Attention,
            _ => Tone.Good
        };

        return new EventView(Lane.Status, tone, title, null, status?.ToString() ?? evt.Outcome ?? "—", fields, payload, false);
    }

    private static EventView DescribeInjectionFailure(OrderEvent evt, IReadOnlyList<KeyValuePair<string, string>> fields, string? payload)
    {
        var hint = ErrorCatalogue.Explain(evt.Outcome, evt.Detail);
        var detail = payload ?? evt.Detail;
        return new EventView(Lane.Pos, Tone.Problem, "Couldn't send the order to the till",
            hint, evt.Outcome ?? "failed", fields, detail, false);
    }

    public static string StatusWords(OrderStatus? status) => status switch
    {
        OrderStatus.Received => "received",
        OrderStatus.Accepted => "accepted",
        OrderStatus.Preparing => "preparing",
        OrderStatus.Ready => "ready",
        OrderStatus.Completed => "completed",
        OrderStatus.Cancelled => "cancelled",
        _ => "updated"
    };

    /// <summary>Tone for an order's current status (header chip, tables).</summary>
    public static Tone StatusTone(OrderStatus status) => status switch
    {
        OrderStatus.Received => Tone.Attention,
        OrderStatus.Cancelled => Tone.Problem,
        OrderStatus.Completed => Tone.Neutral,
        _ => Tone.Good
    };

    /// <summary>
    /// Splits an event detail into the "k=v; k=v" head line and any raw body after it.
    /// A detail with no key=value pairs is returned whole as the payload.
    /// </summary>
    public static (IReadOnlyList<KeyValuePair<string, string>> Fields, string? Payload) ParseDetail(string? detail)
    {
        if (string.IsNullOrWhiteSpace(detail))
        {
            return ([], null);
        }

        var trimmed = detail.Trim();
        var newline = trimmed.IndexOf('\n');
        var head = newline < 0 ? trimmed : trimmed[..newline].TrimEnd('\r');
        var rest = newline < 0 ? null : trimmed[(newline + 1)..].Trim();

        // Pilot callbacks used to append the body on the same line after "outcome=x ".
        var jsonStart = head.IndexOf(" {", StringComparison.Ordinal);
        if (rest is null && jsonStart > 0)
        {
            rest = head[(jsonStart + 1)..].Trim();
            head = head[..jsonStart];
        }

        var fields = new List<KeyValuePair<string, string>>();
        foreach (var part in head.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var eq = part.IndexOf('=');
            if (eq <= 0)
            {
                return ([], trimmed);
            }

            fields.Add(new(part[..eq].Trim(), part[(eq + 1)..].Trim()));
        }

        return (fields, string.IsNullOrWhiteSpace(rest) ? null : rest);
    }

    public static string? Field(IReadOnlyList<KeyValuePair<string, string>> fields, string key)
    {
        foreach (var kv in fields)
        {
            if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                return kv.Value is "—" or "" ? null : kv.Value;
            }
        }

        return null;
    }

    private static bool IsSuccess(string? outcome) =>
        string.Equals(outcome, "success", StringComparison.OrdinalIgnoreCase);
}
