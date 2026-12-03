using Gateway.Application.Ports;
using Gateway.Application.Repositories;
using Gateway.Application.UseCases;
using Gateway.Domain.Enums;
using Gateway.Domain.Events;
using Gateway.Domain.Orders;
using Gateway.Domain.Outbox;
using Gateway.Domain.Tenancy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Gateway.Application.Tests;

public class OrderInjectionUseCaseTests
{
    private static CanonicalOrder MakeOrder(Guid storeId, string plu = "3501") => new()
    {
        OrderRef = "OH-123",
        DisplayId = "A4F2",
        SourceChannel = "direct_dine",
        StoreId = storeId,
        FulfillmentType = FulfillmentType.Pickup,
        Currency = "ZAR",
        Items = [new CanonicalOrderItem { ExternalProductId = plu, Name = "Burger", Quantity = 1 }]
    };

    private static Mock<IStoreItemAvailabilityRepository> EmptyAvailability()
    {
        var availability = new Mock<IStoreItemAvailabilityRepository>();
        availability
            .Setup(r => r.ListActiveAsync(It.IsAny<Guid>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        return availability;
    }

    [Theory]
    [InlineData(StoreState.Draft)]
    [InlineData(StoreState.Paused)]
    [InlineData(StoreState.Deactivated)]
    public async Task Rejects_injection_when_store_is_not_active(StoreState state)
    {
        var storeId = Guid.NewGuid();
        var store = new Store { Id = storeId, Name = "Test Store", Timezone = "Africa/Johannesburg", State = state };

        var storeRepo = new Mock<IStoreRepository>();
        storeRepo.Setup(r => r.GetByIdAsync(storeId, It.IsAny<CancellationToken>())).ReturnsAsync(store);

        var services = new ServiceCollection().BuildServiceProvider();
        var useCase = new OrderInjectionUseCase(
            storeRepo.Object,
            Mock.Of<IOrderRepository>(),
            Mock.Of<IOutboxRepository>(),
            EmptyAvailability().Object,
            services,
            NullLogger<OrderInjectionUseCase>.Instance);

        var result = await useCase.ExecuteAsync(MakeOrder(storeId), CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("store_not_active", result.ErrorCode);
        Assert.False(result.Retryable);
        storeRepo.Verify(r => r.GetPosConnectionAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Resolves_adapter_by_pos_type_and_persists_on_success()
    {
        var storeId = Guid.NewGuid();
        var store = new Store { Id = storeId, Name = "Test Store", Timezone = "Africa/Johannesburg", State = StoreState.Active };
        var connection = new PosConnection { StoreId = storeId, PosType = PosType.Pilot, SecretRef = "kv://pilot-key" };

        var storeRepo = new Mock<IStoreRepository>();
        storeRepo.Setup(r => r.GetByIdAsync(storeId, It.IsAny<CancellationToken>())).ReturnsAsync(store);
        storeRepo.Setup(r => r.GetPosConnectionAsync(storeId, It.IsAny<CancellationToken>())).ReturnsAsync(connection);

        var pilotAdapter = new Mock<IPosOrderAdapter>();
        pilotAdapter
            .Setup(a => a.CreateOrderAsync(It.IsAny<CanonicalOrder>(), connection, It.IsAny<CancellationToken>()))
            .ReturnsAsync(PosOrderResult.Ok("PILOT-987", detail: "posOrderId=PILOT-987; code=0"));

        var services = new ServiceCollection()
            .AddKeyedSingleton(PosType.Pilot, pilotAdapter.Object)
            .BuildServiceProvider();

        var orderRepo = new Mock<IOrderRepository>();
        var outboxRepo = new Mock<IOutboxRepository>();

        var useCase = new OrderInjectionUseCase(
            storeRepo.Object, orderRepo.Object, outboxRepo.Object, EmptyAvailability().Object, services, NullLogger<OrderInjectionUseCase>.Instance);

        var result = await useCase.ExecuteAsync(MakeOrder(storeId), CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal("PILOT-987", result.PosOrderId);
        orderRepo.Verify(r => r.SaveAsync(It.Is<CanonicalOrder>(o => o.Status == OrderStatus.Accepted), It.IsAny<CancellationToken>()), Times.Once);
        orderRepo.Verify(r => r.AppendEventAsync(It.Is<OrderEvent>(e =>
            e.EventType == "order.status_changed"
            && e.Outcome == "success"
            && e.DurationMs != null
            && e.Detail != null
            && e.Detail.Contains("PILOT-987")), It.IsAny<CancellationToken>()), Times.Once);
        outboxRepo.Verify(r => r.EnqueueAsync(It.Is<OutboxMessage>(m => m.MessageType == "order.status_changed"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task On_failure_appends_event_with_detail_and_enqueues_outbox()
    {
        var storeId = Guid.NewGuid();
        var store = new Store { Id = storeId, Name = "Test Store", Timezone = "Africa/Johannesburg", State = StoreState.Active };
        var connection = new PosConnection { StoreId = storeId, PosType = PosType.Pilot, SecretRef = "kv://pilot-key" };

        var storeRepo = new Mock<IStoreRepository>();
        storeRepo.Setup(r => r.GetByIdAsync(storeId, It.IsAny<CancellationToken>())).ReturnsAsync(store);
        storeRepo.Setup(r => r.GetPosConnectionAsync(storeId, It.IsAny<CancellationToken>())).ReturnsAsync(connection);

        var pilotAdapter = new Mock<IPosOrderAdapter>();
        pilotAdapter
            .Setup(a => a.CreateOrderAsync(It.IsAny<CanonicalOrder>(), connection, It.IsAny<CancellationToken>()))
            .ReturnsAsync(PosOrderResult.Fail("pos_failure", "till offline", retryable: true, detail: "HTTP 503"));

        var services = new ServiceCollection()
            .AddKeyedSingleton(PosType.Pilot, pilotAdapter.Object)
            .BuildServiceProvider();

        var orderRepo = new Mock<IOrderRepository>();
        var outboxRepo = new Mock<IOutboxRepository>();

        var useCase = new OrderInjectionUseCase(
            storeRepo.Object, orderRepo.Object, outboxRepo.Object, EmptyAvailability().Object, services, NullLogger<OrderInjectionUseCase>.Instance);

        var result = await useCase.ExecuteAsync(MakeOrder(storeId), CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("pos_failure", result.ErrorCode);
        orderRepo.Verify(r => r.SaveAsync(It.IsAny<CanonicalOrder>(), It.IsAny<CancellationToken>()), Times.Never);
        orderRepo.Verify(r => r.AppendEventAsync(It.Is<OrderEvent>(e =>
            e.EventType == "order.injection_failed"
            && e.Outcome == "pos_failure"
            && e.Detail == "HTTP 503"
            && e.DurationMs != null), It.IsAny<CancellationToken>()), Times.Once);
        outboxRepo.Verify(r => r.EnqueueAsync(It.Is<OutboxMessage>(m => m.MessageType == "order.injection_failed"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Manual_store_persists_received_without_calling_pos()
    {
        var storeId = Guid.NewGuid();
        var store = new Store
        {
            Id = storeId,
            Name = "Manual Store",
            Timezone = "Africa/Johannesburg",
            State = StoreState.Active,
            AutoAcceptOrders = false
        };
        var connection = new PosConnection { StoreId = storeId, PosType = PosType.Pilot, SecretRef = "kv://pilot-key" };

        var storeRepo = new Mock<IStoreRepository>();
        storeRepo.Setup(r => r.GetByIdAsync(storeId, It.IsAny<CancellationToken>())).ReturnsAsync(store);
        storeRepo.Setup(r => r.GetPosConnectionAsync(storeId, It.IsAny<CancellationToken>())).ReturnsAsync(connection);

        var pilotAdapter = new Mock<IPosOrderAdapter>();
        var services = new ServiceCollection()
            .AddKeyedSingleton(PosType.Pilot, pilotAdapter.Object)
            .BuildServiceProvider();

        var orderRepo = new Mock<IOrderRepository>();
        var outboxRepo = new Mock<IOutboxRepository>();

        var useCase = new OrderInjectionUseCase(
            storeRepo.Object, orderRepo.Object, outboxRepo.Object, EmptyAvailability().Object, services, NullLogger<OrderInjectionUseCase>.Instance);

        var result = await useCase.ExecuteAsync(MakeOrder(storeId), CancellationToken.None);

        Assert.True(result.Success);
        Assert.Null(result.PosOrderId);
        orderRepo.Verify(r => r.SaveAsync(It.Is<CanonicalOrder>(o => o.Status == OrderStatus.Received), It.IsAny<CancellationToken>()), Times.Once);
        orderRepo.Verify(r => r.AppendEventAsync(It.Is<OrderEvent>(e => e.EventType == "order.received"), It.IsAny<CancellationToken>()), Times.Once);
        outboxRepo.Verify(r => r.EnqueueAsync(It.IsAny<OutboxMessage>(), It.IsAny<CancellationToken>()), Times.Never);
        pilotAdapter.Verify(
            a => a.CreateOrderAsync(It.IsAny<CanonicalOrder>(), It.IsAny<PosConnection>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Rejects_injection_when_item_is_86d()
    {
        var storeId = Guid.NewGuid();
        var store = new Store { Id = storeId, Name = "Test Store", Timezone = "Africa/Johannesburg", State = StoreState.Active };
        var connection = new PosConnection { StoreId = storeId, PosType = PosType.Pilot, SecretRef = "kv://pilot-key" };

        var storeRepo = new Mock<IStoreRepository>();
        storeRepo.Setup(r => r.GetByIdAsync(storeId, It.IsAny<CancellationToken>())).ReturnsAsync(store);
        storeRepo.Setup(r => r.GetPosConnectionAsync(storeId, It.IsAny<CancellationToken>())).ReturnsAsync(connection);

        var availability = new Mock<IStoreItemAvailabilityRepository>();
        availability
            .Setup(r => r.ListActiveAsync(storeId, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new StoreItemAvailability { StoreId = storeId, ExternalProductId = "3501", Name = "Burger" }
            ]);

        var pilotAdapter = new Mock<IPosOrderAdapter>();
        var services = new ServiceCollection()
            .AddKeyedSingleton(PosType.Pilot, pilotAdapter.Object)
            .BuildServiceProvider();

        var orderRepo = new Mock<IOrderRepository>();
        var useCase = new OrderInjectionUseCase(
            storeRepo.Object, orderRepo.Object, Mock.Of<IOutboxRepository>(), availability.Object, services, NullLogger<OrderInjectionUseCase>.Instance);

        var result = await useCase.ExecuteAsync(MakeOrder(storeId, "3501"), CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("unknown_plu", result.ErrorCode);
        Assert.False(result.Retryable);
        Assert.Contains("86", result.ErrorMessage);
        orderRepo.Verify(r => r.SaveAsync(It.IsAny<CanonicalOrder>(), It.IsAny<CancellationToken>()), Times.Never);
        pilotAdapter.Verify(
            a => a.CreateOrderAsync(It.IsAny<CanonicalOrder>(), It.IsAny<PosConnection>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Rejects_delivery_without_line1()
    {
        var storeId = Guid.NewGuid();
        var store = new Store { Id = storeId, Name = "Test Store", Timezone = "Africa/Johannesburg", State = StoreState.Active };
        var storeRepo = new Mock<IStoreRepository>();
        storeRepo.Setup(r => r.GetByIdAsync(storeId, It.IsAny<CancellationToken>())).ReturnsAsync(store);

        var order = MakeOrder(storeId);
        order.FulfillmentType = FulfillmentType.Delivery;

        var useCase = new OrderInjectionUseCase(
            storeRepo.Object,
            Mock.Of<IOrderRepository>(),
            Mock.Of<IOutboxRepository>(),
            EmptyAvailability().Object,
            new ServiceCollection().BuildServiceProvider(),
            NullLogger<OrderInjectionUseCase>.Instance);

        var result = await useCase.ExecuteAsync(order, CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("invalid_payload", result.ErrorCode);
        storeRepo.Verify(r => r.GetPosConnectionAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
