using Gateway.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gateway.Infrastructure.Persistence.Configurations;

public sealed class StoreItemAvailabilityConfiguration : IEntityTypeConfiguration<StoreItemAvailability>
{
    public void Configure(EntityTypeBuilder<StoreItemAvailability> builder)
    {
        builder.ToTable("StoreItemAvailabilities");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.ExternalProductId).HasMaxLength(100);
        builder.Property(a => a.Name).HasMaxLength(200);
        builder.HasIndex(a => new { a.StoreId, a.ExternalProductId }).IsUnique();
        builder.HasIndex(a => a.StoreId);
    }
}
