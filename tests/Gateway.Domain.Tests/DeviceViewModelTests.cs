using Gateway.Domain.Devices;
using Gateway.Domain.Enums;
using StoreDevice.Client;
using StoreDevice.ViewModels;

namespace Gateway.Domain.Tests;

public class TicketViewModelTests
{
    [Fact]
    public void Received_ticket_primary_is_accept()
    {
        var ticket = Create(OrderStatus.Received, DeviceFunctionSets.KitchenStatusOfRecord);
        Assert.Equal("new", ticket.ColumnKey);
        Assert.Equal("Accept", ticket.PrimaryText);
        Assert.True(ticket.CanPrimary);
        Assert.Equal("Waiting for accept", ticket.SyncText);
    }

    [Fact]
    public void Accepted_ticket_primary_is_start_preparing()
    {
        var ticket = Create(OrderStatus.Accepted, DeviceFunctionSets.KitchenStatusOfRecord, posOrderId: "1");
        Assert.Equal("new", ticket.ColumnKey);
        Assert.Equal("Start preparing", ticket.PrimaryText);
        Assert.True(ticket.CanPrimary);
        Assert.Equal("In POS", ticket.SyncText);
    }

    private static TicketViewModel Create(OrderStatus status, DeviceFunction functions, string? posOrderId = null)
    {
        var order = new DeviceOrderDto(
            "OH-1",
            "A100",
            "direct_dine",
            nameof(FulfillmentType.Pickup),
            status,
            DateTimeOffset.UtcNow,
            null,
            100,
            "ZAR",
            "Ada",
            null,
            null,
            null,
            posOrderId,
            []);
        return new TicketViewModel(order, functions, _ => Task.CompletedTask, _ => Task.CompletedTask);
    }
}

public class OutOfStockViewModelTests
{
    [Fact]
    public async Task Empty_list_uses_empty_copy()
    {
        var vm = await LoadAsync("[]");
        Assert.True(vm.IsEmpty);
        Assert.Equal("Out of stock", vm.Title);
    }

    [Fact]
    public async Task Flagged_rows_show_count_and_duration_chips()
    {
        var listed = """[{"externalProductId":"3501","name":"Burger","updatedAtUtc":"2026-09-01T00:00:00Z"}]""";
        var vm = await LoadAsync(listed);
        Assert.False(vm.IsEmpty);
        Assert.Equal("Out of stock (1)", vm.Title);

        Assert.Equal("until_cleared", vm.Duration.ToApi());
        vm.Duration = AvailabilityDurationChoice.OneHour;
        Assert.Equal("one_hour", vm.Duration.ToApi());
        vm.Duration = AvailabilityDurationChoice.EndOfDay;
        Assert.Equal("end_of_day", vm.Duration.ToApi());
    }

    private static async Task<OutOfStockViewModel> LoadAsync(string json)
    {
        var handler = new StubHandler(json);
        var http = new HttpClient(handler);
        var sessions = new MemorySessions();
        var client = new GatewayDeviceClient(http, sessions);
        var vm = new OutOfStockViewModel(client);
        await vm.LoadAsync();
        return vm;
    }

    private sealed class MemorySessions : IDeviceSessionStore
    {
        private readonly DeviceSession _session = new()
        {
            GatewayBaseUrl = "https://gateway.test",
            DeviceToken = "token",
            StoreName = "Test",
            DeviceName = "Front"
        };

        public Task<DeviceSession?> GetAsync(CancellationToken ct = default) => Task.FromResult<DeviceSession?>(_session);

        public Task SaveAsync(DeviceSession session, CancellationToken ct = default) => Task.CompletedTask;

        public Task ClearAsync(CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class StubHandler(string json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
            });
    }
}
