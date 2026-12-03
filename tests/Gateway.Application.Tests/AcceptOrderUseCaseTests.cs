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

public class AcceptOrderUseCaseTests
{
    [Fact]
    public async Task Accept_injects_pos_and_enqueues_accepted_webhook()
    {
        var storeId = Guid.NewGuid();
        var store = Active(storeId);
        var connection = new PosConnection { StoreId = storeId, PosType = PosType.Pilot, SecretRef = "k" };
        var order = Held(storeId);

        var storeRepo = new Mock<IStoreRepository>();
        storeRepo.Setup(r => r.GetByIdAsync(storeId, It.IsAny<CancellationToken>())).ReturnsAsync(store);
        storeRepo.Setup(r => r.GetPosConnectionAsync(storeId, It.IsAny<CancellationToken>())).ReturnsAsync(connection);

        var orderRepo = new Mock<IOrderRepository>();
        orderRepo.Setup(r => r.GetByOrderRefAsync(order.OrderRef, It.IsAny<CancellationToken>())).ReturnsAsync(order);

        var outboxRepo = new Mock<IOutboxRepository>();
        var adapter = new Mock<IPosOrderAdapter>();
        adapter
            .Setup(a => a.CreateOrderAsync(order, connection, It.IsAny<CancellationToken>()))
            .ReturnsAsync(PosOrderResult.Ok("PILOT-1"));

        var services = new ServiceCollection().AddKeyedSingleton(PosType.Pilot, adapter.Object).BuildServiceProvider();
        var injection = new OrderInjectionUseCase(
            storeRepo.Object, orderRepo.Object, outboxRepo.Object, EmptyAvailability().Object, services, NullLogger<OrderInjectionUseCase>.Instance);
        var useCase = new AcceptOrderUseCase(
            storeRepo.Object, orderRepo.Object, injection, NullLogger<AcceptOrderUseCase>.Instance);

        await useCase.ExecuteAsync(storeId, order.OrderRef, "source=test", CancellationToken.None);

        Assert.Equal(OrderStatus.Accepted, order.Status);
        Assert.Equal("PILOT-1", order.PosOrderId);
        outboxRepo.Verify(
            r => r.EnqueueAsync(It.Is<OutboxMessage>(m => m.MessageType == "order.status_changed"), It.IsAny<CancellationToken>()),
            Times.Once);
        orderRepo.Verify(
            r => r.AppendEventAsync(It.Is<OrderEvent>(e => e.Status == OrderStatus.Accepted), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Accept_pos_failure_leaves_order_received()
    {
        var storeId = Guid.NewGuid();
        var store = Active(storeId);
        var connection = new PosConnection { StoreId = storeId, PosType = PosType.Pilot, SecretRef = "k" };
        var order = Held(storeId);

        var storeRepo = new Mock<IStoreRepository>();
        storeRepo.Setup(r => r.GetByIdAsync(storeId, It.IsAny<CancellationToken>())).ReturnsAsync(store);
        storeRepo.Setup(r => r.GetPosConnectionAsync(storeId, It.IsAny<CancellationToken>())).ReturnsAsync(connection);

        var orderRepo = new Mock<IOrderRepository>();
        orderRepo.Setup(r => r.GetByOrderRefAsync(order.OrderRef, It.IsAny<CancellationToken>())).ReturnsAsync(order);

        var outboxRepo = new Mock<IOutboxRepository>();
        var adapter = new Mock<IPosOrderAdapter>();
        adapter
            .Setup(a => a.CreateOrderAsync(order, connection, It.IsAny<CancellationToken>()))
            .ReturnsAsync(PosOrderResult.Fail("pos_failure", "till down", retryable: true));

        var services = new ServiceCollection().AddKeyedSingleton(PosType.Pilot, adapter.Object).BuildServiceProvider();
        var injection = new OrderInjectionUseCase(
            storeRepo.Object, orderRepo.Object, outboxRepo.Object, EmptyAvailability().Object, services, NullLogger<OrderInjectionUseCase>.Instance);
        var useCase = new AcceptOrderUseCase(
            storeRepo.Object, orderRepo.Object, injection, NullLogger<AcceptOrderUseCase>.Instance);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            useCase.ExecuteAsync(storeId, order.OrderRef, null, CancellationToken.None));

        Assert.Contains("till down", ex.Message);
        Assert.Equal(OrderStatus.Received, order.Status);
        Assert.Null(order.PosOrderId);
        orderRepo.Verify(
            r => r.SaveAsync(It.Is<CanonicalOrder>(o => o.Status == OrderStatus.Accepted), It.IsAny<CancellationToken>()),
            Times.Never);
        outboxRepo.Verify(
            r => r.EnqueueAsync(It.Is<OutboxMessage>(m => m.MessageType == "order.status_changed"), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Accept_86d_item_leaves_order_received()
    {
        var storeId = Guid.NewGuid();
        var store = Active(storeId);
        var connection = new PosConnection { StoreId = storeId, PosType = PosType.Pilot, SecretRef = "k" };
        var order = Held(storeId);

        var storeRepo = new Mock<IStoreRepository>();
        storeRepo.Setup(r => r.GetByIdAsync(storeId, It.IsAny<CancellationToken>())).ReturnsAsync(store);
        storeRepo.Setup(r => r.GetPosConnectionAsync(storeId, It.IsAny<CancellationToken>())).ReturnsAsync(connection);

        var orderRepo = new Mock<IOrderRepository>();
        orderRepo.Setup(r => r.GetByOrderRefAsync(order.OrderRef, It.IsAny<CancellationToken>())).ReturnsAsync(order);

        var availability = new Mock<IStoreItemAvailabilityRepository>();
        availability
            .Setup(r => r.ListActiveAsync(storeId, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new StoreItemAvailability { StoreId = storeId, ExternalProductId = "3501", Name = "Burger" }
            ]);

        var adapter = new Mock<IPosOrderAdapter>();
        var services = new ServiceCollection().AddKeyedSingleton(PosType.Pilot, adapter.Object).BuildServiceProvider();
        var injection = new OrderInjectionUseCase(
            storeRepo.Object, orderRepo.Object, Mock.Of<IOutboxRepository>(), availability.Object, services, NullLogger<OrderInjectionUseCase>.Instance);
        var useCase = new AcceptOrderUseCase(
            storeRepo.Object, orderRepo.Object, injection, NullLogger<AcceptOrderUseCase>.Instance);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            useCase.ExecuteAsync(storeId, order.OrderRef, null, CancellationToken.None));

        Assert.Contains("86", ex.Message);
        Assert.Equal(OrderStatus.Received, order.Status);
        adapter.Verify(
            a => a.CreateOrderAsync(It.IsAny<CanonicalOrder>(), It.IsAny<PosConnection>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    private static Store Active(Guid storeId) => new()
    {
        Id = storeId,
        Name = "Test",
        Timezone = "Africa/Johannesburg",
        State = StoreState.Active,
        AutoAcceptOrders = false
    };

    private static CanonicalOrder Held(Guid storeId) => new()
    {
        OrderRef = "OH-HOLD",
        DisplayId = "H1",
        SourceChannel = "direct_dine",
        StoreId = storeId,
        Currency = "ZAR",
        Status = OrderStatus.Received,
        Items = [new CanonicalOrderItem { ExternalProductId = "3501", Name = "Burger", Quantity = 1 }]
    };

    private static Mock<IStoreItemAvailabilityRepository> EmptyAvailability()
    {
        var availability = new Mock<IStoreItemAvailabilityRepository>();
        availability
            .Setup(r => r.ListActiveAsync(It.IsAny<Guid>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        return availability;
    }
}
