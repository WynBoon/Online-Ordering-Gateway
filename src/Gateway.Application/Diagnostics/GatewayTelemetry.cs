using System.Diagnostics;

namespace Gateway.Application.Diagnostics;

/// <summary>
/// The gateway's own OpenTelemetry spans (ARCHITECTURE.md §12). Every host registers
/// <see cref="SourceName"/> with its tracer provider, so these spans reach Application
/// Insights as dependencies under the request / function invocation that caused them.
/// In KQL, filter on <c>customDimensions.order_ref</c> to follow one order end to end.
///
/// Tags carry identifiers only — never customer name, phone, address or notes (POPIA, §16).
/// </summary>
public static class GatewayTelemetry
{
    public const string SourceName = "Gateway";

    public static readonly ActivitySource Source = new(SourceName);

    public static class Tags
    {
        public const string StoreId = "store_id";
        public const string OrderRef = "order_ref";
        public const string PosType = "pos_type";
        public const string ChannelType = "channel_type";
        public const string Outcome = "outcome";
        public const string ErrorCode = "error_code";
        public const string Retryable = "retryable";
        public const string FromStatus = "from_status";
        public const string ToStatus = "to_status";
        public const string EventType = "event_type";
        public const string Source = "source";
        public const string DeviceId = "device_id";
        public const string Action = "action";
        public const string MessageType = "message_type";
    }

    public static Activity? Start(string name, ActivityKind kind = ActivityKind.Internal) =>
        Source.StartActivity(name, kind);

    /// <summary>Records the business outcome; anything other than success/no-op marks the span as an error.</summary>
    public static Activity? SetOutcome(this Activity? activity, string outcome, string? errorCode = null)
    {
        if (activity is null)
        {
            return null;
        }

        activity.SetTag(Tags.Outcome, outcome);
        if (errorCode is not null)
        {
            activity.SetTag(Tags.ErrorCode, errorCode);
            activity.SetStatus(ActivityStatusCode.Error, errorCode);
        }

        return activity;
    }

    /// <summary>Marks the span failed by an unexpected exception and records it as a span event.</summary>
    public static void RecordException(this Activity? activity, Exception ex)
    {
        if (activity is null)
        {
            return;
        }

        activity.SetTag(Tags.Outcome, "exception");
        activity.SetStatus(ActivityStatusCode.Error, ex.GetType().Name);
        activity.AddException(ex);
    }
}
