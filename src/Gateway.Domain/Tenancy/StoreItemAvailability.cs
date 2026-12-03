namespace Gateway.Domain.Tenancy;

/// <summary>Gateway 86 overlay per store/PLU. Not written to the POS till.</summary>
public sealed class StoreItemAvailability
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required Guid StoreId { get; set; }
    public required string ExternalProductId { get; set; }
    public required string Name { get; set; }
    public DateTimeOffset? UnavailableUntilUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}
