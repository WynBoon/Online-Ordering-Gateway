using System.Text.Json.Serialization;

namespace Gateway.Adapters.OrderHarmony.Dtos;

public sealed class AvailabilityWebhookPayload
{
    [JsonPropertyName("event_id")]
    public required string EventId { get; set; }

    [JsonPropertyName("event_type")]
    public required string EventType { get; set; }

    [JsonPropertyName("event_time")]
    public required DateTimeOffset EventTime { get; set; }

    [JsonPropertyName("external_id")]
    public required string ExternalId { get; set; }

    [JsonPropertyName("available")]
    public required bool Available { get; set; }
}
