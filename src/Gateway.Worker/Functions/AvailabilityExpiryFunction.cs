using Gateway.Application.UseCases;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace Gateway.Worker.Functions;

public sealed class AvailabilityExpiryFunction(
    ItemAvailabilityUseCase availability,
    ILogger<AvailabilityExpiryFunction> logger)
{
    [Function(nameof(AvailabilityExpiryFunction))]
    public async Task RunAsync([TimerTrigger("0 */5 * * * *")] TimerInfo timer, CancellationToken ct)
    {
        try
        {
            await availability.ExpireAllDueAsync(ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "86 expiry sweep failed.");
        }
    }
}
