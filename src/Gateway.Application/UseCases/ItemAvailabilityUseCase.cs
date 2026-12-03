using System.Text.Json;
using Gateway.Application.Ports;
using Gateway.Application.Repositories;
using Gateway.Domain.Events;
using Gateway.Domain.Outbox;
using Gateway.Domain.Tenancy;

namespace Gateway.Application.UseCases;

public enum AvailabilityDuration
{
    UntilCleared,
    OneHour,
    EndOfDay
}

public sealed record MenuSearchHit(string ExternalId, string Name, bool AlreadyOutOfStock);

public sealed class ItemAvailabilityUseCase(
    IStoreItemAvailabilityRepository availability,
    IOutboxRepository outbox,
    MenuSyncUseCase menuSync)
{
    public async Task<IReadOnlyList<StoreItemAvailability>> ListAsync(Guid storeId, CancellationToken ct)
    {
        await ExpireAllDueAsync(ct);
        return await availability.ListActiveAsync(storeId, DateTimeOffset.UtcNow, ct);
    }

    public async Task FlagAsync(
        Guid storeId,
        string externalProductId,
        string name,
        AvailabilityDuration duration,
        string timezone,
        CancellationToken ct)
    {
        DateTimeOffset? until = duration switch
        {
            AvailabilityDuration.OneHour => DateTimeOffset.UtcNow.AddHours(1),
            AvailabilityDuration.EndOfDay => EndOfLocalDayUtc(timezone),
            _ => null
        };

        var row = new StoreItemAvailability
        {
            StoreId = storeId,
            ExternalProductId = externalProductId.Trim(),
            Name = string.IsNullOrWhiteSpace(name) ? externalProductId.Trim() : name.Trim(),
            UnavailableUntilUtc = until,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        };
        await availability.UpsertUnavailableAsync(row, ct);
        await EnqueueAsync(storeId, row.ExternalProductId, row.Name, available: false, ct);
    }

    public async Task ClearAsync(Guid storeId, string externalProductId, CancellationToken ct)
    {
        var existing = await availability.GetAsync(storeId, externalProductId, ct);
        await availability.RemoveAsync(storeId, externalProductId, ct);
        await EnqueueAsync(storeId, externalProductId, existing?.Name ?? externalProductId, available: true, ct);
    }

    public async Task ExpireAllDueAsync(CancellationToken ct)
    {
        var expired = await availability.ExpireDueAsync(DateTimeOffset.UtcNow, ct);
        foreach (var row in expired)
        {
            await EnqueueAsync(row.StoreId, row.ExternalProductId, row.Name, available: true, ct);
        }
    }

    public async Task<IReadOnlyList<MenuSearchHit>> SearchMenuAsync(
        Guid storeId,
        string query,
        CancellationToken ct)
    {
        var menu = await menuSync.GetMenuUnfilteredAsync(storeId, ct);
        if (menu is null)
        {
            return [];
        }

        var q = query.Trim();
        var flagged = (await availability.ListActiveAsync(storeId, DateTimeOffset.UtcNow, ct))
            .Select(a => a.ExternalProductId)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return menu.Categories
            .SelectMany(c => c.Products)
            .Where(p =>
                p.ExternalId.Contains(q, StringComparison.OrdinalIgnoreCase)
                || p.Name.Contains(q, StringComparison.OrdinalIgnoreCase))
            .GroupBy(p => p.ExternalId, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .Select(p => new MenuSearchHit(p.ExternalId, p.Name, flagged.Contains(p.ExternalId)))
            .Take(40)
            .ToList();
    }

    private async Task EnqueueAsync(Guid storeId, string externalId, string name, bool available, CancellationToken ct)
    {
        var evt = new OrderEvent
        {
            StoreId = storeId,
            OrderRef = externalId,
            EventId = Guid.NewGuid().ToString(),
            EventType = "item.availability_changed",
            Outcome = available ? "available" : "unavailable",
            Detail = JsonSerializer.Serialize(new { external_id = externalId, name, available })
        };
        await outbox.EnqueueAsync(new OutboxMessage
        {
            SessionId = storeId.ToString(),
            MessageType = "item.availability_changed",
            PayloadJson = JsonSerializer.Serialize(evt)
        }, ct);
    }

    private static DateTimeOffset EndOfLocalDayUtc(string timezone)
    {
        TimeZoneInfo tz;
        try
        {
            tz = TimeZoneInfo.FindSystemTimeZoneById(timezone);
        }
        catch (TimeZoneNotFoundException)
        {
            tz = TimeZoneInfo.Utc;
        }

        var local = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, tz);
        var end = new DateTimeOffset(local.Date.AddDays(1), local.Offset);
        return end.ToUniversalTime();
    }
}
