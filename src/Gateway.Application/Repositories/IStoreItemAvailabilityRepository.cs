using Gateway.Domain.Tenancy;

namespace Gateway.Application.Repositories;

public interface IStoreItemAvailabilityRepository
{
    Task<IReadOnlyList<StoreItemAvailability>> ListActiveAsync(Guid storeId, DateTimeOffset utcNow, CancellationToken ct);
    Task<StoreItemAvailability?> GetAsync(Guid storeId, string externalProductId, CancellationToken ct);
    Task UpsertUnavailableAsync(StoreItemAvailability row, CancellationToken ct);
    Task RemoveAsync(Guid storeId, string externalProductId, CancellationToken ct);
    Task<IReadOnlyList<StoreItemAvailability>> ExpireDueAsync(DateTimeOffset utcNow, CancellationToken ct);
}
