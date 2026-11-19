using ArggonStores.Application.Billing;
using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Billing.Invoicing;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArggonStores.Tests.Billing.Invoicing;

/// <summary>
/// #974 / 2b: <see cref="PlatformSubscriptionInvoiceOutbox"/> claim + lease semantics against
/// real PostgreSQL. Claim is <c>FOR UPDATE SKIP LOCKED</c> plus an <c>UpdatedAt</c> lease, so two
/// workers never take the same hook and a crashed worker's hook is reclaimed after expiry.
/// </summary>
public class PlatformSubscriptionInvoiceOutboxPostgreSqlTests
    : IClassFixture<PostgreSqlDatabaseFixture<PlatformSubscriptionInvoiceOutboxPostgreSqlTests>>,
        IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("974b0001-0000-4000-8000-000000000001");
    private static readonly Guid IssuerId = Guid.Parse("974b0002-0000-4000-8000-000000000002");
    private static readonly DateTime Now = new(2026, 11, 6, 12, 0, 0, DateTimeKind.Utc);

    private readonly PostgreSqlDatabaseFixture<PlatformSubscriptionInvoiceOutboxPostgreSqlTests> _fixture;

    public PlatformSubscriptionInvoiceOutboxPostgreSqlTests(
        PostgreSqlDatabaseFixture<PlatformSubscriptionInvoiceOutboxPostgreSqlTests> fixture) =>
        _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await SeedB0PlanAsync();
        await using var db = _fixture.CreateContext();
        var store = new Store(StoreId, "Outbox Store", "1 Outbox St", null, null, null, null, null, null, "outbox-974", Now);
        store.UpdateFiscalData("20111111112", "Outbox Store SA", IvaCondition.Monotributo, null, null);
        db.Stores.Add(store);
        db.StoreSubscriptions.Add(StoreSubscription.CreateTrial(StoreId, Now, SubscriptionPlan.SeedIds.B0));
        db.PlatformFiscalIssuers.Add(PlatformFiscalIssuer.Create(
            code: "outbox-issuer",
            cuit: "20111111112",
            legalName: "Outbox Issuer",
            ivaCondition: "Monotributo",
            defaultInvoiceLetter: "C",
            defaultCbteTipo: PlatformFacturaCMoney.FacturaCCbteTipo,
            defaultCreditNoteCbteTipo: PlatformFacturaCMoney.NotaCreditoCCbteTipo,
            manualPointOfSale: 1,
            automatedRecePointOfSale: 2,
            environment: "Homologacion",
            issuingMode: "ManualComprobantesEnLinea",
            utcNow: Now,
            isActive: true,
            id: IssuerId));
        await db.SaveChangesAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task ClaimPendingAsync_OutsidePlatformScope_FailsClosed()
    {
        await SeedHookAsync("pay-outbox-no-platform", 30.00m);
        await using var context = CreateTenantContext(out var tenant);
        var outbox = NewOutbox(context, new FakeTimeProvider(Now), tenant);

        using (tenant.RunAs(StoreId, "test-outbox-store-scope"))
        {
            // Raw cross-tenant claim SQL must never run inside a store scope (ADR-0008).
            await Assert.ThrowsAsync<InvalidOperationException>(() => outbox.ClaimPendingAsync(10));
        }
    }

    [Fact]
    public async Task ClaimPendingAsync_ConcurrentClaims_NeverTakeTheSameHook()
    {
        var hookA = await SeedHookAsync("pay-outbox-a", 1500.00m);
        var hookB = await SeedHookAsync("pay-outbox-b", 2500.00m);

        var clock = new FakeTimeProvider(Now);
        await using var contextA = CreateTenantContext(out var tenantA);
        await using var contextB = CreateTenantContext(out var tenantB);
        var outboxA = NewOutbox(contextA, clock, tenantA);
        var outboxB = NewOutbox(contextB, clock, tenantB);

        IReadOnlyList<PlatformSubscriptionInvoiceHookClaim> claimsA;
        IReadOnlyList<PlatformSubscriptionInvoiceHookClaim> claimsB;
        using (tenantA.RunAsPlatform("test-outbox-claim-a"))
        using (tenantB.RunAsPlatform("test-outbox-claim-b"))
        {
            var taskA = outboxA.ClaimPendingAsync(10);
            var taskB = outboxB.ClaimPendingAsync(10);
            await Task.WhenAll(taskA, taskB);
            claimsA = await taskA;
            claimsB = await taskB;
        }

        var claimed = claimsA.Concat(claimsB).Select(c => c.HookId).ToList();
        Assert.Equal(2, claimed.Count);
        Assert.Equal(2, claimed.Distinct().Count());
        Assert.Contains(hookA, claimed);
        Assert.Contains(hookB, claimed);
    }

    [Fact]
    public async Task ClaimPendingAsync_LeaseExpiry_ReclaimsOnlyAfterExpiry()
    {
        var hookId = await SeedHookAsync("pay-outbox-lease", 100.00m);
        var clock = new FakeTimeProvider(Now);
        await using var context = CreateTenantContext(out var tenant);
        // Claim maxCount=1 → sized lease max(60, 1*(2*30+30)+60)=150s.
        var outbox = NewOutbox(context, clock, tenant, leaseSeconds: 60);

        using (tenant.RunAsPlatform("test-outbox-lease-claim"))
        {
            var first = await outbox.ClaimPendingAsync(1);
            Assert.Equal(hookId, Assert.Single(first).HookId);

            // Lease still held: a second instance sees nothing.
            Assert.Empty(await outbox.ClaimPendingAsync(1));

            clock.Advance(TimeSpan.FromSeconds(151));

            var reclaimed = await outbox.ClaimPendingAsync(1);
            Assert.Equal(hookId, Assert.Single(reclaimed).HookId);
            Assert.Equal(100.00m, reclaimed[0].AmountArs);
        }
    }

    [Fact]
    public async Task ClaimPendingAsync_SkipsHookWithLiveInvoice_ButReclaimsAuthorizedForConvergence()
    {
        var parkedHookId = await SeedHookAsync("pay-outbox-parked", 500.00m);
        var convergenceHookId = await SeedHookAsync("pay-outbox-convergence", 700.00m);
        await SeedInvoiceAsync(parkedHookId, "pay-outbox-parked", 500.00m, authorize: false);
        await SeedInvoiceAsync(convergenceHookId, "pay-outbox-convergence", 700.00m, authorize: true);

        var clock = new FakeTimeProvider(Now);
        await using var context = CreateTenantContext(out var tenant);
        var outbox = NewOutbox(context, clock, tenant);

        using (tenant.RunAsPlatform("test-outbox-live-invoice"))
        {
            var claims = await outbox.ClaimPendingAsync(10);
            // PendingManual rows are owned by the manual admin path; an Authorized invoice is
            // re-claimable once so a crash before "hook Issued" converges without re-issuing.
            Assert.Equal(convergenceHookId, Assert.Single(claims).HookId);
        }
    }

    [Fact]
    public async Task MarkIssued_And_MarkFailed_AreTerminal_AndNotReclaimable()
    {
        var issuedHookId = await SeedHookAsync("pay-outbox-issued", 10.00m);
        var failedHookId = await SeedHookAsync("pay-outbox-failed", 20.00m);
        var clock = new FakeTimeProvider(Now);

        await using (var claimContext = CreateTenantContext(out var claimTenant))
        {
            var outbox = NewOutbox(claimContext, clock, claimTenant);
            using (claimTenant.RunAsPlatform("test-outbox-mark-claim"))
                Assert.Equal(2, (await outbox.ClaimPendingAsync(10)).Count);
        }

        await using var context = CreateTenantContext(out var tenant);
        var storeOutbox = NewOutbox(context, clock, tenant);
        using (tenant.RunAs(StoreId, "test-outbox-mark"))
        {
            await storeOutbox.MarkIssuedAsync(issuedHookId, Guid.NewGuid());
            await storeOutbox.MarkFailedAsync(failedHookId, "ARCA_REJECTED");

            // Idempotent: a duplicate outcome write from a lease-expired worker is a no-op.
            await storeOutbox.MarkFailedAsync(issuedHookId, "ARCA_REJECTED");
        }

        await using (var verifyContext = CreateTenantContext(out var verifyTenant))
        using (verifyTenant.RunAs(StoreId, "test-outbox-verify"))
        {
            var hooks = await verifyContext.SubscriptionInvoiceHooks
                .AsNoTracking()
                .ToDictionaryAsync(h => h.Id);
            Assert.Equal(SubscriptionInvoiceHookStatus.Issued, hooks[issuedHookId].Status);
            Assert.NotNull(hooks[issuedHookId].FiscalDocumentId);
            Assert.Equal(SubscriptionInvoiceHookStatus.Failed, hooks[failedHookId].Status);
            Assert.Equal("ARCA_REJECTED", hooks[failedHookId].LastErrorCode);
        }

        await using var reclaimContext = CreateTenantContext(out var reclaimTenant);
        var reclaimOutbox = NewOutbox(reclaimContext, clock, reclaimTenant);
        using (reclaimTenant.RunAsPlatform("test-outbox-terminal"))
            Assert.Empty(await reclaimOutbox.ClaimPendingAsync(10));
    }

    [Fact]
    public async Task ClaimPendingAsync_NullTenant_FailsClosed()
    {
        await SeedHookAsync("pay-outbox-null-tenant", 40.00m);
        await using var context = _fixture.CreateContext(); // no tenant
        var outbox = NewOutbox(context, new FakeTimeProvider(Now), tenant: null);

        await Assert.ThrowsAsync<InvalidOperationException>(() => outbox.ClaimPendingAsync(10));
    }

    [Fact]
    public async Task ClaimPendingAsync_BatchSizedLease_PreventsReclaimWhileInFlight()
    {
        // Configured lease is tiny (5s) but batch sizing for maxCount=10 with 30s gateway
        // yields 10*(60+30)+60 = 960s — reclaim must fail while that lease holds.
        var hookId = await SeedHookAsync("pay-outbox-batch-lease", 55.00m);
        var clock = new FakeTimeProvider(Now);
        await using var context = CreateTenantContext(out var tenant);
        var outbox = new PlatformSubscriptionInvoiceOutbox(
            context,
            Options.Create(new BillingOptions
            {
                PlatformInvoicingLeaseSeconds = 5,
                PlatformInvoicingGatewayTimeoutSeconds = 30,
            }),
            clock,
            tenant);

        using (tenant.RunAsPlatform("test-outbox-batch-lease"))
        {
            Assert.Equal(hookId, Assert.Single(await outbox.ClaimPendingAsync(10)).HookId);

            clock.Advance(TimeSpan.FromSeconds(10)); // past configured 5s, still inside sized lease
            Assert.Empty(await outbox.ClaimPendingAsync(10));
        }
    }

    [Fact]
    public async Task RenewLeaseAsync_WhileLeaseHeld_ReturnsTrueAndExtends()
    {
        var hookId = await SeedHookAsync("pay-outbox-renew", 66.00m);
        var clock = new FakeTimeProvider(Now);
        await using var context = CreateTenantContext(out var tenant);
        // Claim(1) sizes lease to max(60, 1*(2*30+30)+60)=150s; renew uses configured 60s.
        var outbox = NewOutbox(context, clock, tenant, leaseSeconds: 60);

        PlatformSubscriptionInvoiceHookClaim claim;
        using (tenant.RunAsPlatform("test-outbox-renew-claim"))
            claim = Assert.Single(await outbox.ClaimPendingAsync(1));
        Assert.Equal(hookId, claim.HookId);

        // Near end of the claim lease, renew must succeed and extend past the original expiry.
        clock.Advance(TimeSpan.FromSeconds(140));
        DateTime? renewed;
        using (tenant.RunAs(StoreId, "test-outbox-renew"))
            renewed = await outbox.RenewLeaseAsync(hookId, claim.LeaseUntilUtc);
        Assert.NotNull(renewed);
        Assert.True(renewed > claim.LeaseUntilUtc);

        clock.Advance(TimeSpan.FromSeconds(30)); // past pre-renew expiry; renew added 60s from renew instant
        using (tenant.RunAsPlatform("test-outbox-renew-reclaim"))
            Assert.Empty(await outbox.ClaimPendingAsync(10));
    }

    [Fact]
    public async Task RenewLeaseAsync_AfterSecondWorkerClaims_ReturnsFalseAndDoesNotExtend()
    {
        var hookId = await SeedHookAsync("pay-outbox-renew-steal", 67.00m);
        var clock = new FakeTimeProvider(Now);
        await using var contextA = CreateTenantContext(out var tenantA);
        await using var contextB = CreateTenantContext(out var tenantB);
        // Claim(1) sizes lease to 150s; renew uses configured 60s.
        var outboxA = NewOutbox(contextA, clock, tenantA, leaseSeconds: 60);
        var outboxB = NewOutbox(contextB, clock, tenantB, leaseSeconds: 60);

        PlatformSubscriptionInvoiceHookClaim claimA;
        using (tenantA.RunAsPlatform("test-outbox-steal-a-claim"))
            claimA = Assert.Single(await outboxA.ClaimPendingAsync(1));
        Assert.Equal(hookId, claimA.HookId);

        // Lease expires → worker B steals the Pending hook.
        clock.Advance(TimeSpan.FromSeconds(151));
        PlatformSubscriptionInvoiceHookClaim claimB;
        using (tenantB.RunAsPlatform("test-outbox-steal-b-claim"))
            claimB = Assert.Single(await outboxB.ClaimPendingAsync(1));
        Assert.Equal(hookId, claimB.HookId);
        Assert.NotEqual(claimA.LeaseUntilUtc, claimB.LeaseUntilUtc);

        DateTime leaseAfterB;
        await using (var peek = CreateTenantContext(out var peekTenant))
        using (peekTenant.RunAs(StoreId, "test-outbox-steal-peek"))
        {
            leaseAfterB = (await peek.SubscriptionInvoiceHooks.AsNoTracking()
                .SingleAsync(h => h.Id == hookId)).UpdatedAt;
        }
        Assert.Equal(claimB.LeaseUntilUtc, leaseAfterB);

        // Worker's A late renew must CAS-fail (0 rows) and must not extend B's lease.
        using (tenantA.RunAs(StoreId, "test-outbox-steal-a-renew"))
            Assert.Null(await outboxA.RenewLeaseAsync(hookId, claimA.LeaseUntilUtc));

        await using (var verify = CreateTenantContext(out var verifyTenant))
        using (verifyTenant.RunAs(StoreId, "test-outbox-steal-verify"))
        {
            var updatedAt = (await verify.SubscriptionInvoiceHooks.AsNoTracking()
                .SingleAsync(h => h.Id == hookId)).UpdatedAt;
            Assert.Equal(leaseAfterB, updatedAt);
        }

        // B still holds the lease.
        using (tenantB.RunAsPlatform("test-outbox-steal-b-held"))
            Assert.Empty(await outboxB.ClaimPendingAsync(10));
    }

    [Fact]
    public async Task RenewLeaseAsync_DoesNotShortenBatchSizedClaimLease()
    {
        // Configured renew lease is 60s; Claim(10) sizes the held lease to 960s.
        // A renew immediately after claim must keep the longer lease.
        var hookId = await SeedHookAsync("pay-outbox-renew-noshorten", 68.00m);
        var clock = new FakeTimeProvider(Now);
        await using var context = CreateTenantContext(out var tenant);
        var outbox = NewOutbox(context, clock, tenant, leaseSeconds: 60);

        PlatformSubscriptionInvoiceHookClaim claim;
        using (tenant.RunAsPlatform("test-outbox-noshorten-claim"))
            claim = Assert.Single(await outbox.ClaimPendingAsync(10));
        Assert.Equal(hookId, claim.HookId);
        var held = claim.LeaseUntilUtc;
        Assert.True(held - Now >= TimeSpan.FromSeconds(900));

        clock.Advance(TimeSpan.FromSeconds(10));
        DateTime? renewed;
        using (tenant.RunAs(StoreId, "test-outbox-noshorten-renew"))
            renewed = await outbox.RenewLeaseAsync(hookId, held);
        Assert.Equal(held, renewed);

        await using (var verify = CreateTenantContext(out var verifyTenant))
        using (verifyTenant.RunAs(StoreId, "test-outbox-noshorten-verify"))
        {
            var updatedAt = (await verify.SubscriptionInvoiceHooks.AsNoTracking()
                .SingleAsync(h => h.Id == hookId)).UpdatedAt;
            Assert.Equal(held, updatedAt);
        }
    }

    [Fact]
    public async Task MarkNeedsReceptorAsync_Race_LeavesIssuedFailedAndStolenUnchanged()
    {
        var issuedId = await SeedHookAsync("pay-outbox-park-issued", 10.00m);
        var failedId = await SeedHookAsync("pay-outbox-park-failed", 11.00m);
        var stolenId = await SeedHookAsync("pay-outbox-park-stolen", 12.00m);
        var parkedId = await SeedHookAsync("pay-outbox-park-ok", 13.00m);
        var clock = new FakeTimeProvider(Now);
        await using var context = CreateTenantContext(out var tenant);
        var outbox = NewOutbox(context, clock, tenant, leaseSeconds: 60);

        // Claim(1) sizes each lease to 150s so a 151s advance lets worker B steal.
        PlatformSubscriptionInvoiceHookClaim issuedClaim, failedClaim, stolenClaim, parkClaim;
        using (tenant.RunAsPlatform("test-outbox-park-claim"))
        {
            issuedClaim = Assert.Single(await outbox.ClaimPendingAsync(1));
            failedClaim = Assert.Single(await outbox.ClaimPendingAsync(1));
            stolenClaim = Assert.Single(await outbox.ClaimPendingAsync(1));
            parkClaim = Assert.Single(await outbox.ClaimPendingAsync(1));
        }
        Assert.Equal(issuedId, issuedClaim.HookId);
        Assert.Equal(failedId, failedClaim.HookId);
        Assert.Equal(stolenId, stolenClaim.HookId);
        Assert.Equal(parkedId, parkClaim.HookId);

        using (tenant.RunAs(StoreId, "test-outbox-park-prep"))
        {
            await outbox.MarkIssuedAsync(issuedId, Guid.NewGuid());
            await outbox.MarkFailedAsync(failedId, "GATEWAY_TIMEOUT");
        }

        // Expire only the stolen hook's lease so worker B can re-claim it; parked stays held.
        await using (var expire = CreateTenantContext(out var expireTenant))
        using (expireTenant.RunAs(StoreId, "test-outbox-park-expire"))
        {
            var expired = clock.GetUtcNow().UtcDateTime;
            var rows = await expire.SubscriptionInvoiceHooks
                .Where(h => h.Id == stolenId)
                .ExecuteUpdateAsync(s => s.SetProperty(h => h.UpdatedAt, expired));
            Assert.Equal(1, rows);
        }

        // Advance so worker B writes a distinct lease token (same clock would reuse 12:02:30).
        clock.Advance(TimeSpan.FromSeconds(1));
        PlatformSubscriptionInvoiceHookClaim stolenByB;
        await using var contextB = CreateTenantContext(out var tenantB);
        var outboxB = NewOutbox(contextB, clock, tenantB, leaseSeconds: 60);
        using (tenantB.RunAsPlatform("test-outbox-park-steal"))
            stolenByB = Assert.Single(await outboxB.ClaimPendingAsync(1));
        Assert.Equal(stolenId, stolenByB.HookId);
        Assert.NotEqual(stolenClaim.LeaseUntilUtc, stolenByB.LeaseUntilUtc);

        using (tenant.RunAs(StoreId, "test-outbox-park-race"))
        {
            Assert.False(await outbox.MarkNeedsReceptorAsync(
                issuedId, StoreId, "OUTSIDE_CBTEFCH_WINDOW", issuedClaim.LeaseUntilUtc));
            Assert.False(await outbox.MarkNeedsReceptorAsync(
                failedId, StoreId, "OUTSIDE_CBTEFCH_WINDOW", failedClaim.LeaseUntilUtc));
            Assert.False(await outbox.MarkNeedsReceptorAsync(
                stolenId, StoreId, "OUTSIDE_CBTEFCH_WINDOW", stolenClaim.LeaseUntilUtc));
            Assert.True(await outbox.MarkNeedsReceptorAsync(
                parkedId, StoreId, "OUTSIDE_CBTEFCH_WINDOW", parkClaim.LeaseUntilUtc));
            // Second park of an already-NeedsReceptor row is a no-op.
            Assert.False(await outbox.MarkNeedsReceptorAsync(
                parkedId, StoreId, "OUTSIDE_CBTEFCH_WINDOW", parkClaim.LeaseUntilUtc));
        }

        await using (var verify = CreateTenantContext(out var verifyTenant))
        using (verifyTenant.RunAs(StoreId, "test-outbox-park-verify"))
        {
            var rows = await verify.SubscriptionInvoiceHooks.AsNoTracking()
                .Where(h => new[] { issuedId, failedId, stolenId, parkedId }.Contains(h.Id))
                .ToDictionaryAsync(h => h.Id);
            Assert.Equal(SubscriptionInvoiceHookStatus.Issued, rows[issuedId].Status);
            Assert.Equal(SubscriptionInvoiceHookStatus.Failed, rows[failedId].Status);
            Assert.Equal("GATEWAY_TIMEOUT", rows[failedId].LastErrorCode);
            Assert.Equal(SubscriptionInvoiceHookStatus.Pending, rows[stolenId].Status);
            Assert.Equal(stolenByB.LeaseUntilUtc, rows[stolenId].UpdatedAt);
            Assert.Equal(SubscriptionInvoiceHookStatus.NeedsReceptor, rows[parkedId].Status);
            Assert.Equal("OUTSIDE_CBTEFCH_WINDOW", rows[parkedId].LastErrorCode);
        }
    }

    [Fact]
    public async Task MarkNeedsReceptorAsync_AfterRenew_StaleLeaseDoesNotPark()
    {
        var hookId = await SeedHookAsync("pay-outbox-park-stale-lease", 14.00m);
        var clock = new FakeTimeProvider(Now);
        await using var context = CreateTenantContext(out var tenant);
        var outbox = NewOutbox(context, clock, tenant, leaseSeconds: 60);

        PlatformSubscriptionInvoiceHookClaim claim;
        using (tenant.RunAsPlatform("test-outbox-park-stale-claim"))
            claim = Assert.Single(await outbox.ClaimPendingAsync(1));

        // Claim(1) lease is 150s; near expiry a 60s renew extends past the original token.
        clock.Advance(TimeSpan.FromSeconds(140));
        DateTime? renewed;
        using (tenant.RunAs(StoreId, "test-outbox-park-stale-renew"))
            renewed = await outbox.RenewLeaseAsync(hookId, claim.LeaseUntilUtc);
        Assert.NotNull(renewed);
        Assert.True(renewed > claim.LeaseUntilUtc);

        using (tenant.RunAs(StoreId, "test-outbox-park-stale-park"))
        {
            Assert.False(await outbox.MarkNeedsReceptorAsync(
                hookId, StoreId, "OUTSIDE_CBTEFCH_WINDOW", claim.LeaseUntilUtc));
            Assert.True(await outbox.MarkNeedsReceptorAsync(
                hookId, StoreId, "OUTSIDE_CBTEFCH_WINDOW", renewed.Value));
        }

        await using (var verify = CreateTenantContext(out var verifyTenant))
        using (verifyTenant.RunAs(StoreId, "test-outbox-park-stale-verify"))
        {
            var hook = await verify.SubscriptionInvoiceHooks.AsNoTracking()
                .SingleAsync(h => h.Id == hookId);
            Assert.Equal(SubscriptionInvoiceHookStatus.NeedsReceptor, hook.Status);
            Assert.Equal("OUTSIDE_CBTEFCH_WINDOW", hook.LastErrorCode);
        }
    }

    [Fact]
    public async Task MarkIssued_FromFailed_PersistsReconcileAdoption()
    {
        var hookId = await SeedHookAsync("pay-outbox-failed-issued", 77.00m);
        var clock = new FakeTimeProvider(Now);
        await using var context = CreateTenantContext(out var tenant);
        var outbox = NewOutbox(context, clock, tenant);
        var fiscalId = Guid.NewGuid();

        using (tenant.RunAs(StoreId, "test-outbox-failed-issued"))
        {
            var hook = await context.SubscriptionInvoiceHooks.SingleAsync(h => h.Id == hookId);
            hook.MarkFailed("ARCA_UNKNOWN", Now);
            await context.SaveChangesAsync();
            await outbox.MarkIssuedAsync(hookId, fiscalId);
        }

        await using (var verify = CreateTenantContext(out var vt))
        using (vt.RunAs(StoreId, "test-verify-failed-issued"))
        {
            var hook = await verify.SubscriptionInvoiceHooks.AsNoTracking().SingleAsync(h => h.Id == hookId);
            Assert.Equal(SubscriptionInvoiceHookStatus.Issued, hook.Status);
            Assert.Equal(fiscalId, hook.FiscalDocumentId);
            Assert.Null(hook.LastErrorCode);
        }
    }


    [Fact]
    public async Task ClaimPendingAsync_DoesNotClaimNeedsReceptorHooks()
    {
        var pendingId = await SeedHookAsync("pay-outbox-pending", 30.00m);
        var needsId = await SeedHookAsync("pay-outbox-needs-receptor", 40.00m);
        await using (var db = _fixture.CreateContext())
        {
            var hook = await db.SubscriptionInvoiceHooks.SingleAsync(h => h.Id == needsId);
            hook.MarkNeedsReceptor("RECEIVER_CUIT_MISSING", Now);
            await db.SaveChangesAsync();
        }

        await using var context = CreateTenantContext(out var tenant);
        var outbox = NewOutbox(context, new FakeTimeProvider(Now), tenant);
        using (tenant.RunAsPlatform("test-outbox-skips-needs-receptor"))
        {
            var claimed = (await outbox.ClaimPendingAsync(10)).Select(c => c.HookId).ToList();
            Assert.Contains(pendingId, claimed);
            Assert.DoesNotContain(needsId, claimed);
        }
    }

    [Fact]
    public async Task ClaimPendingAsync_DoesNotClaimNotInvoiceableHooks()
    {
        // #1266 ops resolution: a closed (NotInvoiceable) hook is terminal and never claimable.
        var pendingId = await SeedHookAsync("pay-outbox-pending-closed-pair", 30.00m);
        var closedId = await SeedHookAsync("pay-outbox-closed", 40.00m);
        await using (var db = _fixture.CreateContext())
        {
            var hook = await db.SubscriptionInvoiceHooks.SingleAsync(h => h.Id == closedId);
            hook.MarkNeedsReceptor("OUTSIDE_CBTEFCH_WINDOW", Now);
            hook.CloseAsNotInvoiceable(Now);
            await db.SaveChangesAsync();
        }

        await using var context = CreateTenantContext(out var tenant);
        var outbox = NewOutbox(context, new FakeTimeProvider(Now), tenant);
        using (tenant.RunAsPlatform("test-outbox-skips-not-invoiceable"))
        {
            var claimed = (await outbox.ClaimPendingAsync(10)).Select(c => c.HookId).ToList();
            Assert.Contains(pendingId, claimed);
            Assert.DoesNotContain(closedId, claimed);
        }
    }

    [Fact]
    public async Task ClaimPendingAsync_CarriesAuditedInvoiceDateOverride()
    {
        // #1266 ops re-date: the claim exposes the override so the worker/processor use it as the
        // CbteFch basis instead of the (out-of-window) CreatedAt-derived ART date.
        var overrideDate = new DateOnly(2026, 11, 6);
        var hookId = await SeedHookAsync("pay-outbox-redated", 40.00m);
        await using (var db = _fixture.CreateContext())
        {
            var hook = await db.SubscriptionInvoiceHooks.SingleAsync(h => h.Id == hookId);
            hook.MarkNeedsReceptor("OUTSIDE_CBTEFCH_WINDOW", Now);
            hook.RequeueWithInvoiceDate(overrideDate, Now);
            await db.SaveChangesAsync();
        }

        await using var context = CreateTenantContext(out var tenant);
        var outbox = NewOutbox(context, new FakeTimeProvider(Now), tenant);
        using (tenant.RunAsPlatform("test-outbox-claim-override"))
        {
            var claim = Assert.Single(await outbox.ClaimPendingAsync(10));
            Assert.Equal(hookId, claim.HookId);
            Assert.Equal(overrideDate, claim.InvoiceDateOverride);
        }
    }

    private async Task SeedB0PlanAsync()
    {
        await using var db = _fixture.CreateContext();
        if (await db.SubscriptionPlans.AnyAsync(p => p.Id == SubscriptionPlan.SeedIds.B0))
            return;
        db.SubscriptionPlans.Add(SubscriptionPlan.Create(
            SubscriptionPlan.SeedIds.B0,
            "B0",
            "Emprendedor",
            19999.00m,
            0m,
            1_500_001m,
            isSelfServe: true,
            DateTime.UtcNow));
        await db.SaveChangesAsync();
    }

    private async Task<Guid> SeedHookAsync(string authorizedPaymentId, decimal amountArs)
    {
        await using var db = _fixture.CreateContext();
        var subscription = await db.StoreSubscriptions.SingleAsync(s => s.StoreId == StoreId);
        var hook = SubscriptionInvoiceHook.CreatePending(
            StoreId, subscription.Id, authorizedPaymentId, amountArs, Now);
        db.SubscriptionInvoiceHooks.Add(hook);
        await db.SaveChangesAsync();
        return hook.Id;
    }

    private async Task SeedInvoiceAsync(Guid hookId, string authorizedPaymentId, decimal amountArs, bool authorize)
    {
        await using var db = _fixture.CreateContext();
        var subscription = await db.StoreSubscriptions.SingleAsync(s => s.StoreId == StoreId);
        var charge = SubscriptionCharge.CreateApproved(
            StoreId, subscription.Id, SubscriptionPlan.SeedIds.B0, amountArs, authorizedPaymentId, Now);
        db.SubscriptionCharges.Add(charge);
        var fiscalYearEnd = new DateOnly(Now.Year, 12, 31);
        var invoice = PlatformSubscriptionInvoice.CreatePending(
            StoreId,
            subscription.Id,
            charge.Id,
            hookId,
            authorizedPaymentId,
            IssuerId,
            "Homologacion",
            "80",
            "20111111112",
            "Outbox Store SA",
            "Monotributo",
            amountArs,
            "ManualComprobantesEnLinea",
            fiscalYearEnd,
            FiscalArchiveGuards.ComputeRetainUntil(fiscalYearEnd, 10),
            Now);
        db.PlatformSubscriptionInvoices.Add(invoice);
        await db.SaveChangesAsync();
        if (!authorize)
            return;

        invoice.AssignNumber(PlatformFacturaCMoney.FacturaCCbteTipo, 1, 1000, Now);
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            SELECT public.platform_subscription_invoice_mark_authorized(
                {invoice.Id}, {"12345678901234"}, {new DateOnly(2026, 11, 16)}, {new DateOnly(2026, 11, 6)},
                {(string?)null}, {(string?)null}, {(string?)null}, {(string?)null}, {(string?)null},
                {"A"}, {(string?)null})
            """);
    }

    private ArggonStores.Infrastructure.Data.PosDbContext CreateTenantContext(out TenantContext tenant)
    {
        tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        return _fixture.CreateContext(tenant);
    }

    private static PlatformSubscriptionInvoiceOutbox NewOutbox(
        ArggonStores.Infrastructure.Data.PosDbContext context,
        TimeProvider clock,
        ITenantContext? tenant = null,
        int leaseSeconds = 300) =>
        new(
            context,
            Options.Create(new BillingOptions { PlatformInvoicingLeaseSeconds = leaseSeconds }),
            clock,
            tenant);
}
