using Gateway.Domain.Tenancy;
using Gateway.Infrastructure.Persistence;
using Gateway.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Gateway.Infrastructure.Tests;

public class StoreItemAvailabilityRepositoryTests
{
    private static GatewayDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<GatewayDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new GatewayDbContext(options);
    }

    [Fact]
    public async Task Expire_due_removes_timed_flags_and_keeps_until_cleared()
    {
        await using var db = CreateDb();
        var repo = new StoreItemAvailabilityRepository(db);
        var storeId = Guid.NewGuid();

        await repo.UpsertUnavailableAsync(new StoreItemAvailability
        {
            StoreId = storeId,
            ExternalProductId = "keep",
            Name = "Keep",
            UnavailableUntilUtc = null
        }, CancellationToken.None);
        await repo.UpsertUnavailableAsync(new StoreItemAvailability
        {
            StoreId = storeId,
            ExternalProductId = "expired",
            Name = "Expired",
            UnavailableUntilUtc = DateTimeOffset.UtcNow.AddMinutes(-5)
        }, CancellationToken.None);

        var expired = await repo.ExpireDueAsync(DateTimeOffset.UtcNow, CancellationToken.None);
        Assert.Single(expired);
        Assert.Equal("expired", expired[0].ExternalProductId);

        var active = await repo.ListActiveAsync(storeId, DateTimeOffset.UtcNow, CancellationToken.None);
        Assert.Single(active);
        Assert.Equal("keep", active[0].ExternalProductId);
    }
}
