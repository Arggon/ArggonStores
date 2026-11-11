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
/// #1003b Testcontainers: 89/90/91 day boundary, dry-run (no writes), legal hold,
/// missing export, auth gate, mid-purge hold, OAH KEEP, FromPurging mid-batch crash-resume, idempotent re-run, tenant isolation.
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
                Assert.Contains(audits, a => a.Step == OperationalPurgeStepAudit.Steps.SkippedDryRun);
                // Security P3: dry-run writes no FiscalArchive / no MarkArchived.
                Assert.DoesNotContain(audits, a => a.Step == OperationalPurgeStepAudit.Steps.ArchiveVerify);
                Assert.Equal(OperationalPurgeStatus.Pending, state.Status);
                Assert.Equal(0, await ctx.FiscalArchiveBillingCharges.CountAsync(c => c.StoreId == storeId));
            }
            else
            {
                Assert.False(gate.Success);
                Assert.Equal(OperationalPurgeStepAudit.ErrorCodes.NotEligible, gate.ErrorCode);
                // Dry-run: no state transitions (Security P3).
                Assert.Equal(OperationalPurgeStatus.Pending, state.Status);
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
            Assert.Equal(OperationalPurgeStatus.Pending,
                (await ctx.StoreOperationalPurgeStates.SingleAsync(s => s.StoreId == storeId)).Status);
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
    public async Task RealPurge_WithoutExportMarker_DoesNotDelete()
    {
        await _fixture.ResetDatabaseAsync();
        var now = DateTime.UtcNow;
        var storeId = await SeedSuspendedStoreAsync(now.AddDays(-91), now, exportCompleted: false, legalHold: false, withInventory: true);
        await SeedAuthorizationAsync(storeId, now);

        var opts = Options.Create(new RetentionOptions
        {
            OperationalPurgeEnabled = true,
            OperationalPurgeDryRun = false,
            OperationalPurgeDaysAfterSuspend = 90,
            FiscalArchiveYears = 10,
        });
        await RunProcessorAsync(storeId, now, opts);

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        using (tenant.RunAs(storeId, "assert"))
        {
            Assert.Equal(1, await ctx.StoreInventories.CountAsync(i => i.StoreId == storeId));
            var state = await ctx.StoreOperationalPurgeStates.SingleOrDefaultAsync(s => s.StoreId == storeId);
            Assert.Null(state?.ExportCompletedAt);
            Assert.NotEqual(OperationalPurgeStatus.Purged, state?.Status);
            Assert.True(await ctx.OperationalPurgeStepAudits.AnyAsync(a =>
                a.StoreId == storeId
                && a.Step == OperationalPurgeStepAudit.Steps.GateCheck
                && !a.Success
                && a.ErrorCode == OperationalPurgeStepAudit.ErrorCodes.ExportMissing));
        }
    }

    [Fact]
    public async Task StaleEpisodeExport_Blocks_Purge()
    {
        await _fixture.ResetDatabaseAsync();
        var now = DateTime.UtcNow;
        var episode1 = now.AddDays(-120);
        var episode2 = now.AddDays(-91);
        var storeId = await SeedSuspendedStoreAsync(episode2, now, exportCompleted: false, legalHold: false);

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using (var ctx = _fixture.CreateContext(tenant))
        using (tenant.RunAs(storeId, "seed-stale-export"))
        {
            // Export recorded against a prior episode; current SuspendedSince is episode2.
            var state = StoreOperationalPurgeState.CreatePending(
                storeId, episode1, episode1.AddDays(90), now);
            state.MarkExportCompleted(now.AddDays(-100), now.AddDays(-100));
            ctx.StoreOperationalPurgeStates.Add(state);
            await ctx.SaveChangesAsync();
        }

        var opts = Options.Create(new RetentionOptions
        {
            OperationalPurgeEnabled = true,
            OperationalPurgeDryRun = true,
            OperationalPurgeDaysAfterSuspend = 90,
            FiscalArchiveYears = 10,
        });
        await RunProcessorAsync(storeId, now, opts);

        await using var assertCtx = _fixture.CreateContext(tenant);
        using (tenant.RunAs(storeId, "assert"))
        {
            var gate = await assertCtx.OperationalPurgeStepAudits.SingleAsync(a =>
                a.StoreId == storeId && a.Step == OperationalPurgeStepAudit.Steps.GateCheck);
            Assert.False(gate.Success);
            Assert.Equal(OperationalPurgeStepAudit.ErrorCodes.ExportMissing, gate.ErrorCode);
        }
    }

    [Fact]
    public async Task RealPurge_WithoutAuthorization_IsFailClosed()
    {
        await _fixture.ResetDatabaseAsync();
        var now = DateTime.UtcNow;
        var storeId = await SeedSuspendedStoreAsync(now.AddDays(-91), now, exportCompleted: true, legalHold: false, withInventory: true);

        var opts = Options.Create(new RetentionOptions
        {
            OperationalPurgeEnabled = true,
            OperationalPurgeDryRun = false,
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
                a.StoreId == storeId
                && a.ErrorCode == OperationalPurgeStepAudit.ErrorCodes.AuthorizationMissing));
            Assert.Equal(OperationalPurgeStatus.Pending,
                (await ctx.StoreOperationalPurgeStates.SingleAsync(s => s.StoreId == storeId)).Status);
        }
    }

    [Fact]
    public async Task Idempotent_AlreadyPurged_IsNoOp()
    {
        await _fixture.ResetDatabaseAsync();
        var now = DateTime.UtcNow;
        var storeId = await SeedSuspendedStoreAsync(now.AddDays(-91), now, exportCompleted: true, legalHold: false);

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
        await SeedAuthorizationAsync(storeA, now);

        var opts = Options.Create(new RetentionOptions
        {
            OperationalPurgeEnabled = true,
            OperationalPurgeDryRun = false,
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
            Assert.False(store.IsActive);
        }

        await using var plat = _fixture.CreateContext();
        Assert.Equal(1, await plat.Stores.CountAsync(s => s.Id == storeA));
        Assert.Equal(1, await plat.Stores.CountAsync(s => s.Id == storeB));
    }

    [Fact]
    public async Task MidPurge_LegalHold_Aborts_AndAudits()
    {
        await _fixture.ResetDatabaseAsync();
        var now = DateTime.UtcNow;
        var storeId = await SeedSuspendedStoreAsync(now.AddDays(-91), now, exportCompleted: true, legalHold: false, withInventory: true);
        await SeedAuthorizationAsync(storeId, now);

        var opts = Options.Create(new RetentionOptions
        {
            OperationalPurgeEnabled = true,
            OperationalPurgeDryRun = false,
            OperationalPurgeDaysAfterSuspend = 90,
            FiscalArchiveYears = 10,
            PurgeDeleteBatchSize = 100,
        });

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        using (tenant.RunAs(storeId, OperationalPurgeService.StoreProcessReason))
        {
            var inner = new OperationalPurgeRepository(ctx);
            var repo = new HoldOnFirstDeleteRepository(inner, async () =>
            {
                await using var holdCtx = _fixture.CreateContext();
                var store = await holdCtx.Stores.SingleAsync(s => s.Id == storeId);
                store.SetLegalHold(LegalHoldReasonCode.Litigation, Guid.NewGuid(), DateTime.UtcNow);
                await holdCtx.SaveChangesAsync();
            });
            var processor = new OperationalPurgeProcessor(opts, repo, NullLogger<OperationalPurgeProcessor>.Instance);
            await processor.ProcessStoreAsync(storeId, now);
        }

        await using var assertCtx = _fixture.CreateContext(tenant);
        using (tenant.RunAs(storeId, "assert"))
        {
            var state = await assertCtx.StoreOperationalPurgeStates.SingleAsync(s => s.StoreId == storeId);
            Assert.Equal(OperationalPurgeStatus.Failed, state.Status);
            Assert.True(await assertCtx.OperationalPurgeStepAudits.AnyAsync(a =>
                a.StoreId == storeId && a.ErrorCode == OperationalPurgeStepAudit.ErrorCodes.LegalHold));
            // Inventory may or may not be gone depending when hold fired; store must not be Purged.
            Assert.NotEqual(OperationalPurgeStatus.Purged, state.Status);
        }
    }

    [Fact]
    public async Task OahKeep_Retains_Orders_With_AttentionHistory()
    {
        await _fixture.ResetDatabaseAsync();
        var now = DateTime.UtcNow;
        var storeId = await SeedSuspendedStoreAsync(now.AddDays(-91), now, exportCompleted: true, legalHold: false);
        await SeedAuthorizationAsync(storeId, now);

        var orderWithOah = Guid.NewGuid();
        var orderWithout = Guid.NewGuid();
        EcommerceOrder kept;
        await using (var seed = _fixture.CreateContext())
        {
            kept = new EcommerceOrder(
                orderWithOah, storeId, Guid.NewGuid(), null, "C1", "c1@x.test", null,
                FulfillmentMethod.Pickup, null, null, null, null, null, null,
                10m, 0m, 10m, now, EcommerceOrderStatus.Paid, PaymentStatus.Paid, now);
            kept.RaiseAttention(OrderAttentionReason.RefundRequired, now);
            seed.EcommerceOrders.Add(kept);
            seed.EcommerceOrders.Add(new EcommerceOrder(
                orderWithout, storeId, Guid.NewGuid(), null, "C2", "c2@x.test", null,
                FulfillmentMethod.Pickup, null, null, null, null, null, null,
                20m, 0m, 20m, now, EcommerceOrderStatus.Paid, PaymentStatus.Paid, now));
            await seed.SaveChangesAsync();
        }

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using (var ctx = _fixture.CreateContext(tenant))
        {
            using (tenant.RunAs(storeId, "seed-oah"))
            {
                // Re-load for FK-safe history row
                var order = await ctx.EcommerceOrders.SingleAsync(o => o.Id == orderWithOah);
                ctx.OrderAttentionHistory.Add(OrderAttentionHistory.Raised(order, OrderAttentionReason.RefundRequired, null, now));
                await ctx.SaveChangesAsync();
            }
        }

        var opts = Options.Create(new RetentionOptions
        {
            OperationalPurgeEnabled = true,
            OperationalPurgeDryRun = false,
            OperationalPurgeDaysAfterSuspend = 90,
            FiscalArchiveYears = 10,
            PurgeDeleteBatchSize = 100,
        });
        await RunProcessorAsync(storeId, now, opts);

        await using var assertCtx = _fixture.CreateContext(tenant);
        using (tenant.RunAs(storeId, "assert"))
        {
            Assert.Equal(1, await assertCtx.OrderAttentionHistory.CountAsync(h => h.StoreId == storeId));
            Assert.True(await assertCtx.EcommerceOrders.AnyAsync(o => o.Id == orderWithOah));
            Assert.False(await assertCtx.EcommerceOrders.AnyAsync(o => o.Id == orderWithout));
            Assert.Equal(OperationalPurgeStatus.Purged,
                (await assertCtx.StoreOperationalPurgeStates.SingleAsync(s => s.StoreId == storeId)).Status);
        }
    }

    [Fact]
    public async Task CrashResume_FromPurging_MidBatch_FinishesStepAndContinues()
    {
        // Crash after some delete batches of one step (StoreInventories); resume finishes
        // that step (idempotent remaining rows) and continues to Purged. Architect M2.
        await _fixture.ResetDatabaseAsync();
        var now = DateTime.UtcNow;
        var storeId = await SeedSuspendedStoreAsync(now.AddDays(-91), now, exportCompleted: true, legalHold: false, withInventory: false);
        var authId = await SeedAuthorizationAsync(storeId, now);

        // Seed 5 inventory rows so PurgeDeleteBatchSize=2 needs multiple batches mid-step.
        await using (var seed = _fixture.CreateContext())
        {
            var categoryId = Guid.NewGuid();
            seed.Categories.Add(new Category { Id = categoryId, Name = $"cat-{categoryId:N}"[..12] });
            for (var i = 0; i < 5; i++)
            {
                var productId = Guid.NewGuid();
                seed.Products.Add(new Product(productId, productId.ToString("N")[..13], $"P{i}", null, UnitType.Unit, 0m, categoryId, now, true));
                seed.StoreInventories.Add(new StoreInventory(Guid.NewGuid(), storeId, productId, 1m, 1, now));
            }
            await seed.SaveChangesAsync();
        }

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using (var ctx = _fixture.CreateContext(tenant))
        {
            using (tenant.RunAs(storeId, "seed-purging-mid"))
            {
                var state = await ctx.StoreOperationalPurgeStates.SingleAsync(s => s.StoreId == storeId);
                state.BeginArchiving(now);
                state.MarkArchived("ArchiveVerify", "{}", now);
                state.BeginPurging(now);
                // Prior tables empty — checkpoint just before StoreInventories so the mid-batch
                // crash lands inside that step (LastCompletedStep still StoreProductPrices).
                state.Checkpoint(OperationalPurgeStepAudit.Steps.DeleteBatchPrefix + "StoreProductPrices", "{}", now);
                state.RecordAuthorizationConsumed(authId, now);
                var auth = await ctx.OperationalPurgeAuthorizations.SingleAsync(a => a.Id == authId);
                auth.Consume(Guid.NewGuid(), now);
                await ctx.SaveChangesAsync();
            }
        }

        var opts = Options.Create(new RetentionOptions
        {
            OperationalPurgeEnabled = true,
            OperationalPurgeDryRun = false,
            OperationalPurgeDaysAfterSuspend = 90,
            FiscalArchiveYears = 10,
            PurgeDeleteBatchSize = 2,
        });

        // Crash after 2 successful batches of StoreInventories (4 of 5 rows deleted).
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await using var ctx = _fixture.CreateContext(tenant);
            using (tenant.RunAs(storeId, OperationalPurgeService.StoreProcessReason))
            {
                var inner = new OperationalPurgeRepository(ctx);
                var repo = new CrashAfterNDeletesRepository(inner, tableKey: "StoreInventories", afterSuccessfulBatches: 2);
                var processor = new OperationalPurgeProcessor(opts, repo, NullLogger<OperationalPurgeProcessor>.Instance);
                await processor.ProcessStoreAsync(storeId, now);
            }
        });

        await using (var mid = _fixture.CreateContext(tenant))
        {
            using (tenant.RunAs(storeId, "assert-mid"))
            {
                var remaining = await mid.StoreInventories.CountAsync(i => i.StoreId == storeId);
                Assert.True(remaining > 0 && remaining < 5, $"expected mid-step remainder, got {remaining}");
                var state = await mid.StoreOperationalPurgeStates.SingleAsync(s => s.StoreId == storeId);
                Assert.Equal(OperationalPurgeStatus.Purging, state.Status);
                Assert.Equal(
                    OperationalPurgeStepAudit.Steps.DeleteBatchPrefix + "StoreProductPrices",
                    state.LastCompletedStep);
            }
        }

        // Resume: finishes StoreInventories then the rest → Purged.
        await RunProcessorAsync(storeId, now, opts);

        await using var assertCtx = _fixture.CreateContext(tenant);
        using (tenant.RunAs(storeId, "assert"))
        {
            Assert.Equal(0, await assertCtx.StoreInventories.CountAsync(i => i.StoreId == storeId));
            Assert.Equal(OperationalPurgeStatus.Purged,
                (await assertCtx.StoreOperationalPurgeStates.SingleAsync(s => s.StoreId == storeId)).Status);
            Assert.Contains(
                await assertCtx.OperationalPurgeStepAudits.Where(a => a.StoreId == storeId).Select(a => a.Step).ToListAsync(),
                s => s == OperationalPurgeStepAudit.Steps.DeleteBatchPrefix + "StoreInventories");
        }
    }

    [Fact]
    public async Task CrashResume_FromArchived_ContinuesPurge()
    {
        await _fixture.ResetDatabaseAsync();
        var now = DateTime.UtcNow;
        var storeId = await SeedSuspendedStoreAsync(now.AddDays(-91), now, exportCompleted: true, legalHold: false, withInventory: true);
        var authId = await SeedAuthorizationAsync(storeId, now);

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using (var ctx = _fixture.CreateContext(tenant))
        {
            using (tenant.RunAs(storeId, "seed-archived"))
            {
                var state = await ctx.StoreOperationalPurgeStates.SingleAsync(s => s.StoreId == storeId);
                state.BeginArchiving(now);
                state.MarkArchived("ArchiveVerify", "{}", now);
                state.RecordAuthorizationConsumed(authId, now);
                var auth = await ctx.OperationalPurgeAuthorizations.SingleAsync(a => a.Id == authId);
                auth.Consume(Guid.NewGuid(), now);
                await ctx.SaveChangesAsync();
            }
        }

        var opts = Options.Create(new RetentionOptions
        {
            OperationalPurgeEnabled = true,
            OperationalPurgeDryRun = false,
            OperationalPurgeDaysAfterSuspend = 90,
            FiscalArchiveYears = 10,
            PurgeDeleteBatchSize = 100,
        });
        await RunProcessorAsync(storeId, now, opts);

        await using var assertCtx = _fixture.CreateContext(tenant);
        using (tenant.RunAs(storeId, "assert"))
        {
            Assert.Equal(0, await assertCtx.StoreInventories.CountAsync(i => i.StoreId == storeId));
            Assert.Equal(OperationalPurgeStatus.Purged,
                (await assertCtx.StoreOperationalPurgeStates.SingleAsync(s => s.StoreId == storeId)).Status);
        }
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

    private async Task<Guid> SeedAuthorizationAsync(Guid storeId, DateTime now)
    {
        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        using (tenant.RunAs(storeId, "seed-auth"))
        {
            var auth = OperationalPurgeAuthorization.CreateForTestsOrOutOfBand(
                storeId, Guid.NewGuid(), now, "test-1003b");
            ctx.OperationalPurgeAuthorizations.Add(auth);
            await ctx.SaveChangesAsync();
            return auth.Id;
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

    /// <summary>Sets legal hold after the first gated delete batch returns (Security P2-2).</summary>
    private sealed class HoldOnFirstDeleteRepository : IOperationalPurgeRepository
    {
        private readonly IOperationalPurgeRepository _inner;
        private readonly Func<Task> _onFirstDelete;
        private int _deletes;

        public HoldOnFirstDeleteRepository(IOperationalPurgeRepository inner, Func<Task> onFirstDelete)
        {
            _inner = inner;
            _onFirstDelete = onFirstDelete;
        }

        public IReadOnlyList<string> DeleteOrder => _inner.DeleteOrder;

        public Task<IReadOnlyList<Guid>> ListCandidateStoreIdsAsync(DateTime nowUtc, int retentionDays, Guid? afterStoreId, int batchSize, CancellationToken cancellationToken = default) =>
            _inner.ListCandidateStoreIdsAsync(nowUtc, retentionDays, afterStoreId, batchSize, cancellationToken);

        public Task<Store?> GetStoreAsync(Guid storeId, CancellationToken cancellationToken = default) =>
            _inner.GetStoreAsync(storeId, cancellationToken);

        public Task<(SubscriptionStatus? Status, DateTime? SuspendedSince)> GetSubscriptionClockAsync(Guid storeId, CancellationToken cancellationToken = default) =>
            _inner.GetSubscriptionClockAsync(storeId, cancellationToken);

        public Task<StoreOperationalPurgeState?> GetPurgeStateAsync(Guid storeId, CancellationToken cancellationToken = default) =>
            _inner.GetPurgeStateAsync(storeId, cancellationToken);

        public Task EnsurePendingAsync(Guid storeId, DateTime suspendedAtUtc, DateTime purgeEligibleAtUtc, CancellationToken cancellationToken = default) =>
            _inner.EnsurePendingAsync(storeId, suspendedAtUtc, purgeEligibleAtUtc, cancellationToken);

        public Task ApplyTransitionAsync(Guid storeId, string action, string? lastStep, string? countsJson, Guid? authorizationId, CancellationToken cancellationToken = default) =>
            _inner.ApplyTransitionAsync(storeId, action, lastStep, countsJson, authorizationId, cancellationToken);

        public Task AddAuditAsync(OperationalPurgeStepAudit audit, CancellationToken cancellationToken = default) =>
            _inner.AddAuditAsync(audit, cancellationToken);

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            _inner.SaveChangesAsync(cancellationToken);

        public Task<OperationalPurgeAuthorization?> FindAvailableAuthorizationAsync(Guid storeId, DateTime nowUtc, CancellationToken cancellationToken = default) =>
            _inner.FindAvailableAuthorizationAsync(storeId, nowUtc, cancellationToken);

        public Task<OperationalPurgeAuthorizationMintResult> MintAuthorizationAsync(
            Guid storeId,
            string reason,
            string actorOid,
            string actorTid,
            long? authTime,
            string? amrSummary,
            string? acrsSummary,
            Guid correlationId,
            CancellationToken cancellationToken = default) =>
            _inner.MintAuthorizationAsync(
                storeId, reason, actorOid, actorTid, authTime, amrSummary, acrsSummary, correlationId, cancellationToken);

        public Task<OperationalPurgeExportCompletedResult> MarkExportCompletedAsync(
            Guid storeId,
            DateTime suspendedAtUtc,
            DateTime purgeEligibleAtUtc,
            string actorOid,
            string actorTid,
            Guid correlationId,
            CancellationToken cancellationToken = default) =>
            _inner.MarkExportCompletedAsync(
                storeId, suspendedAtUtc, purgeEligibleAtUtc, actorOid, actorTid, correlationId, cancellationToken);

        public Task<bool> TryConsumeAuthorizationAsync(Guid authorizationId, Guid storeId, Guid runId, DateTime nowUtc, CancellationToken cancellationToken = default) =>
            _inner.TryConsumeAuthorizationAsync(authorizationId, storeId, runId, nowUtc, cancellationToken);

        public Task<IReadOnlyDictionary<string, int>> ArchiveFiscalAsync(Guid storeId, string? storeCuit, string? storeLegalName, string? storeBillingAddress, DateOnly fiscalYearEnd, DateOnly retainUntil, DateTime archivedAtUtc, CancellationToken cancellationToken = default) =>
            _inner.ArchiveFiscalAsync(storeId, storeCuit, storeLegalName, storeBillingAddress, fiscalYearEnd, retainUntil, archivedAtUtc, cancellationToken);

        public Task<bool> VerifyArchiveCountsAsync(Guid storeId, IReadOnlyDictionary<string, int> expected, CancellationToken cancellationToken = default) =>
            _inner.VerifyArchiveCountsAsync(storeId, expected, cancellationToken);

        public async Task<DestructiveBatchResult> DeleteBatchGuardedAsync(Guid storeId, string tableKey, int batchSize, int retentionDays, DateTime nowUtc, CancellationToken cancellationToken = default)
        {
            var result = await _inner.DeleteBatchGuardedAsync(storeId, tableKey, batchSize, retentionDays, nowUtc, cancellationToken);
            if (Interlocked.Increment(ref _deletes) == 1 && result.GatePassed)
                await _onFirstDelete();
            return result;
        }

        public Task<string?> LockStoreAndEvaluateGatesAsync(Guid storeId, int retentionDays, DateTime nowUtc, CancellationToken cancellationToken = default) =>
            _inner.LockStoreAndEvaluateGatesAsync(storeId, retentionDays, nowUtc, cancellationToken);

        public Task TombstoneStoreAsync(Guid storeId, CancellationToken cancellationToken = default) =>
            _inner.TombstoneStoreAsync(storeId, cancellationToken);

        public Task DeactivateStoreUsersAsync(Guid storeId, CancellationToken cancellationToken = default) =>
            _inner.DeactivateStoreUsersAsync(storeId, cancellationToken);
    }
    /// <summary>Throws after N successful gated delete batches for a given table (mid-step crash).</summary>
    private sealed class CrashAfterNDeletesRepository : IOperationalPurgeRepository
    {
        private readonly IOperationalPurgeRepository _inner;
        private readonly string _tableKey;
        private readonly int _afterSuccessfulBatches;
        private int _batchesForTable;

        public CrashAfterNDeletesRepository(IOperationalPurgeRepository inner, string tableKey, int afterSuccessfulBatches)
        {
            _inner = inner;
            _tableKey = tableKey;
            _afterSuccessfulBatches = afterSuccessfulBatches;
        }

        public IReadOnlyList<string> DeleteOrder => _inner.DeleteOrder;

        public Task<IReadOnlyList<Guid>> ListCandidateStoreIdsAsync(DateTime nowUtc, int retentionDays, Guid? afterStoreId, int batchSize, CancellationToken cancellationToken = default) =>
            _inner.ListCandidateStoreIdsAsync(nowUtc, retentionDays, afterStoreId, batchSize, cancellationToken);

        public Task<Store?> GetStoreAsync(Guid storeId, CancellationToken cancellationToken = default) =>
            _inner.GetStoreAsync(storeId, cancellationToken);

        public Task<(SubscriptionStatus? Status, DateTime? SuspendedSince)> GetSubscriptionClockAsync(Guid storeId, CancellationToken cancellationToken = default) =>
            _inner.GetSubscriptionClockAsync(storeId, cancellationToken);

        public Task<StoreOperationalPurgeState?> GetPurgeStateAsync(Guid storeId, CancellationToken cancellationToken = default) =>
            _inner.GetPurgeStateAsync(storeId, cancellationToken);

        public Task EnsurePendingAsync(Guid storeId, DateTime suspendedAtUtc, DateTime purgeEligibleAtUtc, CancellationToken cancellationToken = default) =>
            _inner.EnsurePendingAsync(storeId, suspendedAtUtc, purgeEligibleAtUtc, cancellationToken);

        public Task ApplyTransitionAsync(Guid storeId, string action, string? lastStep, string? countsJson, Guid? authorizationId, CancellationToken cancellationToken = default) =>
            _inner.ApplyTransitionAsync(storeId, action, lastStep, countsJson, authorizationId, cancellationToken);

        public Task AddAuditAsync(OperationalPurgeStepAudit audit, CancellationToken cancellationToken = default) =>
            _inner.AddAuditAsync(audit, cancellationToken);

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            _inner.SaveChangesAsync(cancellationToken);

        public Task<OperationalPurgeAuthorization?> FindAvailableAuthorizationAsync(Guid storeId, DateTime nowUtc, CancellationToken cancellationToken = default) =>
            _inner.FindAvailableAuthorizationAsync(storeId, nowUtc, cancellationToken);

        public Task<OperationalPurgeAuthorizationMintResult> MintAuthorizationAsync(
            Guid storeId,
            string reason,
            string actorOid,
            string actorTid,
            long? authTime,
            string? amrSummary,
            string? acrsSummary,
            Guid correlationId,
            CancellationToken cancellationToken = default) =>
            _inner.MintAuthorizationAsync(
                storeId, reason, actorOid, actorTid, authTime, amrSummary, acrsSummary, correlationId, cancellationToken);

        public Task<OperationalPurgeExportCompletedResult> MarkExportCompletedAsync(
            Guid storeId,
            DateTime suspendedAtUtc,
            DateTime purgeEligibleAtUtc,
            string actorOid,
            string actorTid,
            Guid correlationId,
            CancellationToken cancellationToken = default) =>
            _inner.MarkExportCompletedAsync(
                storeId, suspendedAtUtc, purgeEligibleAtUtc, actorOid, actorTid, correlationId, cancellationToken);

        public Task<bool> TryConsumeAuthorizationAsync(Guid authorizationId, Guid storeId, Guid runId, DateTime nowUtc, CancellationToken cancellationToken = default) =>
            _inner.TryConsumeAuthorizationAsync(authorizationId, storeId, runId, nowUtc, cancellationToken);

        public Task<IReadOnlyDictionary<string, int>> ArchiveFiscalAsync(Guid storeId, string? storeCuit, string? storeLegalName, string? storeBillingAddress, DateOnly fiscalYearEnd, DateOnly retainUntil, DateTime archivedAtUtc, CancellationToken cancellationToken = default) =>
            _inner.ArchiveFiscalAsync(storeId, storeCuit, storeLegalName, storeBillingAddress, fiscalYearEnd, retainUntil, archivedAtUtc, cancellationToken);

        public Task<bool> VerifyArchiveCountsAsync(Guid storeId, IReadOnlyDictionary<string, int> expected, CancellationToken cancellationToken = default) =>
            _inner.VerifyArchiveCountsAsync(storeId, expected, cancellationToken);

        public async Task<DestructiveBatchResult> DeleteBatchGuardedAsync(Guid storeId, string tableKey, int batchSize, int retentionDays, DateTime nowUtc, CancellationToken cancellationToken = default)
        {
            var result = await _inner.DeleteBatchGuardedAsync(storeId, tableKey, batchSize, retentionDays, nowUtc, cancellationToken);
            if (result.GatePassed
                && string.Equals(tableKey, _tableKey, StringComparison.Ordinal)
                && Interlocked.Increment(ref _batchesForTable) == _afterSuccessfulBatches)
            {
                throw new InvalidOperationException($"simulated crash mid-batch after {_afterSuccessfulBatches} deletes of {tableKey}");
            }

            return result;
        }

        public Task<string?> LockStoreAndEvaluateGatesAsync(Guid storeId, int retentionDays, DateTime nowUtc, CancellationToken cancellationToken = default) =>
            _inner.LockStoreAndEvaluateGatesAsync(storeId, retentionDays, nowUtc, cancellationToken);

        public Task TombstoneStoreAsync(Guid storeId, CancellationToken cancellationToken = default) =>
            _inner.TombstoneStoreAsync(storeId, cancellationToken);

        public Task DeactivateStoreUsersAsync(Guid storeId, CancellationToken cancellationToken = default) =>
            _inner.DeactivateStoreUsersAsync(storeId, cancellationToken);
    }
}
