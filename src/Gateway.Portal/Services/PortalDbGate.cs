namespace Gateway.Portal.Services;

/// <summary>
/// Blazor prerender runs child OnParametersSetAsync in parallel on one scoped
/// DbContext. Serialize portal queries so EF does not throw "A second operation
/// was started on this context instance".
/// </summary>
public sealed class PortalDbGate
{
    private readonly SemaphoreSlim _mutex = new(1, 1);

    public async Task RunAsync(Func<Task> work)
    {
        await _mutex.WaitAsync();
        try
        {
            await work();
        }
        finally
        {
            _mutex.Release();
        }
    }

    public async Task<T> RunAsync<T>(Func<Task<T>> work)
    {
        await _mutex.WaitAsync();
        try
        {
            return await work();
        }
        finally
        {
            _mutex.Release();
        }
    }
}
