using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Application.Billing.Receptor;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Tests.Domain.Billing;

/// <summary>#1266 Architect (c): NeedsReceptor transitions. Failed→NeedsReceptor is not a runtime path.</summary>
public class SubscriptionInvoiceHookNeedsReceptorTests
{
    private static readonly Guid StoreId = Guid.Parse("974d0001-0000-4000-8000-000000000001");
    private static readonly Guid SubscriptionId = Guid.Parse("974d0002-0000-4000-8000-000000000002");
    private static readonly DateTime Now = new(2026, 11, 10, 15, 0, 0, DateTimeKind.Utc);

    private static SubscriptionInvoiceHook Pending() =>
        SubscriptionInvoiceHook.CreatePending(StoreId, SubscriptionId, "pay-nr-1", 100m, Now);

    [Fact]
    public void Pending_MarkNeedsReceptor_IsNotClaimable_AndFailedStaysTerminal()
    {
        var hook = Pending();
        hook.MarkNeedsReceptor(PlatformSubscriptionInvoiceProcessor.ErrorReceiverCuitMissing, Now);
        Assert.Equal(SubscriptionInvoiceHookStatus.NeedsReceptor, hook.Status);
        Assert.Equal(PlatformSubscriptionInvoiceProcessor.ErrorReceiverCuitMissing, hook.LastErrorCode);

        Assert.Throws<DomainValidationException>(() => hook.MarkClaimed(Now, TimeSpan.FromMinutes(5)));
        Assert.Throws<DomainValidationException>(() => hook.MarkIssued(Guid.NewGuid(), Now));
        Assert.Throws<DomainValidationException>(() => hook.MarkFailed("ARCA_REJECTED", Now));
        Assert.Throws<DomainValidationException>(() => hook.MarkNeedsReceptor("AGAIN", Now.AddSeconds(1)));
    }

    [Fact]
    public void PromoteFromNeedsReceptor_GoesPending_AndIsRepeatableOnlyFromNeedsReceptor()
    {
        var hook = Pending();
        hook.MarkNeedsReceptor(PlatformSubscriptionInvoiceProcessor.ErrorReceiverCuitMissing, Now);
        hook.PromoteFromNeedsReceptor(Now.AddMinutes(1));
        Assert.Equal(SubscriptionInvoiceHookStatus.Pending, hook.Status);
        Assert.Null(hook.LastErrorCode);
        Assert.NotNull(hook.ReceptorRequeuedAt);
        Assert.Equal(Now.AddMinutes(1), hook.UpdatedAt);

        Assert.Throws<DomainValidationException>(() => hook.PromoteFromNeedsReceptor(Now.AddMinutes(2)));
        hook.MarkFailed("ARCA_REJECTED", Now.AddMinutes(3));
        Assert.Throws<DomainValidationException>(() => hook.PromoteFromNeedsReceptor(Now.AddMinutes(4)));
        Assert.Equal(SubscriptionInvoiceHookStatus.Failed, hook.Status);
    }

    [Fact]
    public void FlagManualReview_StaysNeedsReceptor()
    {
        var hook = Pending();
        hook.MarkNeedsReceptor(PlatformSubscriptionInvoiceProcessor.ErrorReceiverCuitMissing, Now);
        hook.FlagManualReview(PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, Now.AddMinutes(1));
        Assert.Equal(SubscriptionInvoiceHookStatus.NeedsReceptor, hook.Status);
        Assert.Equal(PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, hook.LastErrorCode);
        Assert.NotNull(hook.ReceptorRequeuedAt);
    }

    [Fact]
    public void Failed_CannotEnterNeedsReceptor_AndIssuedIsTerminal()
    {
        var failed = Pending();
        failed.MarkFailed("ARCA_REJECTED", Now);
        Assert.Throws<DomainValidationException>(() =>
            failed.MarkNeedsReceptor(PlatformSubscriptionInvoiceProcessor.ErrorReceiverCuitMissing, Now.AddSeconds(1)));

        var issued = SubscriptionInvoiceHook.CreatePending(StoreId, SubscriptionId, "pay-nr-2", 100m, Now);
        issued.MarkIssued(Guid.NewGuid(), Now);
        Assert.Throws<DomainValidationException>(() =>
            issued.MarkNeedsReceptor(PlatformSubscriptionInvoiceProcessor.ErrorReceiverCuitMissing, Now.AddSeconds(1)));
        Assert.Throws<DomainValidationException>(() => issued.PromoteFromNeedsReceptor(Now.AddSeconds(1)));
    }

    [Fact]
    public void ReceptorMissing_IsNotAFailedTerminalCodeOnThisPath()
    {
        // Product path never Marks Failed for missing receptor data (NeedsReceptor instead).
        // Legacy Failed+RECEIVER_CUIT_MISSING rows move only via the #1259 one-shot migration.
        var hook = Pending();
        hook.MarkNeedsReceptor(PlatformSubscriptionInvoiceProcessor.ErrorReceiverCuitMissing, Now);
        Assert.NotEqual(SubscriptionInvoiceHookStatus.Failed, hook.Status);
        Assert.Equal(3, (int)SubscriptionInvoiceHookStatus.NeedsReceptor);
        Assert.Equal(2, (int)SubscriptionInvoiceHookStatus.Failed);
    }
}
