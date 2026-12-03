using Gateway.Application.Repositories;
using Gateway.Domain.Tenancy;
using Gateway.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Gateway.Infrastructure.Repositories;

public sealed class StoreItemAvailabilityRepository(GatewayDbContext db) : IStoreItemAvailabilityRepository
{
    public async Task<IReadOnlyList<StoreItemAvailability>> ListActiveAsync(Guid storeId, DateTimeOffset utcNow, CancellationToken ct) =>
        await db.StoreItemAvailabilities
            .Where(a => a.StoreId == storeId && (a.UnavailableUntilUtc == null || a.UnavailableUntilUtc > utcNow))
            .OrderBy(a => a.Name)
            .ToListAsync(ct);

    public Task<StoreItemAvailability?> GetAsync(Guid storeId, string externalProductId, CancellationToken ct) =>
        db.StoreItemAvailabilities.FirstOrDefaultAsync(
            a => a.StoreId == storeId && a.ExternalProductId == externalProductId, ct);

    public async Task UpsertUnavailableAsync(StoreItemAvailability row, CancellationToken ct)
    {
        var existing = await GetAsync(row.StoreId, row.ExternalProductId, ct);
        if (existing is null)
        {
            db.StoreItemAvailabilities.Add(row);
        }
        else
        {
            existing.Name = row.Name;
            existing.UnavailableUntilUtc = row.UnavailableUntilUtc;
            existing.UpdatedAtUtc = row.UpdatedAtUtc;
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task RemoveAsync(Guid storeId, string externalProductId, CancellationToken ct)
    {
        var existing = await GetAsync(storeId, externalProductId, ct);
        if (existing is null)
        {
            return;
        }

        db.StoreItemAvailabilities.Remove(existing);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<StoreItemAvailability>> ExpireDueAsync(DateTimeOffset utcNow, CancellationToken ct)
    {
        var due = await db.StoreItemAvailabilities
            .Where(a => a.UnavailableUntilUtc != null && a.UnavailableUntilUtc <= utcNow)
            .ToListAsync(ct);
        if (due.Count == 0)
        {
            return due;
        }

        db.StoreItemAvailabilities.RemoveRange(due);
        await db.SaveChangesAsync(ct);
        return due;
    }
}
