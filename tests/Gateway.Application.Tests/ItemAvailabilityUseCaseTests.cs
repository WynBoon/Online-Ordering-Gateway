using Gateway.Application.Ports;
using Gateway.Application.Repositories;
using Gateway.Application.UseCases;
using Gateway.Domain.Menu;
using Gateway.Domain.Outbox;
using Gateway.Domain.Tenancy;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace Gateway.Application.Tests;

public class ItemAvailabilityUseCaseTests
{
    [Fact]
    public async Task Flag_enqueues_unavailable_and_omits_plu_from_channel_menu()
    {
        var storeId = Guid.NewGuid();
        var (availability, menu, outbox, useCase, sync) = Harness(storeId, "3501", "Burger");

        await useCase.FlagAsync(storeId, "3501", "Burger", AvailabilityDuration.UntilCleared, "Africa/Johannesburg", CancellationToken.None);

        availability.Verify(
            r => r.UpsertUnavailableAsync(
                It.Is<StoreItemAvailability>(a => a.ExternalProductId == "3501" && a.UnavailableUntilUtc == null),
                It.IsAny<CancellationToken>()),
            Times.Once);
        outbox.Verify(
            r => r.EnqueueAsync(It.Is<OutboxMessage>(m => m.MessageType == "item.availability_changed"), It.IsAny<CancellationToken>()),
            Times.Once);

        var filtered = await sync.GetMenuAsync(storeId, CancellationToken.None);
        Assert.NotNull(filtered);
        Assert.Empty(filtered.Categories);
    }

    [Fact]
    public async Task Clear_returns_plu_to_menu()
    {
        var storeId = Guid.NewGuid();
        var (availability, _, outbox, useCase, sync) = Harness(storeId, "3501", "Burger", flagged: true);

        await useCase.ClearAsync(storeId, "3501", CancellationToken.None);

        availability.Verify(r => r.RemoveAsync(storeId, "3501", It.IsAny<CancellationToken>()), Times.Once);
        outbox.Verify(
            r => r.EnqueueAsync(It.Is<OutboxMessage>(m => m.MessageType == "item.availability_changed"), It.IsAny<CancellationToken>()),
            Times.Once);

        var filtered = await sync.GetMenuAsync(storeId, CancellationToken.None);
        Assert.Contains(filtered!.Categories.SelectMany(c => c.Products), p => p.ExternalId == "3501");
    }

    [Fact]
    public async Task Expire_due_enqueues_available()
    {
        var storeId = Guid.NewGuid();
        var due = new StoreItemAvailability
        {
            StoreId = storeId,
            ExternalProductId = "3501",
            Name = "Burger",
            UnavailableUntilUtc = DateTimeOffset.UtcNow.AddMinutes(-1)
        };

        var availability = new Mock<IStoreItemAvailabilityRepository>();
        availability
            .Setup(r => r.ExpireDueAsync(It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([due]);

        var outbox = new Mock<IOutboxRepository>();
        var menu = new Mock<IPosMenuAdapter>();
        var storeRepo = new Mock<IStoreRepository>();
        var services = new ServiceCollection().AddKeyedSingleton(PosTypePilot, menu.Object).BuildServiceProvider();
        var sync = new MenuSyncUseCase(storeRepo.Object, availability.Object, services);
        var useCase = new ItemAvailabilityUseCase(availability.Object, outbox.Object, sync);

        await useCase.ExpireAllDueAsync(CancellationToken.None);

        outbox.Verify(
            r => r.EnqueueAsync(It.Is<OutboxMessage>(m => m.MessageType == "item.availability_changed"), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Search_marks_already_out_of_stock()
    {
        var storeId = Guid.NewGuid();
        var (availability, _, _, useCase, _) = Harness(storeId, "3501", "Burger", flagged: true);

        var hits = await useCase.SearchMenuAsync(storeId, "bur", CancellationToken.None);
        var hit = Assert.Single(hits);
        Assert.Equal("3501", hit.ExternalId);
        Assert.True(hit.AlreadyOutOfStock);
    }

    private static readonly Domain.Enums.PosType PosTypePilot = Domain.Enums.PosType.Pilot;

    private static (
        Mock<IStoreItemAvailabilityRepository> Availability,
        Mock<IPosMenuAdapter> Menu,
        Mock<IOutboxRepository> Outbox,
        ItemAvailabilityUseCase UseCase,
        MenuSyncUseCase Sync)
        Harness(Guid storeId, string plu, string name, bool flagged = false)
    {
        var connection = new PosConnection { StoreId = storeId, PosType = PosTypePilot, SecretRef = "k" };
        var storeRepo = new Mock<IStoreRepository>();
        storeRepo.Setup(r => r.GetPosConnectionAsync(storeId, It.IsAny<CancellationToken>())).ReturnsAsync(connection);

        var menu = new Mock<IPosMenuAdapter>();
        menu.Setup(a => a.GetMenuAsync(connection, It.IsAny<CancellationToken>())).ReturnsAsync(new CanonicalMenu
        {
            StoreId = storeId,
            Categories =
            [
                new MenuCategory
                {
                    ExternalId = "mains",
                    Name = "Mains",
                    Products = [new MenuProduct { ExternalId = plu, Name = name, PriceCents = 100 }]
                }
            ]
        });

        var flaggedRows = flagged
            ? new List<StoreItemAvailability>
            {
                new() { StoreId = storeId, ExternalProductId = plu, Name = name }
            }
            : new List<StoreItemAvailability>();

        var availability = new Mock<IStoreItemAvailabilityRepository>();
        availability
            .Setup(r => r.ListActiveAsync(storeId, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => flaggedRows);
        availability
            .Setup(r => r.UpsertUnavailableAsync(It.IsAny<StoreItemAvailability>(), It.IsAny<CancellationToken>()))
            .Callback<StoreItemAvailability, CancellationToken>((row, _) =>
            {
                flaggedRows.RemoveAll(a => a.ExternalProductId.Equals(row.ExternalProductId, StringComparison.OrdinalIgnoreCase));
                flaggedRows.Add(row);
            })
            .Returns(Task.CompletedTask);
        availability
            .Setup(r => r.RemoveAsync(storeId, plu, It.IsAny<CancellationToken>()))
            .Callback(() => flaggedRows.Clear())
            .Returns(Task.CompletedTask);
        availability
            .Setup(r => r.GetAsync(storeId, plu, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => flaggedRows.FirstOrDefault());
        availability
            .Setup(r => r.ExpireDueAsync(It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var outbox = new Mock<IOutboxRepository>();
        var services = new ServiceCollection().AddKeyedSingleton(PosTypePilot, menu.Object).BuildServiceProvider();
        var sync = new MenuSyncUseCase(storeRepo.Object, availability.Object, services);
        var useCase = new ItemAvailabilityUseCase(availability.Object, outbox.Object, sync);
        return (availability, menu, outbox, useCase, sync);
    }
}
