using ArggonStores.Application.Billing;
using ArggonStores.Domain.Abstractions;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace ArggonStores.Tests.Billing;

public class TrialLifecycleGapProcessorConcurrencyTests
{
    private static readonly Guid StoreId = Guid.Parse("97340021-0000-4000-8000-000000000021");

    [Fact]
    public async Task T_gap_concurrency_DbUpdateConcurrency_LogsWarningAndSkipsInvalidate()
    {
        var trialStart = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var sub = StoreSubscription.CreateTrial(StoreId, trialStart, SubscriptionPlan.SeedIds.B0);
        // Force end-of-trial so SaveChanges is attempted.
        sub.EnterAwaitingPaymentMethodEndOfTrial(sub.TrialEndsAt);

        var repo = new Mock<IStoreSubscriptionRepository>();
        repo.Setup(r => r.GetTrackedByStoreIdAsync(StoreId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(sub);
        repo.Setup(r => r.AddEventAsync(It.IsAny<StoreSubscriptionEvent>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var uow = new Mock<IUnitOfWork>();
        uow.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DbUpdateConcurrencyException("xmin conflict"));

        var cache = new Mock<IStoreSubscriptionAccessCache>();
        var options = Options.Create(new BillingOptions { SubscriptionsEnabled = true });

        var processor = new TrialLifecycleGapProcessor(
            options,
            repo.Object,
            uow.Object,
            cache.Object,
            NullLogger<TrialLifecycleGapProcessor>.Instance);

        // Day 7 → would EnterReadOnly; SaveChanges throws concurrency.
        await processor.ProcessStoreAsync(StoreId, sub.TrialEndsAt.AddDays(7));

        cache.Verify(c => c.Invalidate(It.IsAny<Guid>()), Times.Never);
        uow.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }
}
