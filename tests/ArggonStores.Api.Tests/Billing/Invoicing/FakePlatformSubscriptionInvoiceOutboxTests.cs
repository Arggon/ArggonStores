using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Tests.Billing.Sandbox;

namespace ArggonStores.Tests.Billing.Invoicing;

public class FakePlatformSubscriptionInvoiceOutboxTests
{
    [Fact]
    public async Task Claim_MarkIssued_AndUniqueAuthorizedPaymentId()
    {
        var outbox = new FakePlatformSubscriptionInvoiceOutbox();
        var hookId = Guid.NewGuid();
        var claim = new PlatformSubscriptionInvoiceHookClaim(
            hookId, Guid.NewGuid(), Guid.NewGuid(), "pay-1", 1999.00m, DateTime.UtcNow, DateTime.UtcNow.AddMinutes(5));
        outbox.Enqueue(claim);
        Assert.Throws<InvalidOperationException>(() => outbox.Enqueue(claim with { HookId = Guid.NewGuid() }));

        var batch = await outbox.ClaimPendingAsync(10);
        Assert.Single(batch);
        Assert.Empty(await outbox.ClaimPendingAsync(10)); // locked

        var fiscalId = Guid.NewGuid();
        await outbox.MarkIssuedAsync(hookId, fiscalId);
        var snap = outbox.Snapshot().Single();
        Assert.Equal("Issued", snap.Status);
        Assert.Equal(fiscalId, snap.FiscalDocumentId);
    }

    [Fact]
    public async Task MarkFailed_SetsErrorCode()
    {
        var outbox = new FakePlatformSubscriptionInvoiceOutbox();
        var hookId = Guid.NewGuid();
        outbox.Enqueue(new PlatformSubscriptionInvoiceHookClaim(
            hookId, Guid.NewGuid(), Guid.NewGuid(), "pay-2", 10.00m, DateTime.UtcNow, DateTime.UtcNow.AddMinutes(5)));
        await outbox.ClaimPendingAsync(1);
        await outbox.MarkFailedAsync(hookId, "RECEIVER_CUIT_MISSING");
        Assert.Equal("Failed", outbox.Snapshot().Single().Status);
        Assert.Equal("RECEIVER_CUIT_MISSING", outbox.Snapshot().Single().LastErrorCode);
    }

    [Fact]
    public async Task MarkIssued_FromFailed_AllowsReconcileAdoption()
    {
        var outbox = new FakePlatformSubscriptionInvoiceOutbox();
        var hookId = Guid.NewGuid();
        outbox.Enqueue(new PlatformSubscriptionInvoiceHookClaim(
            hookId, Guid.NewGuid(), Guid.NewGuid(), "pay-fake-issued-failed", 10m,
            new DateTime(2026, 11, 9, 12, 0, 0, DateTimeKind.Utc),
            new DateTime(2026, 11, 9, 12, 5, 0, DateTimeKind.Utc)));
        await outbox.ClaimPendingAsync(1);
        await outbox.MarkFailedAsync(hookId, "ARCA_UNKNOWN");
        var fiscalId = Guid.NewGuid();
        await outbox.MarkIssuedAsync(hookId, fiscalId);
        var snap = outbox.Snapshot().Single();
        Assert.Equal("Issued", snap.Status);
        Assert.Equal(fiscalId, snap.FiscalDocumentId);
        Assert.Null(snap.LastErrorCode);
    }



    [Fact]
    public async Task RenewLeaseAsync_MatchingLease_ReturnsHeldUntil_AndMismatchReturnsNull()
    {
        var outbox = new FakePlatformSubscriptionInvoiceOutbox();
        var hookId = Guid.NewGuid();
        var storeId = Guid.NewGuid();
        var held = new DateTime(2026, 11, 9, 12, 5, 0, DateTimeKind.Utc);
        outbox.Enqueue(new PlatformSubscriptionInvoiceHookClaim(
            hookId, storeId, Guid.NewGuid(), "pay-fake-renew", 10m,
            new DateTime(2026, 11, 9, 12, 0, 0, DateTimeKind.Utc),
            held));
        await outbox.ClaimPendingAsync(1);

        Assert.Equal(held, await outbox.RenewLeaseAsync(hookId, held));
        Assert.Equal(1, outbox.RenewCountFor(hookId));
        Assert.Null(await outbox.RenewLeaseAsync(hookId, held.AddSeconds(1)));
        Assert.Equal(1, outbox.RenewCountFor(hookId));
    }

    [Fact]
    public async Task MarkNeedsReceptorAsync_CasMiss_LeavesIssuedAndFailedUnchanged()
    {
        var outbox = new FakePlatformSubscriptionInvoiceOutbox();
        var storeId = Guid.NewGuid();
        var issuedId = Guid.NewGuid();
        var failedId = Guid.NewGuid();
        var pendingId = Guid.NewGuid();
        var held = new DateTime(2026, 11, 9, 12, 5, 0, DateTimeKind.Utc);
        outbox.Enqueue(new PlatformSubscriptionInvoiceHookClaim(
            issuedId, storeId, Guid.NewGuid(), "pay-fake-park-issued", 10m,
            new DateTime(2026, 11, 9, 12, 0, 0, DateTimeKind.Utc), held));
        outbox.Enqueue(new PlatformSubscriptionInvoiceHookClaim(
            failedId, storeId, Guid.NewGuid(), "pay-fake-park-failed", 10m,
            new DateTime(2026, 11, 9, 12, 0, 0, DateTimeKind.Utc), held));
        outbox.Enqueue(new PlatformSubscriptionInvoiceHookClaim(
            pendingId, storeId, Guid.NewGuid(), "pay-fake-park-ok", 10m,
            new DateTime(2026, 11, 9, 12, 0, 0, DateTimeKind.Utc), held));
        await outbox.ClaimPendingAsync(3);
        await outbox.MarkIssuedAsync(issuedId, Guid.NewGuid());
        await outbox.MarkFailedAsync(failedId, "GATEWAY_TIMEOUT");

        Assert.False(await outbox.MarkNeedsReceptorAsync(
            issuedId, storeId, "OUTSIDE_CBTEFCH_WINDOW", held));
        Assert.False(await outbox.MarkNeedsReceptorAsync(
            failedId, storeId, "OUTSIDE_CBTEFCH_WINDOW", held));
        Assert.True(await outbox.MarkNeedsReceptorAsync(
            pendingId, storeId, "OUTSIDE_CBTEFCH_WINDOW", held));
        Assert.False(await outbox.MarkNeedsReceptorAsync(
            pendingId, storeId, "OUTSIDE_CBTEFCH_WINDOW", held));

        var snap = outbox.Snapshot().ToDictionary(s => s.HookId);
        Assert.Equal("Issued", snap[issuedId].Status);
        Assert.Equal("Failed", snap[failedId].Status);
        Assert.Equal("GATEWAY_TIMEOUT", snap[failedId].LastErrorCode);
        Assert.Equal("NeedsReceptor", snap[pendingId].Status);
        Assert.Equal("OUTSIDE_CBTEFCH_WINDOW", snap[pendingId].LastErrorCode);
    }
}
