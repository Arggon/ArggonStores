using ArggonStores.Api.Services;
using ArggonStores.Application.Retention;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Tenancy;
using ArggonStores.Infrastructure.Retention;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ArggonStores.Tests.Retention;

/// <summary>
/// #1003b Testcontainers: 89/90/91 day boundary, dry-run, legal hold, missing export,
/// idempotent re-run, tenant isolation.
/// </summary>
public class OperationalPurgeProcessorTests
    : IClassFixture<PostgreSqlDatabaseFixture<OperationalPurgeProcessorTests>>
{
    private readonly PostgreSqlDatabaseFixture<OperationalPurgeProcessorTests> _fixture;

    public OperationalPurgeProcessorTests(PostgreSqlDatabaseFixture<OperationalPurgeProcessorTests> fixture) =>
        _fixture = fixture;

    [Theory]
    [InlineData(89, false)]
    [InlineData(90, true)]
    [InlineData(91, true)]
    public async Task Gate_SuspendedSincePlusDays_Boundary(int daysSinceSuspend, bool expectEligible)
    {
        await _fixture.ResetDatabaseAsync();
        var now = DateTime.UtcNow;
        var storeId = await SeedSuspendedStoreAsync(now.AddDays(-daysSinceSuspend), now, exportCompleted: true, legalHold: false);

        var opts = Options.Create(new RetentionOptions
        {
            OperationalPurgeEnabled = true,
            OperationalPurgeDryRun = true,
            OperationalPurgeDaysAfterSuspend = 90,
            BreakGlassDestructivePurge = false,
            FiscalArchiveYears = 10,
        });

        await RunProcessorAsync(storeId, now, opts);

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        using (tenant.RunAs(storeId, "assert"))
        {
            var state = await ctx.StoreOperationalPurgeStates.SingleAsync(s => s.StoreId == storeId);
            var audits = await ctx.OperationalPurgeStepAudits.Where(a => a.StoreId == storeId).ToListAsync();
            var gate = audits.Single(a => a.Step == OperationalPurgeStepAudit.Steps.GateCheck);
            if (expectEligible)
            {
                Assert.True(gate.Success);
                Assert.Contains(audits, a => a.Step == OperationalPurgeStepAudit.Steps.SkippedDryRun
                    || a.Step == OperationalPurgeStepAudit.Steps.ArchiveVerify);
            }
            else
            {
                Assert.False(gate.Success);
                Assert.Equal(OperationalPurgeStepAudit.ErrorCodes.NotEligible, gate.ErrorCode);
                Assert.Equal(OperationalPurgeStatus.Failed, state.Status);
            }
        }
    }

    [Fact]
    public async Task DryRun_DoesNotDelete_OperationalRows()
    {
        await _fixture.ResetDatabaseAsync();
        var now = DateTime.UtcNow;
        var storeId = await SeedSuspendedStoreAsync(now.AddDays(-91), now, exportCompleted: true, legalHold: false, withInventory: true);

        var opts = Options.Create(new RetentionOptions
        {
            OperationalPurgeEnabled = true,
            OperationalPurgeDryRun = true,
            BreakGlassDestructivePurge = false,
            OperationalPurgeDaysAfterSuspend = 90,
            FiscalArchiveYears = 10,
        });
        await RunProcessorAsync(storeId, now, opts);

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        using (tenant.RunAs(storeId, "assert"))
        {
            Assert.Equal(1, await ctx.StoreInventories.CountAsync(i => i.StoreId == storeId));
            Assert.True(await ctx.OperationalPurgeStepAudits.AnyAsync(a =>
                a.StoreId == storeId && a.DryRun && a.Step == OperationalPurgeStepAudit.Steps.SkippedDryRun));
        }
    }

    [Fact]
    public async Task LegalHold_Blocks_Purge()
    {
        await _fixture.ResetDatabaseAsync();
        var now = DateTime.UtcNow;
        var storeId = await SeedSuspendedStoreAsync(now.AddDays(-91), now, exportCompleted: true, legalHold: true);

        var opts = Options.Create(new RetentionOptions
        {
            OperationalPurgeEnabled = true,
            OperationalPurgeDryRun = true,
            OperationalPurgeDaysAfterSuspend = 90,
            FiscalArchiveYears = 10,
        });
        await RunProcessorAsync(storeId, now, opts);

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        using (tenant.RunAs(storeId, "assert"))
        {
            var gate = await ctx.OperationalPurgeStepAudits.SingleAsync(a =>
                a.StoreId == storeId && a.Step == OperationalPurgeStepAudit.Steps.GateCheck);
            Assert.False(gate.Success);
            Assert.Equal(OperationalPurgeStepAudit.ErrorCodes.LegalHold, gate.ErrorCode);
        }
    }

    [Fact]
    public async Task MissingExport_Blocks_Purge()
    {
        await _fixture.ResetDatabaseAsync();
        var now = DateTime.UtcNow;
        var storeId = await SeedSuspendedStoreAsync(now.AddDays(-91), now, exportCompleted: false, legalHold: false);

        var opts = Options.Create(new RetentionOptions
        {
            OperationalPurgeEnabled = true,
            OperationalPurgeDryRun = true,
            OperationalPurgeDaysAfterSuspend = 90,
            FiscalArchiveYears = 10,
        });
        await RunProcessorAsync(storeId, now, opts);

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        using (tenant.RunAs(storeId, "assert"))
        {
            var gate = await ctx.OperationalPurgeStepAudits.SingleAsync(a =>
                a.StoreId == storeId && a.Step == OperationalPurgeStepAudit.Steps.GateCheck);
            Assert.False(gate.Success);
            Assert.Equal(OperationalPurgeStepAudit.ErrorCodes.ExportMissing, gate.ErrorCode);
        }
    }

    [Fact]
    public async Task Idempotent_AlreadyPurged_IsNoOp()
    {
        await _fixture.ResetDatabaseAsync();
        var now = DateTime.UtcNow;
        var storeId = await SeedSuspendedStoreAsync(now.AddDays(-91), now, exportCompleted: true, legalHold: false);

        // Force Purged status
        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using (var ctx = _fixture.CreateContext(tenant))
        {
            using (tenant.RunAs(storeId, "seed-purged"))
            {
                var state = await ctx.StoreOperationalPurgeStates.SingleAsync(s => s.StoreId == storeId);
                state.BeginArchiving(now);
                state.MarkArchived("ArchiveVerify", "{}", now);
                state.BeginPurging(now);
                state.MarkPurged("Complete", "{}", now);
                await ctx.SaveChangesAsync();
            }
        }

        var opts = Options.Create(new RetentionOptions
        {
            OperationalPurgeEnabled = true,
            OperationalPurgeDryRun = false,
            BreakGlassDestructivePurge = true,
            OperationalPurgeDaysAfterSuspend = 90,
            FiscalArchiveYears = 10,
        });
        await RunProcessorAsync(storeId, now, opts);

        await using var assertCtx = _fixture.CreateContext(tenant);
        using (tenant.RunAs(storeId, "assert"))
        {
            Assert.True(await assertCtx.OperationalPurgeStepAudits.AnyAsync(a =>
                a.StoreId == storeId && a.Step == OperationalPurgeStepAudit.Steps.SkippedAlreadyPurged));
        }
    }

    [Fact]
    public async Task TenantIsolation_PurgeA_LeavesB_Intact()
    {
        await _fixture.ResetDatabaseAsync();
        var now = DateTime.UtcNow;
        var storeA = await SeedSuspendedStoreAsync(now.AddDays(-91), now, exportCompleted: true, legalHold: false, withInventory: true, subdomainPrefix: "pa");
        var storeB = await SeedSuspendedStoreAsync(now.AddDays(-91), now, exportCompleted: true, legalHold: false, withInventory: true, subdomainPrefix: "pb");

        var opts = Options.Create(new RetentionOptions
        {
            OperationalPurgeEnabled = true,
            OperationalPurgeDryRun = false,
            BreakGlassDestructivePurge = true,
            OperationalPurgeDaysAfterSuspend = 90,
            FiscalArchiveYears = 10,
            PurgeDeleteBatchSize = 100,
        });
        await RunProcessorAsync(storeA, now, opts);

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        using (tenant.RunAs(storeB, "assert-b"))
        {
            Assert.Equal(1, await ctx.StoreInventories.CountAsync(i => i.StoreId == storeB));
        }

        using (tenant.RunAs(storeA, "assert-a"))
        {
            Assert.Equal(0, await ctx.StoreInventories.CountAsync(i => i.StoreId == storeA));
            var state = await ctx.StoreOperationalPurgeStates.SingleAsync(s => s.StoreId == storeA);
            Assert.Equal(OperationalPurgeStatus.Purged, state.Status);
            var store = await ctx.Stores.SingleAsync(s => s.Id == storeA);
            Assert.False(store.IsActive); // tombstone, not deleted
        }

        // Platform: Stores row for A still exists
        await using var plat = _fixture.CreateContext();
        Assert.Equal(1, await plat.Stores.CountAsync(s => s.Id == storeA));
        Assert.Equal(1, await plat.Stores.CountAsync(s => s.Id == storeB));
    }

    private async Task RunProcessorAsync(Guid storeId, DateTime now, IOptions<RetentionOptions> opts)
    {
        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        using (tenant.RunAs(storeId, OperationalPurgeService.StoreProcessReason))
        {
            var repo = new OperationalPurgeRepository(ctx);
            var processor = new OperationalPurgeProcessor(opts, repo, NullLogger<OperationalPurgeProcessor>.Instance);
            await processor.ProcessStoreAsync(storeId, now);
        }
    }

    private async Task<Guid> SeedSuspendedStoreAsync(
        DateTime suspendedAt,
        DateTime now,
        bool exportCompleted,
        bool legalHold,
        bool withInventory = false,
        string subdomainPrefix = "p")
    {
        var storeId = Guid.NewGuid();
        await using var seed = _fixture.CreateContext();
        if (!await seed.SubscriptionPlans.AnyAsync(p => p.Id == SubscriptionPlan.SeedIds.B0))
        {
            seed.SubscriptionPlans.Add(SubscriptionPlan.Create(
                SubscriptionPlan.SeedIds.B0,
                "B0",
                "Emprendedor",
                19999.00m,
                0m,
                1_500_001m,
                isSelfServe: true,
                now));
        }

        var store = new Store(
            storeId, "S", "A", null, null, null, null, null, null,
            $"{subdomainPrefix}-{storeId:N}"[..16], now);
        if (legalHold)
            store.SetLegalHold(LegalHoldReasonCode.Litigation, Guid.NewGuid(), now);
        seed.Stores.Add(store);

        var sub = StoreSubscription.CreateTrial(storeId, suspendedAt.AddMonths(-4), SubscriptionPlan.SeedIds.B0);
        var e1 = sub.EnterAwaitingPaymentMethodEndOfTrial(suspendedAt.AddDays(-14));
        var e2 = sub.EnterReadOnly(suspendedAt.AddDays(-7));
        var e3 = sub.EnterSuspended(suspendedAt);
        seed.StoreSubscriptions.Add(sub);
        seed.StoreSubscriptionEvents.Add(e1);
        seed.StoreSubscriptionEvents.Add(e2);
        seed.StoreSubscriptionEvents.Add(e3);

        if (withInventory)
        {
            var categoryId = Guid.NewGuid();
            var productId = Guid.NewGuid();
            seed.Categories.Add(new Category { Id = categoryId, Name = $"cat-{categoryId:N}"[..12] });
            seed.Products.Add(new Product(productId, productId.ToString("N")[..13], "P", null, UnitType.Unit, 0m, categoryId, now, true));
            seed.StoreInventories.Add(new StoreInventory(Guid.NewGuid(), storeId, productId, 5m, 1, now));
        }

        await seed.SaveChangesAsync();

        if (exportCompleted)
        {
            var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
            await using var ctx = _fixture.CreateContext(tenant);
            using (tenant.RunAs(storeId, "seed-export"))
            {
                var state = StoreOperationalPurgeState.CreatePending(
                    storeId, suspendedAt, suspendedAt.AddDays(90), now);
                state.MarkExportCompleted(now, now);
                ctx.StoreOperationalPurgeStates.Add(state);
                await ctx.SaveChangesAsync();
            }
        }

        return storeId;
    }
}
