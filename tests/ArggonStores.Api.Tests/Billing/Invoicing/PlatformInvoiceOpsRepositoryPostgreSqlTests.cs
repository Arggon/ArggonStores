using ArggonStores.Application.Billing.Invoicing;
using ArggonStores.Application.Billing.Invoicing.Ops;
using ArggonStores.Application.Billing.Receptor;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Billing.Invoicing;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Tests.Billing.Invoicing;

/// <summary>
/// #1266 ops resolution: <see cref="PlatformInvoiceOpsRepository"/> compare-and-swap semantics
/// against real PostgreSQL — stale park code and concurrently transitioned hooks must return
/// <c>false</c> (the service then reports <c>LOST_COMPARE_AND_SWAP</c>) and leave the row untouched.
/// </summary>
public class PlatformInvoiceOpsRepositoryPostgreSqlTests
    : IClassFixture<PostgreSqlDatabaseFixture<PlatformInvoiceOpsRepositoryPostgreSqlTests>>,
        IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("a1266101-0000-4000-8000-000000000001");
    private static readonly DateTime Now = new(2026, 11, 10, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly InvoiceDate = new(2026, 11, 10);

    private readonly PostgreSqlDatabaseFixture<PlatformInvoiceOpsRepositoryPostgreSqlTests> _fixture;

    public PlatformInvoiceOpsRepositoryPostgreSqlTests(
        PostgreSqlDatabaseFixture<PlatformInvoiceOpsRepositoryPostgreSqlTests> fixture) => _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await using var db = _fixture.CreateContext();
        if (!await db.SubscriptionPlans.AnyAsync(p => p.Id == SubscriptionPlan.SeedIds.B0))
        {
            db.SubscriptionPlans.Add(SubscriptionPlan.Create(
                SubscriptionPlan.SeedIds.B0,
                "B0",
                "Emprendedor",
                19999.00m,
                0m,
                1_500_001m,
                isSelfServe: true,
                Now));
        }

        if (!await db.Stores.AnyAsync(s => s.Id == StoreId))
        {
            db.Stores.Add(new Store(
                StoreId, "Ops Repo Store", "1 Repo St", null, null, null, null, null, null, "ops-repo-1266", Now));
            db.StoreSubscriptions.Add(StoreSubscription.CreateTrial(StoreId, Now, SubscriptionPlan.SeedIds.B0));
        }

        await db.SaveChangesAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Reads_FailClosed_WithoutPlatformScope()
    {
        var hookId = await SeedParkedHookAsync("pay-ops-repo-scope");
        await using var context = _fixture.CreateContext();
        var repository = NewRepository(context, out _);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => repository.ListParkedNeedsReceptorAsync(10));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => repository.GetParkedSummaryAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => repository.FindHookStateAsync(hookId));
    }

    [Fact]
    public async Task TryClose_AfterHookTransitioned_ReturnsFalse_AndLeavesRowUntouched()
    {
        var hookId = await SeedParkedHookAsync("pay-ops-repo-close-race");
        await TransitionToPendingAsync(hookId);

        await using var context = _fixture.CreateContext();
        var repository = NewRepository(context, out _);
        var updated = await repository.TryCloseAsNotInvoiceableAsync(
            hookId, StoreId, PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, Now);

        Assert.False(updated); // lost CAS: the hook is Pending, not NeedsReceptor any more
        await using var verify = _fixture.CreateContext();
        var hook = await verify.SubscriptionInvoiceHooks.AsNoTracking().SingleAsync(h => h.Id == hookId);
        Assert.Equal(SubscriptionInvoiceHookStatus.Pending, hook.Status);
        Assert.Null(hook.InvoiceDateOverride);
    }

    [Fact]
    public async Task TryRequeue_WithStaleParkCode_ReturnsFalse_AndLeavesRowUntouched()
    {
        var hookId = await SeedParkedHookAsync("pay-ops-repo-stale-code");

        await using var context = _fixture.CreateContext();
        var repository = NewRepository(context, out _);
        // The row is parked OUTSIDE_CBTEFCH_WINDOW; a stale/re-read mismatch must not resolve it.
        var updated = await repository.TryRequeueWithInvoiceDateAsync(
            hookId,
            StoreId,
            PlatformSubscriptionInvoiceProcessor.ErrorReceiverCuitMissing,
            InvoiceDate,
            Now);

        Assert.False(updated);
        await using var verify = _fixture.CreateContext();
        var hook = await verify.SubscriptionInvoiceHooks.AsNoTracking().SingleAsync(h => h.Id == hookId);
        Assert.Equal(SubscriptionInvoiceHookStatus.NeedsReceptor, hook.Status);
        Assert.Equal(PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, hook.LastErrorCode);
        Assert.Null(hook.InvoiceDateOverride);
    }

    [Fact]
    public async Task TryRequeue_AfterHookTransitioned_ReturnsFalse_AndWritesNoOverride()
    {
        var hookId = await SeedParkedHookAsync("pay-ops-repo-requeue-race");
        await TransitionToPendingAsync(hookId);

        await using var context = _fixture.CreateContext();
        var repository = NewRepository(context, out _);
        var updated = await repository.TryRequeueWithInvoiceDateAsync(
            hookId,
            StoreId,
            PlatformCbteFchWindow.ErrorOutsideCbteFchWindow,
            InvoiceDate,
            Now);

        Assert.False(updated);
        await using var verify = _fixture.CreateContext();
        var hook = await verify.SubscriptionInvoiceHooks.AsNoTracking().SingleAsync(h => h.Id == hookId);
        Assert.Equal(SubscriptionInvoiceHookStatus.Pending, hook.Status);
        Assert.Null(hook.InvoiceDateOverride);
    }

    [Fact]
    public async Task TryRequeue_ValidCompareAndSwap_ReturnsTrue_AndSetsOverride()
    {
        var hookId = await SeedParkedHookAsync("pay-ops-repo-happy");

        await using var context = _fixture.CreateContext();
        var repository = NewRepository(context, out _);
        var updated = await repository.TryRequeueWithInvoiceDateAsync(
            hookId,
            StoreId,
            PlatformCbteFchWindow.ErrorOutsideCbteFchWindow,
            InvoiceDate,
            Now);

        Assert.True(updated);
        await using var verify = _fixture.CreateContext();
        var hook = await verify.SubscriptionInvoiceHooks.AsNoTracking().SingleAsync(h => h.Id == hookId);
        Assert.Equal(SubscriptionInvoiceHookStatus.Pending, hook.Status);
        Assert.Equal(InvoiceDate, hook.InvoiceDateOverride);
        Assert.Null(hook.LastErrorCode);
    }

    private async Task<Guid> SeedParkedHookAsync(string authorizedPaymentId)
    {
        await using var db = _fixture.CreateContext();
        var subscription = await db.StoreSubscriptions.SingleAsync(s => s.StoreId == StoreId);
        var hook = SubscriptionInvoiceHook.CreatePending(StoreId, subscription.Id, authorizedPaymentId, 500.00m, Now);
        hook.MarkNeedsReceptor(PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, Now);
        db.SubscriptionInvoiceHooks.Add(hook);
        await db.SaveChangesAsync();
        return hook.Id;
    }

    private async Task TransitionToPendingAsync(Guid hookId)
    {
        await using var db = _fixture.CreateContext();
        var hook = await db.SubscriptionInvoiceHooks.SingleAsync(h => h.Id == hookId);
        hook.PromoteFromNeedsReceptor(Now);
        await db.SaveChangesAsync();
    }

    private static PlatformInvoiceOpsRepository NewRepository(
        ArggonStores.Infrastructure.Data.PosDbContext context,
        out TenantContext tenant)
    {
        tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        return new PlatformInvoiceOpsRepository(context, tenant);
    }
}
