using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Application.Billing.Receptor;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;

namespace ArggonStores.Tests.Domain.Billing;

/// <summary>
/// #1266 ops resolution (<c>task-1266-needsreceptor-out-of-window-ops</c>): the two audited
/// state-model transitions and the NotInvoiceable terminal rules.
/// </summary>
public class SubscriptionInvoiceHookOpsResolutionTests
{
    private static readonly Guid StoreId = Guid.Parse("974e0001-0000-4000-8000-000000000001");
    private static readonly Guid SubscriptionId = Guid.Parse("974e0002-0000-4000-8000-000000000002");
    private static readonly DateTime Now = new(2026, 11, 10, 15, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly InvoiceDate = new(2026, 11, 10);

    private static SubscriptionInvoiceHook Parked(string code = PlatformCbteFchWindow.ErrorOutsideCbteFchWindow)
    {
        var hook = SubscriptionInvoiceHook.CreatePending(StoreId, SubscriptionId, "pay-ops-1", 100m, Now);
        hook.MarkNeedsReceptor(code, Now);
        return hook;
    }

    [Fact]
    public void RequeueWithInvoiceDate_NeedsReceptorToPending_SetsOverrideAndClearsParkCode()
    {
        var hook = Parked();
        hook.RequeueWithInvoiceDate(InvoiceDate, Now.AddMinutes(1));

        Assert.Equal(SubscriptionInvoiceHookStatus.Pending, hook.Status);
        Assert.Equal(InvoiceDate, hook.InvoiceDateOverride);
        Assert.Null(hook.LastErrorCode);
        Assert.Equal(Now.AddMinutes(1), hook.ReceptorRequeuedAt);
        Assert.Equal(Now.AddMinutes(1), hook.UpdatedAt);
        // Pending + UpdatedAt<=now is claimable by the flag-gated worker.
        hook.MarkClaimed(Now.AddMinutes(2), TimeSpan.FromMinutes(5));
        Assert.Equal(Now.AddMinutes(7), hook.UpdatedAt);
    }

    [Fact]
    public void RequeueWithInvoiceDate_OnlyFromNeedsReceptor()
    {
        Assert.Throws<DomainValidationException>(() =>
            SubscriptionInvoiceHook.CreatePending(StoreId, SubscriptionId, "pay-ops-2", 100m, Now)
                .RequeueWithInvoiceDate(InvoiceDate, Now));

        var issued = Parked();
        issued.PromoteFromNeedsReceptor(Now);
        issued.MarkIssued(Guid.NewGuid(), Now);
        Assert.Throws<DomainValidationException>(() => issued.RequeueWithInvoiceDate(InvoiceDate, Now));

        var closed = Parked();
        closed.CloseAsNotInvoiceable(Now);
        Assert.Throws<DomainValidationException>(() => closed.RequeueWithInvoiceDate(InvoiceDate, Now));

        Assert.Throws<DomainValidationException>(() => Parked().RequeueWithInvoiceDate(default, Now));
    }

    [Fact]
    public void CloseAsNotInvoiceable_KeepsParkCode_AndIsTerminal()
    {
        var hook = Parked();
        hook.CloseAsNotInvoiceable(Now.AddMinutes(1));

        Assert.Equal(SubscriptionInvoiceHookStatus.NotInvoiceable, hook.Status);
        Assert.Equal(PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, hook.LastErrorCode);
        Assert.Equal(Now.AddMinutes(1), hook.UpdatedAt);
        Assert.Null(hook.InvoiceDateOverride);

        // Terminal: cannot be claimed, issued, failed, parked or promoted.
        Assert.Throws<DomainValidationException>(() => hook.MarkClaimed(Now.AddMinutes(2), TimeSpan.FromMinutes(5)));
        Assert.Throws<DomainValidationException>(() => hook.MarkIssued(Guid.NewGuid(), Now.AddMinutes(2)));
        Assert.Throws<DomainValidationException>(() => hook.MarkFailed("ARCA_REJECTED", Now.AddMinutes(2)));
        Assert.Throws<DomainValidationException>(() => hook.MarkNeedsReceptor("AGAIN", Now.AddMinutes(2)));
        Assert.Throws<DomainValidationException>(() => hook.PromoteFromNeedsReceptor(Now.AddMinutes(2)));
        Assert.Throws<DomainValidationException>(() => hook.FlagManualReview("AGAIN", Now.AddMinutes(2)));
        Assert.Throws<DomainValidationException>(() => hook.CloseAsNotInvoiceable(Now.AddMinutes(2)));
    }

    [Fact]
    public void CloseAsNotInvoiceable_OnlyFromNeedsReceptor()
    {
        Assert.Throws<DomainValidationException>(() =>
            SubscriptionInvoiceHook.CreatePending(StoreId, SubscriptionId, "pay-ops-3", 100m, Now)
                .CloseAsNotInvoiceable(Now));

        var failed = SubscriptionInvoiceHook.CreatePending(StoreId, SubscriptionId, "pay-ops-4", 100m, Now);
        failed.MarkFailed("ARCA_REJECTED", Now);
        Assert.Throws<DomainValidationException>(() => failed.CloseAsNotInvoiceable(Now));
    }

    [Fact]
    public void RequeueAndClose_DoNotTouchFiscalFields()
    {
        var hook = Parked();
        hook.RequeueWithInvoiceDate(InvoiceDate, Now.AddMinutes(1));
        Assert.Null(hook.FiscalDocumentId);
        hook.MarkNeedsReceptor(PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, Now.AddMinutes(2));
        hook.CloseAsNotInvoiceable(Now.AddMinutes(3));
        Assert.Null(hook.FiscalDocumentId);
        Assert.Equal(InvoiceDate, hook.InvoiceDateOverride);
    }
}
