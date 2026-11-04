using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Constancia;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.Billing.Constancia;

/// <summary>
/// Reviewer #1175 M1: real Postgres coverage for the platform overdue keyset
/// (<see cref="SubscriptionConstanciaRepository.ListOverduePendingAsync"/>) and
/// per-store alert write under <c>RunAs(storeId)</c>.
/// </summary>
public class SubscriptionConstanciaOverduePostgreSqlTests
    : IClassFixture<PostgreSqlDatabaseFixture<SubscriptionConstanciaOverduePostgreSqlTests>>
{
    private readonly PostgreSqlDatabaseFixture<SubscriptionConstanciaOverduePostgreSqlTests> _fixture;

    public SubscriptionConstanciaOverduePostgreSqlTests(
        PostgreSqlDatabaseFixture<SubscriptionConstanciaOverduePostgreSqlTests> fixture) =>
        _fixture = fixture;

    [Fact]
    public async Task ListOverduePending_TwoStores_FiltersAlertedAndNotDue_AndSweepWritesStoreScopedEvent()
    {
        await _fixture.ResetDatabaseAsync();
        await EnsurePlanAsync();

        var now = DateTime.Parse("2026-11-03T18:00:00Z").ToUniversalTime();
        var storeA = Guid.Parse("a1175000-0000-4000-8000-00000000000a");
        var storeB = Guid.Parse("b1175000-0000-4000-8000-00000000000b");
        var storeC = Guid.Parse("c1175000-0000-4000-8000-00000000000c");

        SubscriptionConstancia overdueA;
        SubscriptionConstancia overdueBAlerted;
        SubscriptionConstancia notDueC;

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(storeA, "Constancia A", "1 A", null, null, null, null, null, null, "c1175-a", now));
            seed.Stores.Add(new Store(storeB, "Constancia B", "1 B", null, null, null, null, null, null, "c1175-b", now));
            seed.Stores.Add(new Store(storeC, "Constancia C", "1 C", null, null, null, null, null, null, "c1175-c", now));
            await seed.SaveChangesAsync();

            var subA = StoreSubscription.CreateTrial(storeA, now.AddDays(-20), SubscriptionPlan.SeedIds.B0);
            subA.ActivateFromTrialWithPeriod(now.AddDays(-19), now.AddDays(-19), now.AddDays(-19).AddMonths(1));
            subA.CancelByBaja(now.AddHours(-80));
            var subB = StoreSubscription.CreateTrial(storeB, now.AddDays(-20), SubscriptionPlan.SeedIds.B0);
            subB.ActivateFromTrialWithPeriod(now.AddDays(-19), now.AddDays(-19), now.AddDays(-19).AddMonths(1));
            subB.CancelByBaja(now.AddHours(-80));
            var subC = StoreSubscription.CreateTrial(storeC, now.AddDays(-20), SubscriptionPlan.SeedIds.B0);
            subC.ActivateFromTrialWithPeriod(now.AddDays(-19), now.AddDays(-19), now.AddDays(-19).AddMonths(1));
            subC.CancelByBaja(now.AddHours(-1));
            seed.StoreSubscriptions.AddRange(subA, subB, subC);
            await seed.SaveChangesAsync();

            var reqA = SubscriptionCancellationRequest.Create(
                storeA, subA.Id, SubscriptionCancelReasons.Baja, "TRAMITE-A-1175", now.AddHours(-80), null, null, null);
            var reqB = SubscriptionCancellationRequest.Create(
                storeB, subB.Id, SubscriptionCancelReasons.Baja, "TRAMITE-B-1175", now.AddHours(-80), null, null, null);
            var reqC = SubscriptionCancellationRequest.Create(
                storeC, subC.Id, SubscriptionCancelReasons.Baja, "TRAMITE-C-1175", now.AddHours(-1), null, null, null);
            seed.SubscriptionCancellationRequests.AddRange(reqA, reqB, reqC);
            await seed.SaveChangesAsync();

            overdueA = SubscriptionConstancia.Create(
                storeA, subA.Id, reqA.Id, SubscriptionCancelReasons.Baja, reqA.TramiteId,
                requestedAtUtc: reqA.RequestedAt, contentBody: "templateKey=" + SubscriptionConstancia.PlaceholderTemplateKey + "\ntramiteId=A", templateKey: SubscriptionConstancia.PlaceholderTemplateKey,
                createdAtUtc: reqA.RequestedAt);
            overdueBAlerted = SubscriptionConstancia.Create(
                storeB, subB.Id, reqB.Id, SubscriptionCancelReasons.Baja, reqB.TramiteId,
                requestedAtUtc: reqB.RequestedAt, contentBody: "templateKey=" + SubscriptionConstancia.PlaceholderTemplateKey + "\ntramiteId=B", templateKey: SubscriptionConstancia.PlaceholderTemplateKey,
                createdAtUtc: reqB.RequestedAt);
            notDueC = SubscriptionConstancia.Create(
                storeC, subC.Id, reqC.Id, SubscriptionCancelReasons.Baja, reqC.TramiteId,
                requestedAtUtc: reqC.RequestedAt, contentBody: "templateKey=" + SubscriptionConstancia.PlaceholderTemplateKey + "\ntramiteId=C", templateKey: SubscriptionConstancia.PlaceholderTemplateKey,
                createdAtUtc: reqC.RequestedAt);
            seed.SubscriptionConstancias.AddRange(overdueA, overdueBAlerted, notDueC);
            await seed.SaveChangesAsync();

            // (b) prior overdue event for B — ProviderReference = TramiteId.
            seed.StoreSubscriptionEvents.Add(StoreSubscriptionEvent.Create(
                storeB,
                subB.Id,
                fromStatus: SubscriptionStatus.Cancelled,
                toStatus: SubscriptionStatus.Cancelled,
                reason: StoreSubscriptionEvent.Reasons.ConstanciaOverdue72h,
                utcNow: now.AddHours(-1),
                providerReference: overdueBAlerted.TramiteId));
            await seed.SaveChangesAsync();
        }

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        var constanciaRepo = new SubscriptionConstanciaRepository(ctx);
        var subRepo = new StoreSubscriptionRepository(ctx);
        var uow = new UnitOfWork(ctx);

        // (a)(b)(c): platform list sees only store A's overdue row.
        List<SubscriptionConstancia> listed;
        using (tenant.RunAsPlatform(ConstanciaOverdueTracker.PlatformSweepReason))
        {
            listed = (await constanciaRepo.ListOverduePendingAsync(now, afterId: null, take: 100)).ToList();
        }

        Assert.Single(listed);
        Assert.Equal(overdueA.Id, listed[0].Id);
        Assert.Equal(storeA, listed[0].StoreId);
        Assert.DoesNotContain(listed, r => r.Id == overdueBAlerted.Id);
        Assert.DoesNotContain(listed, r => r.Id == notDueC.Id);

        // (d): sweep writes the overdue event under store A only.
        var deliveryRepo = new SubscriptionConstanciaDeliveryRepository(ctx);
        var tracker = new ConstanciaOverdueTracker(
            Options.Create(new BillingOptions { SubscriptionsEnabled = true }),
            constanciaRepo,
            deliveryRepo,
            subRepo,
            uow,
            tenant,
            new FixedTimeProvider(now),
            NullLogger<ConstanciaOverdueTracker>.Instance);

        int alerted;
        using (tenant.RunAsPlatform(ConstanciaOverdueTracker.PlatformSweepReason))
        {
            alerted = await tracker.SweepAsync();
        }

        Assert.Equal(1, alerted);

        using (tenant.RunAs(storeA, "assert-event-a"))
        {
            var eventsA = await ctx.StoreSubscriptionEvents.AsNoTracking()
                .Where(e => e.StoreId == storeA && e.Reason == StoreSubscriptionEvent.Reasons.ConstanciaOverdue72h)
                .ToListAsync();
            var evt = Assert.Single(eventsA);
            Assert.Equal(overdueA.TramiteId, evt.ProviderReference);
            Assert.Equal(SubscriptionStatus.Cancelled, evt.FromStatus);
            Assert.Equal(SubscriptionStatus.Cancelled, evt.ToStatus);
        }

        using (tenant.RunAs(storeB, "assert-event-b"))
        {
            var eventsB = await ctx.StoreSubscriptionEvents.AsNoTracking()
                .Where(e => e.StoreId == storeB && e.Reason == StoreSubscriptionEvent.Reasons.ConstanciaOverdue72h)
                .ToListAsync();
            Assert.Single(eventsB); // the pre-seeded one only
        }

        using (tenant.RunAs(storeC, "assert-event-c"))
        {
            Assert.Empty(await ctx.StoreSubscriptionEvents.AsNoTracking()
                .Where(e => e.StoreId == storeC && e.Reason == StoreSubscriptionEvent.Reasons.ConstanciaOverdue72h)
                .ToListAsync());
        }

        // Second sweep is a no-op (idempotent).
        using (tenant.RunAsPlatform(ConstanciaOverdueTracker.PlatformSweepReason))
        {
            Assert.Equal(0, await tracker.SweepAsync());
        }
    }

    [Fact]
    public async Task ListOverduePending_DeliveredExcluded_UnknownStillPending()
    {
        await _fixture.ResetDatabaseAsync();
        await EnsurePlanAsync();

        var now = DateTime.Parse("2026-11-04T18:00:00Z").ToUniversalTime();
        var storeD = Guid.Parse("d1005b00-0000-4000-8000-00000000000a");
        var storeU = Guid.Parse("e1005b00-0000-4000-8000-00000000000b");

        SubscriptionConstancia deliveredRow;
        SubscriptionConstancia unknownRow;

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(storeD, "Delivered", "1 D", null, null, null, null, null, null, "c1005b-d", now));
            seed.Stores.Add(new Store(storeU, "Unknown", "1 U", null, null, null, null, null, null, "c1005b-u", now));
            await seed.SaveChangesAsync();

            var subD = StoreSubscription.CreateTrial(storeD, now.AddDays(-20), SubscriptionPlan.SeedIds.B0);
            subD.ActivateFromTrialWithPeriod(now.AddDays(-19), now.AddDays(-19), now.AddDays(-19).AddMonths(1));
            subD.CancelByBaja(now.AddHours(-80));
            var subU = StoreSubscription.CreateTrial(storeU, now.AddDays(-20), SubscriptionPlan.SeedIds.B0);
            subU.ActivateFromTrialWithPeriod(now.AddDays(-19), now.AddDays(-19), now.AddDays(-19).AddMonths(1));
            subU.CancelByBaja(now.AddHours(-80));
            seed.StoreSubscriptions.AddRange(subD, subU);
            await seed.SaveChangesAsync();

            var reqD = SubscriptionCancellationRequest.Create(
                storeD, subD.Id, SubscriptionCancelReasons.Baja, "TRAMITE-D-1005B", now.AddHours(-80), null, null, null);
            var reqU = SubscriptionCancellationRequest.Create(
                storeU, subU.Id, SubscriptionCancelReasons.Baja, "TRAMITE-U-1005B", now.AddHours(-80), null, null, null);
            seed.SubscriptionCancellationRequests.AddRange(reqD, reqU);
            await seed.SaveChangesAsync();

            deliveredRow = SubscriptionConstancia.Create(
                storeD, subD.Id, reqD.Id, SubscriptionCancelReasons.Baja, reqD.TramiteId,
                requestedAtUtc: reqD.RequestedAt, contentBody: "placeholder-d", templateKey: SubscriptionConstancia.PlaceholderTemplateKey,
                createdAtUtc: reqD.RequestedAt);
            unknownRow = SubscriptionConstancia.Create(
                storeU, subU.Id, reqU.Id, SubscriptionCancelReasons.Baja, reqU.TramiteId,
                requestedAtUtc: reqU.RequestedAt, contentBody: "placeholder-u", templateKey: SubscriptionConstancia.PlaceholderTemplateKey,
                createdAtUtc: reqU.RequestedAt);
            seed.SubscriptionConstancias.AddRange(deliveredRow, unknownRow);
            await seed.SaveChangesAsync();

            seed.SubscriptionConstanciaDeliveries.Add(SubscriptionConstanciaDelivery.Create(
                deliveredRow.Id, storeD, SubscriptionConstanciaDelivery.ChannelEmail,
                SubscriptionConstanciaDelivery.OutcomeDelivered, now.AddHours(-1),
                SubscriptionConstanciaDelivery.MessageTypeConstancia));
            seed.SubscriptionConstanciaDeliveries.Add(SubscriptionConstanciaDelivery.Create(
                unknownRow.Id, storeU, SubscriptionConstanciaDelivery.ChannelEmail,
                SubscriptionConstanciaDelivery.OutcomeUnknown, now.AddHours(-1),
                SubscriptionConstanciaDelivery.MessageTypeConstancia));
            await seed.SaveChangesAsync();
        }

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        var constanciaRepo = new SubscriptionConstanciaRepository(ctx);

        List<SubscriptionConstancia> listed;
        using (tenant.RunAsPlatform(ConstanciaOverdueTracker.PlatformSweepReason))
        {
            listed = (await constanciaRepo.ListOverduePendingAsync(now, afterId: null, take: 100)).ToList();
        }

        Assert.Single(listed);
        Assert.Equal(unknownRow.Id, listed[0].Id);
        Assert.DoesNotContain(listed, r => r.Id == deliveredRow.Id);
    }

    [Fact]
    public async Task ListOverduePending_DeliveredAcuse_DoesNotHideOverdueConstancia()
    {
        await _fixture.ResetDatabaseAsync();
        await EnsurePlanAsync();

        var now = DateTime.Parse("2026-11-04T18:00:00Z").ToUniversalTime();
        var storeId = Guid.Parse("f1005b00-0000-4000-8000-00000000000c");

        SubscriptionConstancia row;
        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(storeId, "AcuseOnly", "1 A", null, null, null, null, null, null, "c1005b-a", now));
            await seed.SaveChangesAsync();

            var sub = StoreSubscription.CreateTrial(storeId, now.AddDays(-20), SubscriptionPlan.SeedIds.B0);
            sub.ActivateFromTrialWithPeriod(now.AddDays(-19), now.AddDays(-19), now.AddDays(-19).AddMonths(1));
            sub.CancelByBaja(now.AddHours(-80));
            seed.StoreSubscriptions.Add(sub);
            await seed.SaveChangesAsync();

            var req = SubscriptionCancellationRequest.Create(
                storeId, sub.Id, SubscriptionCancelReasons.Baja, "TRAMITE-ACUSE-ONLY", now.AddHours(-80), null, null, null);
            seed.SubscriptionCancellationRequests.Add(req);
            await seed.SaveChangesAsync();

            row = SubscriptionConstancia.Create(
                storeId, sub.Id, req.Id, SubscriptionCancelReasons.Baja, req.TramiteId,
                requestedAtUtc: req.RequestedAt, contentBody: "placeholder-a", templateKey: SubscriptionConstancia.PlaceholderTemplateKey,
                createdAtUtc: req.RequestedAt);
            seed.SubscriptionConstancias.Add(row);
            await seed.SaveChangesAsync();

            // Legal 1: Delivered acuse must NOT satisfy the 72h Constancia sweep.
            seed.SubscriptionConstanciaDeliveries.Add(SubscriptionConstanciaDelivery.Create(
                row.Id, storeId, SubscriptionConstanciaDelivery.ChannelEmail,
                SubscriptionConstanciaDelivery.OutcomeDelivered, now.AddHours(-1),
                SubscriptionConstanciaDelivery.MessageTypeAcuse));
            await seed.SaveChangesAsync();
        }

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        var constanciaRepo = new SubscriptionConstanciaRepository(ctx);

        List<SubscriptionConstancia> listed;
        using (tenant.RunAsPlatform(ConstanciaOverdueTracker.PlatformSweepReason))
        {
            listed = (await constanciaRepo.ListOverduePendingAsync(now, afterId: null, take: 100)).ToList();
        }

        Assert.Contains(listed, r => r.Id == row.Id);
    }

    private async Task EnsurePlanAsync()
    {
        await using var context = _fixture.CreateContext();
        if (await context.SubscriptionPlans.AnyAsync(p => p.Id == SubscriptionPlan.SeedIds.B0))
            return;
        context.SubscriptionPlans.Add(SubscriptionPlan.Create(
            SubscriptionPlan.SeedIds.B0,
            "B0",
            "Emprendedor",
            19999.00m,
            0m,
            1_500_001m,
            isSelfServe: true,
            DateTime.UtcNow));
        await context.SaveChangesAsync();
    }

    private sealed class FixedTimeProvider : TimeProvider
    {
        private readonly DateTimeOffset _utc;
        public FixedTimeProvider(DateTime utc) => _utc = new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc));
        public override DateTimeOffset GetUtcNow() => _utc;
    }
}
