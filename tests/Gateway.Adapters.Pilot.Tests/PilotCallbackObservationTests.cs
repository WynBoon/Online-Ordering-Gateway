using Gateway.Domain.Enums;

namespace Gateway.Adapters.Pilot.Tests;

public class PilotCallbackObservationTests
{
    [Fact]
    public void Accepted_again_is_recorded_and_does_not_move()
    {
        var mapped = PilotCallbackStatus.TryMap("Accepted", out var status);

        var outcome = PilotCallbackObservation.Outcome(hadStatus: true, mapped, OrderStatus.Accepted, status);

        Assert.Equal("unchanged", outcome);
    }

    [Fact]
    public void Ready_from_accepted_walks_preparing_then_ready()
    {
        var mapped = PilotCallbackStatus.TryMap("Ready", out var status);
        var outcome = PilotCallbackObservation.Outcome(hadStatus: true, mapped, OrderStatus.Accepted, status);
        var steps = PilotCallbackStatus.Steps(OrderStatus.Accepted, status);

        Assert.Equal("applied", outcome);
        Assert.Equal([OrderStatus.Preparing, OrderStatus.Ready], steps);
    }

    [Fact]
    public void Collected_is_completed()
    {
        var mapped = PilotCallbackStatus.TryMap("Collected", out var status);

        Assert.True(mapped);
        Assert.Equal(OrderStatus.Completed, status);
        Assert.Equal(
            [OrderStatus.Preparing, OrderStatus.Ready, OrderStatus.Completed],
            PilotCallbackStatus.Steps(OrderStatus.Accepted, status));
    }

    [Fact]
    public void Received_after_accepted_is_ignored()
    {
        var mapped = PilotCallbackStatus.TryMap("Received", out var status);
        var outcome = PilotCallbackObservation.Outcome(hadStatus: true, mapped, OrderStatus.Accepted, status);

        Assert.Equal("ignored", outcome);
        Assert.Empty(PilotCallbackStatus.Steps(OrderStatus.Accepted, status));
    }

    [Fact]
    public void Unknown_status_is_unmapped()
    {
        var mapped = PilotCallbackStatus.TryMap("Voided", out _);
        var outcome = PilotCallbackObservation.Outcome(hadStatus: true, mapped, OrderStatus.Accepted, default);

        Assert.Equal("unmapped", outcome);
    }

    [Fact]
    public void Detail_keeps_the_pilot_status_and_body()
    {
        const string body = """{"vendorId":715,"status":"Ready","transactionId":"13305-A007P1","InvoiceNumber":"107"}""";

        var detail = PilotCallbackObservation.FormatDetail("Ready", "13305-A007P1", "107", "applied", body);

        Assert.Contains("status=Ready", detail);
        Assert.Contains("transactionId=13305-A007P1", detail);
        Assert.Contains("invoice=107", detail);
        Assert.Contains("outcome=applied", detail);
        Assert.Contains(body, detail);
    }
}
