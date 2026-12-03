using Gateway.Domain.Enums;
using Gateway.Domain.Events;
using Gateway.Portal.Presentation;

namespace Gateway.Portal.Tests;

public class PortalFormatTests
{
    [Theory]
    [InlineData(12999, "ZAR", "R 129.99")]
    [InlineData(0, "ZAR", "R 0.00")]
    [InlineData(123456789, "ZAR", "R 1 234 567.89")]
    [InlineData(1250, "usd", "USD 12.50")]
    public void Money_shows_major_units(long cents, string currency, string expected) =>
        Assert.Equal(expected, PortalFormat.Money(cents, currency));

    [Fact]
    public void DateTime_uses_store_zone_and_unambiguous_date()
    {
        var zone = PortalFormat.Zone("Africa/Johannesburg");
        var utc = new DateTimeOffset(2026, 12, 3, 8, 21, 0, TimeSpan.Zero);

        Assert.Equal("3 Dec 2026, 10:21 SAST", PortalFormat.DateTime(utc, zone));
        Assert.Equal("10:21:00", PortalFormat.Time(utc, zone));
    }

    [Fact]
    public void Unknown_zone_falls_back_to_utc() =>
        Assert.Equal(TimeZoneInfo.Utc, PortalFormat.Zone("Not/AZone"));

    [Theory]
    [InlineData(34, "34s")]
    [InlineData(97, "1m 37s")]
    [InlineData(7500, "2h 05m")]
    public void Duration_is_short(int seconds, string expected) =>
        Assert.Equal(expected, PortalFormat.Duration(TimeSpan.FromSeconds(seconds)));
}

public class EventPresentationTests
{
    private static OrderEvent Event(string type, string? outcome, string? detail, OrderStatus? status = null, int second = 0) => new()
    {
        StoreId = Guid.Empty,
        OrderRef = "DIR-489778",
        EventId = Guid.NewGuid().ToString(),
        EventType = type,
        Outcome = outcome,
        Detail = detail,
        Status = status,
        EventTimeUtc = new DateTimeOffset(2026, 12, 3, 9, 54, 0, TimeSpan.Zero).AddSeconds(second)
    };

    [Fact]
    public void Ignored_pilot_callback_is_neutral_not_red()
    {
        var view = EventPresentation.Describe(Event("pilot.callback", "ignored",
            "status=Received; transactionId=—; invoice=—; outcome=ignored {\"vendorId\":715,\"status\":\"Received\"}"));

        Assert.Equal(Tone.Neutral, view.Tone);
        Assert.Equal(Lane.Callback, view.Lane);
        Assert.StartsWith("Pilot: Received", view.Title);
        Assert.Equal("{\"vendorId\":715,\"status\":\"Received\"}", view.Payload);
        Assert.Null(EventPresentation.Field(view.Fields, "transactionId"));
    }

    [Fact]
    public void Accepted_callback_that_changes_nothing_reads_as_till_opened()
    {
        var view = EventPresentation.Describe(Event("pilot.callback", "unchanged",
            "status=Accepted; transactionId=14314-A1F6Q1; invoice=66225; outcome=unchanged\n{\"status\":\"Accepted\"}"));

        Assert.Equal(Tone.Neutral, view.Tone);
        Assert.Contains("staff opened it on the till", view.Title);
        Assert.Equal("14314-A1F6Q1", EventPresentation.Field(view.Fields, "transactionId"));
    }

    [Fact]
    public void Preparing_walked_on_the_way_to_ready_is_marked_filled_in()
    {
        var view = EventPresentation.Describe(Event("order.status_changed", "success",
            "source=pilot_callback; status=Ready", OrderStatus.Preparing));

        Assert.True(view.IsFilledInStep);
        Assert.Equal("Preparing", view.Label);
    }

    [Fact]
    public void Ready_from_pilot_is_not_filled_in()
    {
        var view = EventPresentation.Describe(Event("order.status_changed", "success",
            "source=pilot_callback; status=Ready", OrderStatus.Ready));

        Assert.False(view.IsFilledInStep);
        Assert.Equal("Order ready by the Pilot till", view.Title);
    }

