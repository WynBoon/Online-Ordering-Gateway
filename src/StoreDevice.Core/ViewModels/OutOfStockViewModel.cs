using StoreDevice.Client;

namespace StoreDevice.ViewModels;

public sealed class OutOfStockViewModel(GatewayDeviceClient client) : ObservableViewModel
{
    private IReadOnlyList<AvailabilityItemDto> _items = [];
    private IReadOnlyList<MenuSearchHitDto> _hits = [];
    private string _query = "";
    private string? _error;
    private bool _busy;
    private AvailabilityDurationChoice _duration = AvailabilityDurationChoice.UntilCleared;
    private CancellationTokenSource? _searchCts;

    public IReadOnlyList<AvailabilityItemDto> Items
    {
        get => _items;
        private set
        {
            if (Set(ref _items, value))
            {
                Raise(nameof(Title));
                Raise(nameof(IsEmpty));
            }
        }
    }

    public IReadOnlyList<MenuSearchHitDto> Hits
    {
        get => _hits;
        private set => Set(ref _hits, value);
    }

    public string Query
    {
        get => _query;
        set
        {
            if (Set(ref _query, value))
            {
                _ = SearchDebouncedAsync();
            }
        }
    }

    public string? Error
    {
        get => _error;
        set
        {
            if (Set(ref _error, value))
            {
                Raise(nameof(HasError));
            }
        }
    }

    public bool Busy
    {
        get => _busy;
        set => Set(ref _busy, value);
    }

    public AvailabilityDurationChoice Duration
    {
        get => _duration;
        set => Set(ref _duration, value);
    }

    public string Title => Items.Count == 0 ? "Out of stock" : $"Out of stock ({Items.Count})";

    public bool IsEmpty => Items.Count == 0;

    public bool HasError => !string.IsNullOrWhiteSpace(Error);

    public async Task LoadAsync(CancellationToken ct = default)
    {
        Busy = true;
        Error = null;
        try
        {
            Items = await client.ListAvailabilityAsync(ct);
        }
        catch (Exception ex)
        {
            Error = ex.Message;
        }
        finally
        {
            Busy = false;
        }
    }

    public async Task ClearAsync(AvailabilityItemDto item, CancellationToken ct = default)
    {
        Error = null;
        try
        {
            await client.ClearAvailabilityAsync(item.ExternalProductId, ct);
            await LoadAsync(ct);
        }
        catch (Exception ex)
        {
            Error = ex.Message;
        }
    }

    public async Task FlagAsync(MenuSearchHitDto hit, CancellationToken ct = default)
    {
        if (hit.AlreadyOutOfStock)
        {
            return;
        }

        Error = null;
        try
        {
            await client.FlagAvailabilityAsync(hit.ExternalProductId, hit.Name, Duration.ToApi(), ct);
            Query = "";
            Hits = [];
            await LoadAsync(ct);
        }
        catch (Exception ex)
        {
            Error = ex.Message;
        }
    }

    private async Task SearchDebouncedAsync()
    {
        _searchCts?.Cancel();
        _searchCts = new CancellationTokenSource();
        var ct = _searchCts.Token;
        var q = Query.Trim();
        if (q.Length < 3)
        {
            Hits = [];
            return;
        }

        try
        {
            await Task.Delay(150, ct);
            Hits = await client.SearchMenuAsync(q, ct);
        }
        catch (OperationCanceledException)
        {
            // newer keystroke
        }
        catch (Exception ex)
        {
            Error = ex.Message;
        }
    }
}

public enum AvailabilityDurationChoice
{
    UntilCleared,
    OneHour,
    EndOfDay
}

public static class AvailabilityDurationChoiceExtensions
{
    public static string ToApi(this AvailabilityDurationChoice choice) => choice switch
    {
        AvailabilityDurationChoice.OneHour => "one_hour",
        AvailabilityDurationChoice.EndOfDay => "end_of_day",
        _ => "until_cleared"
    };
}
