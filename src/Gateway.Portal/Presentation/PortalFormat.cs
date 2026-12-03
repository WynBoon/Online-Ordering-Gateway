using System.Globalization;

namespace Gateway.Portal.Presentation;

/// <summary>
/// Display formatting for the Portal: money in major units, times in the store's own
/// time zone, short durations and ages. Order Harmony amounts are cents; the Portal
/// never shows raw cents to people (UX-REVIEW.md, finding 2.2).
/// </summary>
public static class PortalFormat
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>"R 129.99" for ZAR, otherwise "USD 12.50".</summary>
    public static string Money(long cents, string? currency)
    {
        var amount = (cents / 100m).ToString("#,##0.00", Invariant).Replace(",", " ");
        var symbol = string.Equals(currency, "ZAR", StringComparison.OrdinalIgnoreCase)
            ? "R"
            : (currency ?? "").ToUpperInvariant();
        return string.IsNullOrEmpty(symbol) ? amount : $"{symbol} {amount}";
    }

    /// <summary>Resolves an IANA (or Windows) zone id; falls back to UTC when unknown.</summary>
    public static TimeZoneInfo Zone(string? timezoneId)
    {
        if (!string.IsNullOrWhiteSpace(timezoneId)
            && TimeZoneInfo.TryFindSystemTimeZoneById(timezoneId, out var zone))
        {
            return zone;
        }

        return TimeZoneInfo.Utc;
    }

    /// <summary>Short label for a zone at an instant: "SAST" for South Africa, else "UTC+02:00".</summary>
    public static string ZoneLabel(TimeZoneInfo zone, DateTimeOffset at)
    {
        if (zone.Id is "Africa/Johannesburg" or "South Africa Standard Time")
        {
            return "SAST";
        }

        var offset = zone.GetUtcOffset(at);
        if (offset == TimeSpan.Zero)
        {
            return "UTC";
        }

        var sign = offset < TimeSpan.Zero ? "-" : "+";
        return $"UTC{sign}{offset:hh\\:mm}";
    }

    public static DateTimeOffset ToZone(DateTimeOffset utc, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(utc, zone);

    /// <summary>"3 Dec 2026, 11:54 SAST" — unambiguous day/month.</summary>
    public static string DateTime(DateTimeOffset utc, TimeZoneInfo zone)
    {
        var local = ToZone(utc, zone);
        return $"{local.ToString("d MMM yyyy, HH:mm", Invariant)} {ZoneLabel(zone, utc)}";
    }

    /// <summary>"11:54:53" in the zone.</summary>
    public static string Time(DateTimeOffset utc, TimeZoneInfo zone) =>
        ToZone(utc, zone).ToString("HH:mm:ss", Invariant);

    /// <summary>"11:54:53" when it was today in the zone, otherwise "31 Aug 09:30".</summary>
    public static string Short(DateTimeOffset utc, TimeZoneInfo zone, DateTimeOffset nowUtc)
    {
        var local = ToZone(utc, zone);
        return local.Date == ToZone(nowUtc, zone).Date
            ? local.ToString("HH:mm:ss", Invariant)
            : local.ToString("d MMM HH:mm", Invariant);
    }

    /// <summary>"34s", "1m 37s", "2h 05m".</summary>
    public static string Duration(TimeSpan span)
    {
        if (span < TimeSpan.Zero)
        {
            span = span.Negate();
        }

        if (span.TotalSeconds < 60)
        {
            return $"{(int)Math.Round(span.TotalSeconds)}s";
        }

        if (span.TotalMinutes < 60)
        {
            return $"{(int)span.TotalMinutes}m {span.Seconds:00}s";
        }

        return $"{(int)span.TotalHours}h {span.Minutes:00}m";
    }

    /// <summary>"just now", "4 min ago", "2 h ago", "3 days ago".</summary>
    public static string Age(DateTimeOffset utc, DateTimeOffset nowUtc)
    {
        var span = nowUtc - utc;
        if (span.TotalSeconds < 45)
        {
            return "just now";
        }

        if (span.TotalMinutes < 60)
        {
            return $"{Math.Max(1, (int)Math.Round(span.TotalMinutes))} min ago";
        }

        if (span.TotalHours < 24)
        {
            return $"{(int)span.TotalHours} h ago";
        }

        var days = (int)span.TotalDays;
        return days == 1 ? "1 day ago" : $"{days} days ago";
    }
}