    [Fact]
    public void Injection_failure_explains_known_pilot_message()
    {
        var view = EventPresentation.Describe(Event("order.injection_failed", "pos_failure",
            "[PilotApi.VendorGet] Vendor ID out of range"));

        Assert.Equal(Tone.Problem, view.Tone);
        Assert.Contains("vendor settings", view.Hint);
    }

    [Fact]
    public void Unknown_failure_code_has_no_invented_hint() =>
        Assert.Null(ErrorCatalogue.Explain("something_new", "boom"));
}

public class OrderStagesTests
{
    private static OrderEvent At(string type, int second, OrderStatus? status = null, string? detail = null, string? outcome = "success") => new()
    {
        StoreId = Guid.Empty,
        OrderRef = "DIR-489778",
        EventId = Guid.NewGuid().ToString(),
        EventType = type,
        Status = status,
        Outcome = outcome,
        Detail = detail,
        EventTimeUtc = new DateTimeOffset(2026, 12, 3, 9, 54, 41, TimeSpan.Zero).AddSeconds(second)
    };

    [Fact]
    public void Stages_come_from_real_events_and_skip_filled_in_step_in_timings()
    {
        var events = new[]
        {
            At("order.status_changed", 0, OrderStatus.Accepted, "posOrderId=1; code=0"),
            At("pilot.callback", 12, detail: "status=Accepted; outcome=unchanged", outcome: "unchanged"),
            At("pilot.callback", 109, detail: "status=Ready; outcome=applied", outcome: "applied"),
            At("order.status_changed", 109, OrderStatus.Preparing, "source=pilot_callback; status=Ready"),
            At("order.status_changed", 109, OrderStatus.Ready, "source=pilot_callback; status=Ready"),
            At("order.status_changed", 143, OrderStatus.Completed, "source=pilot_callback; status=Collected"),
        };

        var stages = OrderStages.Build(events, OrderStatus.Completed);

        Assert.Equal(["Accepted", "Till opened", "Preparing", "Ready", "Collected"], stages.Select(s => s.Name));
        Assert.True(stages.Single(s => s.Name == "Preparing").FilledIn);
        Assert.Equal(TimeSpan.FromSeconds(12), stages.Single(s => s.Name == "Till opened").SincePrevious);
        Assert.Equal(TimeSpan.FromSeconds(97), stages.Single(s => s.Name == "Ready").SincePrevious);
        Assert.Equal(TimeSpan.FromSeconds(34), stages.Single(s => s.Name == "Collected").SincePrevious);
        Assert.Equal(TimeSpan.FromSeconds(143), OrderStages.TotalTime(stages));
    }

    [Fact]
    public void Held_order_shows_received_stage()
    {
        var stages = OrderStages.Build([At("order.status_changed", 0, OrderStatus.Received)], OrderStatus.Received);

        Assert.Equal("Received", stages[0].Name);
        Assert.True(stages[0].Reached);
        Assert.False(stages.Single(s => s.Name == "Accepted").Reached);
    }

    [Fact]
    public void Short_time_adds_date_when_not_today()
    {
        var zone = PortalFormat.Zone("Africa/Johannesburg");
        var now = new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);

        Assert.Equal("10:54:53", PortalFormat.Short(now.AddMinutes(-65).AddSeconds(-7), zone, now));
        Assert.Equal("31 Aug 09:30", PortalFormat.Short(new DateTimeOffset(2026, 8, 31, 7, 30, 0, TimeSpan.Zero), zone, now));
    }

    [Fact]
    public void Unreached_stages_stay_empty()
    {
        var stages = OrderStages.Build([At("order.status_changed", 0, OrderStatus.Accepted)], OrderStatus.Accepted);

        Assert.False(stages.Single(s => s.Name == "Ready").Reached);
        Assert.Null(OrderStages.TotalTime(stages));
    }
}
