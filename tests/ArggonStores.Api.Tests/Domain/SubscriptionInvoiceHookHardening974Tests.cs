using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Tests.Domain;

/// <summary>#974 outbox hardening: Failed→Issued, lease renew, terminal fail-closed requeue.</summary>
public class SubscriptionInvoiceHookHardening974Tests
{
    private static readonly Guid StoreId = Guid.Parse("974e0001-0000-4000-8000-000000000001");
    private static readonly Guid SubId = Guid.Parse("974e0002-0000-4000-8000-000000000002");
    private static readonly DateTime Now = new(2026, 11, 9, 15, 0, 0, DateTimeKind.Utc);

    private static SubscriptionInvoiceHook Pending() =>
        SubscriptionInvoiceHook.CreatePending(StoreId, SubId, "pay-974e-1", 1000m, Now);

    [Fact]
    public void MarkIssued_FromFailed_AllowsReconcileAdoption()
    {
        var hook = Pending();
        hook.MarkFailed("ARCA_UNKNOWN", Now);
        var fiscalId = Guid.NewGuid();

        hook.MarkIssued(fiscalId, Now.AddMinutes(5));

        Assert.Equal(SubscriptionInvoiceHookStatus.Issued, hook.Status);
        Assert.Equal(fiscalId, hook.FiscalDocumentId);
        Assert.Null(hook.LastErrorCode);
    }

    [Fact]
    public void MarkIssued_FromIssued_Throws()
    {
        var hook = Pending();
        hook.MarkIssued(Guid.NewGuid(), Now);
        Assert.Throws<DomainValidationException>(() => hook.MarkIssued(Guid.NewGuid(), Now));
    }

    [Fact]
    public void RenewLease_ExtendsUpdatedAt_WhilePending()
    {
        var hook = Pending();
        hook.MarkClaimed(Now, TimeSpan.FromMinutes(5));
        var before = hook.UpdatedAt;

        hook.RenewLease(Now.AddMinutes(1), TimeSpan.FromMinutes(10));

        Assert.True(hook.UpdatedAt > before);
        Assert.Equal(Now.AddMinutes(1) + TimeSpan.FromMinutes(10), hook.UpdatedAt);
    }

    [Fact]
    public void RequeueFromFailed_TerminalCodes_Only()
    {
        foreach (var code in new[] { "ISSUER_NOT_CONFIGURED", "RECEIVER_CUIT_MISSING", "CHARGE_NOT_FOUND" })
        {
            var hook = Pending();
            hook.MarkFailed(code, Now);
            hook.RequeueFromFailed(Now.AddHours(1));
            Assert.Equal(SubscriptionInvoiceHookStatus.Pending, hook.Status);
            Assert.Null(hook.LastErrorCode);
        }

        var rejected = Pending();
        rejected.MarkFailed("ARCA_REJECTED", Now);
        Assert.Throws<DomainValidationException>(() => rejected.RequeueFromFailed(Now));
    }

    [Theory]
    [InlineData("ISSUER_NOT_CONFIGURED", true)]
    [InlineData("RECEIVER_CUIT_MISSING", true)]
    [InlineData("CHARGE_NOT_FOUND", true)]
    [InlineData("ARCA_REJECTED", false)]
    [InlineData("ARCA_UNKNOWN", false)]
    [InlineData("OUTSIDE_CBTEFCH_WINDOW", false)]
    public void IsTerminalFailClosedCode_Allowlist(string code, bool expected) =>
        Assert.Equal(expected, SubscriptionInvoiceHook.IsTerminalFailClosedCode(code));
}
