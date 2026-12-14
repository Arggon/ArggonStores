using ArggonStores.Application.Billing.Receptor;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Infrastructure.Billing.Receptor;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Tests.Billing.Receptor;

[CollectionDefinition(nameof(ReceptorProfileRepositoryPostgreSqlTests), DisableParallelization = true)]
public sealed class ReceptorProfileRepositoryPostgreSqlTestsCollection;

[Collection(nameof(ReceptorProfileRepositoryPostgreSqlTests))]
public class ReceptorProfileRepositoryPostgreSqlTests
    : IClassFixture<PostgreSqlDatabaseFixture<ReceptorProfileRepositoryPostgreSqlTests>>, IAsyncLifetime
{
    private static readonly Guid StoreId = Guid.Parse("974c0001-0000-4000-8000-000000000001");
    private static readonly DateTime Now = new(2026, 11, 6, 12, 0, 0, DateTimeKind.Utc);

    private readonly PostgreSqlDatabaseFixture<ReceptorProfileRepositoryPostgreSqlTests> _fixture;

    public ReceptorProfileRepositoryPostgreSqlTests(
        PostgreSqlDatabaseFixture<ReceptorProfileRepositoryPostgreSqlTests> fixture) =>
        _fixture = fixture;

    public async Task InitializeAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await using var db = _fixture.CreateContext();
        if (!await db.SubscriptionPlans.AnyAsync(p => p.Id == SubscriptionPlan.SeedIds.B0))
        {
            db.SubscriptionPlans.Add(SubscriptionPlan.Create(
                SubscriptionPlan.SeedIds.B0, "B0", "Emprendedor", 19999.00m, 0m, 1_500_001m, isSelfServe: true, Now));
        }
        db.Stores.Add(new Store(StoreId, "CAS Store", "1 CAS St", null, null, null, null, null, null, "cas-974", Now));
        db.StoreSubscriptions.Add(StoreSubscription.CreateTrial(StoreId, Now, SubscriptionPlan.SeedIds.B0));
        await db.SaveChangesAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task TryPromote_WrongStoreId_MatchesNothing_ThenCorrectStorePromotes()
    {
        var hookId = await SeedNeedsReceptorAsync("pay-cas-wrong-store", Now);
        await using var db = _fixture.CreateContext();
        var repo = new ReceptorProfileRepository(db);

        Assert.False(await repo.TryPromoteAsync(Guid.NewGuid(), hookId, Now));
        Assert.Equal(SubscriptionInvoiceHookStatus.NeedsReceptor, await StatusOfAsync(hookId));

        Assert.True(await repo.TryPromoteAsync(StoreId, hookId, Now));
        Assert.Equal(SubscriptionInvoiceHookStatus.Pending, await StatusOfAsync(hookId));
    }

    [Fact]
    public async Task TryPromote_FailedHook_NeverRevived()
    {
        var hookId = await SeedFailedAsync("pay-cas-failed", Now);
        await using var db = _fixture.CreateContext();
        var repo = new ReceptorProfileRepository(db);

        Assert.False(await repo.TryPromoteAsync(StoreId, hookId, Now));
        Assert.False(await repo.TryFlagManualReviewAsync(StoreId, hookId, PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, Now));
        Assert.Equal(SubscriptionInvoiceHookStatus.Failed, await StatusOfAsync(hookId));
    }

    [Fact]
    public async Task TryPromote_IssuedHook_NeverRevived()
    {
        var hookId = await SeedIssuedAsync("pay-cas-issued", Now);
        await using var db = _fixture.CreateContext();
        var repo = new ReceptorProfileRepository(db);

        Assert.False(await repo.TryPromoteAsync(StoreId, hookId, Now));
        Assert.Equal(SubscriptionInvoiceHookStatus.Issued, await StatusOfAsync(hookId));
    }

    [Fact]
    public async Task TryPromote_ConcurrentCalls_ExactlyOneSucceeds()
    {
        var hookId = await SeedNeedsReceptorAsync("pay-cas-race", Now);
        await using var db1 = _fixture.CreateContext();
        await using var db2 = _fixture.CreateContext();
        var repo1 = new ReceptorProfileRepository(db1);
        var repo2 = new ReceptorProfileRepository(db2);

        var results = await Task.WhenAll(
            repo1.TryPromoteAsync(StoreId, hookId, Now),
            repo2.TryPromoteAsync(StoreId, hookId, Now));

        Assert.Equal(1, results.Count(ok => ok));
        Assert.Equal(SubscriptionInvoiceHookStatus.Pending, await StatusOfAsync(hookId));
    }

    [Fact]
    public async Task TryFlagManualReview_RepeatSave_DoesNotReFlagOrBumpTimestamps()
    {
        var hookId = await SeedNeedsReceptorAsync("pay-cas-flag-once", Now);
        await using var db = _fixture.CreateContext();
        var repo = new ReceptorProfileRepository(db);

        Assert.True(await repo.TryFlagManualReviewAsync(
            StoreId, hookId, PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, Now));
        var first = await LoadHookAsync(hookId);
        Assert.Equal(PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, first.LastErrorCode);
        Assert.Equal(Now, first.ReceptorRequeuedAt);
        Assert.Equal(Now, first.UpdatedAt);

        Assert.False(await repo.TryFlagManualReviewAsync(
            StoreId, hookId, PlatformCbteFchWindow.ErrorOutsideCbteFchWindow, Now.AddMinutes(5)));
        var second = await LoadHookAsync(hookId);
        Assert.Equal(first.LastErrorCode, second.LastErrorCode);
        Assert.Equal(first.ReceptorRequeuedAt, second.ReceptorRequeuedAt);
        Assert.Equal(first.UpdatedAt, second.UpdatedAt);
        Assert.Equal(SubscriptionInvoiceHookStatus.NeedsReceptor, second.Status);
    }

    [Fact]
    public async Task HasPending_IgnoresOutOfWindowNeedsReceptorHooks()
    {
        await SeedNeedsReceptorAsync("pay-cas-window", Now, PlatformCbteFchWindow.ErrorOutsideCbteFchWindow);
        await using var db = _fixture.CreateContext();
        var repo = new ReceptorProfileRepository(db);
        Assert.False(await repo.HasPendingReceptorFailureAsync(StoreId));
    }

    [Fact]
    public async Task HasPendingAndList_FilterByStoreId_AndIgnoreFailed()
    {
        var ours = await SeedNeedsReceptorAsync("pay-cas-ours", Now);
        await SeedFailedAsync("pay-cas-failed-other", Now);
        var otherStore = Guid.NewGuid();

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var db = _fixture.CreateContext(tenant);
        var repo = new ReceptorProfileRepository(db);
        using (tenant.RunAs(StoreId, "test-cas-has-pending"))
        {
            Assert.True(await repo.HasPendingReceptorFailureAsync(StoreId));
            Assert.False(await repo.HasPendingReceptorFailureAsync(otherStore));
            var candidates = await repo.ListRequeueCandidatesAsync(StoreId);
            Assert.Equal(ours, Assert.Single(candidates).HookId);
            Assert.Empty(await repo.ListRequeueCandidatesAsync(otherStore));
        }
    }

    private async Task<Guid> SeedNeedsReceptorAsync(
        string paymentId, DateTime createdAtUtc, string? lastErrorCode = "RECEIVER_CUIT_MISSING")
    {
        await using var db = _fixture.CreateContext();
        var subscriptionId = await db.StoreSubscriptions.Where(s => s.StoreId == StoreId).Select(s => s.Id).SingleAsync();
        var hook = SubscriptionInvoiceHook.CreatePending(StoreId, subscriptionId, paymentId, 19999m, createdAtUtc);
        db.SubscriptionInvoiceHooks.Add(hook);
        await db.SaveChangesAsync();
        await SubscriptionInvoiceHookSeeder.ParkNeedsReceptorAsync(
            _fixture.ConnectionString, StoreId, hook.Id, lastErrorCode ?? "RECEIVER_CUIT_MISSING", createdAtUtc);
        return hook.Id;
    }

    private async Task<SubscriptionInvoiceHook> LoadHookAsync(Guid hookId)
    {
        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var db = _fixture.CreateContext(tenant);
        using (tenant.RunAs(StoreId, "test-cas-load"))
        {
            return await db.SubscriptionInvoiceHooks.AsNoTracking().SingleAsync(h => h.Id == hookId);
        }
    }

    private async Task<Guid> SeedIssuedAsync(string paymentId, DateTime createdAtUtc)
    {
        await using var db = _fixture.CreateContext();
        var subscriptionId = await db.StoreSubscriptions.Where(s => s.StoreId == StoreId).Select(s => s.Id).SingleAsync();
        var hook = SubscriptionInvoiceHook.CreatePending(StoreId, subscriptionId, paymentId, 19999m, createdAtUtc);
        hook.MarkIssued(Guid.NewGuid(), createdAtUtc);
        db.SubscriptionInvoiceHooks.Add(hook);
        await db.SaveChangesAsync();
        return hook.Id;
    }

    private async Task<Guid> SeedFailedAsync(string paymentId, DateTime createdAtUtc)
    {
        await using var db = _fixture.CreateContext();
        var subscriptionId = await db.StoreSubscriptions.Where(s => s.StoreId == StoreId).Select(s => s.Id).SingleAsync();
        var hook = SubscriptionInvoiceHook.CreatePending(StoreId, subscriptionId, paymentId, 19999m, createdAtUtc);
        hook.MarkFailed("ARCA_REJECTED", createdAtUtc);
        db.SubscriptionInvoiceHooks.Add(hook);
        await db.SaveChangesAsync();
        return hook.Id;
    }

    private async Task<SubscriptionInvoiceHookStatus> StatusOfAsync(Guid hookId)
    {
        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var db = _fixture.CreateContext(tenant);
        using (tenant.RunAs(StoreId, "test-cas-status"))
        {
            return await db.SubscriptionInvoiceHooks.AsNoTracking()
                .Where(h => h.Id == hookId)
                .Select(h => h.Status)
                .SingleAsync();
        }
    }
}
