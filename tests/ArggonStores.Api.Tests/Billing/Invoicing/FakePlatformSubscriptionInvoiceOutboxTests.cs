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
    public async Task RequeueFailedAsync_TerminalCode_ReturnsToPending()
    {
        var outbox = new FakePlatformSubscriptionInvoiceOutbox();
        var hookId = Guid.NewGuid();
        outbox.Enqueue(new PlatformSubscriptionInvoiceHookClaim(
            hookId, Guid.NewGuid(), Guid.NewGuid(), "pay-fake-requeue", 20m,
            new DateTime(2026, 11, 9, 12, 0, 0, DateTimeKind.Utc),
            new DateTime(2026, 11, 9, 12, 5, 0, DateTimeKind.Utc)));
        await outbox.ClaimPendingAsync(1);
        await outbox.MarkFailedAsync(hookId, "RECEIVER_CUIT_MISSING");
        Assert.True(await outbox.RequeueFailedAsync(hookId));
        Assert.Equal("Pending", outbox.Snapshot().Single().Status);
        Assert.Null(outbox.Snapshot().Single().LastErrorCode);
        // Non-terminal stay Failed
        await outbox.ClaimPendingAsync(1);
        await outbox.MarkFailedAsync(hookId, "ARCA_REJECTED");
        Assert.False(await outbox.RequeueFailedAsync(hookId));
        Assert.Equal("Failed", outbox.Snapshot().Single().Status);
    }
}
