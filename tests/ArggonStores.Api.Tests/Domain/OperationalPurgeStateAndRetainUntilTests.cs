using ArggonStores.Application.Retention;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Retention;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Tests.Domain;

public class OperationalPurgeStateAndRetainUntilTests
    : IClassFixture<PostgreSqlDatabaseFixture<OperationalPurgeStateAndRetainUntilTests>>
{
    private const string ActorOid = "dddddddd-dddd-dddd-dddd-dddddddddddd";
    private const string ActorTid = "purge-state-test-tenant";

    private readonly PostgreSqlDatabaseFixture<OperationalPurgeStateAndRetainUntilTests> _fixture;

    public OperationalPurgeStateAndRetainUntilTests(
        PostgreSqlDatabaseFixture<OperationalPurgeStateAndRetainUntilTests> fixture) =>
        _fixture = fixture;

    [Fact]
    public void RetainUntil_Equals_FiscalYearEnd_Plus_ConfiguredYears()
    {
        var fye = new DateOnly(2026, 12, 31);
        Assert.Equal(new DateOnly(2036, 12, 31), FiscalArchiveGuards.ComputeRetainUntil(fye, 10));
        FiscalArchiveGuards.ValidateRetainUntilFormula(fye, new DateOnly(2036, 12, 31), 10);
        Assert.Throws<DomainValidationException>(() =>
            FiscalArchiveGuards.ValidateRetainUntilFormula(fye, new DateOnly(2035, 12, 31), 10));
    }

    [Fact]
    public async Task MarkExportCompleted_IsIdempotent_KeepsFirstTimestamp()
    {
        await _fixture.ResetDatabaseAsync();
        var storeId = await SeedStoreAsync();
        var first = new DateTime(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);
        var suspendedAt = first.AddDays(-91);
        var purgeEligibleAt = first.AddDays(-1);

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        using (tenant.RunAs(storeId, "purge-state-test"))
        {
            var repo = new OperationalPurgeRepository(ctx);
            await repo.EnsurePendingAsync(storeId, suspendedAt, purgeEligibleAt);
            var firstMark = await repo.MarkExportCompletedAsync(
                storeId, suspendedAt, purgeEligibleAt, ActorOid, ActorTid, Guid.NewGuid());
            var afterFirst = await repo.GetPurgeStateAsync(storeId);

            var secondMark = await repo.MarkExportCompletedAsync(
                storeId, suspendedAt, purgeEligibleAt, ActorOid, ActorTid, Guid.NewGuid());

            Assert.True(firstMark.WasSet);
            Assert.False(secondMark.WasSet);
            Assert.Equal(firstMark.ExportCompletedAt, secondMark.ExportCompletedAt);
            Assert.Equal(firstMark.ExportCompletedAt, afterFirst!.ExportCompletedAt);
            var afterSecond = await repo.GetPurgeStateAsync(storeId);
            Assert.Equal(afterFirst.ExportCompletedAt, afterSecond!.ExportCompletedAt);
            Assert.Equal(afterFirst.UpdatedAt, afterSecond.UpdatedAt);
        }
    }

    [Fact]
    public async Task MarkExportCompleted_NewEpisode_ClearsExportAndResetsPending()
    {
        await _fixture.ResetDatabaseAsync();
        var storeId = await SeedStoreAsync();
        var ep1 = new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc);
        var ep2 = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        using (tenant.RunAs(storeId, "purge-state-test"))
        {
            var repo = new OperationalPurgeRepository(ctx);
            await repo.EnsurePendingAsync(storeId, ep1, ep1.AddDays(90));
            var episode1 = await repo.MarkExportCompletedAsync(
                storeId, ep1, ep1.AddDays(90), ActorOid, ActorTid, Guid.NewGuid());
            Assert.NotNull(episode1.ExportCompletedAt);

            var episode2 = await repo.MarkExportCompletedAsync(
                storeId, ep2, ep2.AddDays(90), ActorOid, ActorTid, Guid.NewGuid());

            Assert.True(episode2.Rearmed);
            Assert.True(episode2.WasSet);
            Assert.NotEqual(episode1.ExportCompletedAt, episode2.ExportCompletedAt);
            var state = await repo.GetPurgeStateAsync(storeId);
            Assert.Equal(episode2.ExportCompletedAt, state!.ExportCompletedAt);
            Assert.Equal(ep2, state.SuspendedAt);
            Assert.Equal(ep2.AddDays(90), state.PurgeEligibleAt);
            Assert.Equal(OperationalPurgeStatus.Pending, state.Status);
            Assert.Null(state.ConsumedAuthorizationId);
            Assert.Equal(episode2.ExportCompletedAt, state.UpdatedAt);
            Assert.True(state.IsSameEpisode(ep2));
            Assert.False(state.IsSameEpisode(ep1));
        }
    }

    [Fact]
    public async Task MarkExportCompleted_NewEpisode_OnPurged_Throws()
    {
        await _fixture.ResetDatabaseAsync();
        var storeId = await SeedStoreAsync();
        var now = DateTime.UtcNow;
        var suspendedAt = now.AddDays(-91);
        var purgeEligibleAt = now.AddDays(-1);

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        using (tenant.RunAs(storeId, "purge-state-test"))
        {
            var repo = new OperationalPurgeRepository(ctx);
            await repo.EnsurePendingAsync(storeId, suspendedAt, purgeEligibleAt);
            await repo.MarkExportCompletedAsync(
                storeId, suspendedAt, purgeEligibleAt, ActorOid, ActorTid, Guid.NewGuid());
            await repo.ApplyTransitionAsync(storeId, "begin_archiving", null, null, null);
            await repo.ApplyTransitionAsync(storeId, "mark_archived", "ArchiveVerify", "{}", null);
            await repo.ApplyTransitionAsync(storeId, "begin_purging", null, null, null);
            await repo.ApplyTransitionAsync(storeId, "mark_purged", "Complete", "{}", null);

            await Assert.ThrowsAsync<DomainValidationException>(() =>
                repo.MarkExportCompletedAsync(storeId, now, now.AddDays(90), ActorOid, ActorTid, Guid.NewGuid()));

            Assert.Equal(OperationalPurgeStatus.Purged, (await repo.GetPurgeStateAsync(storeId))!.Status);
        }
    }

    [Fact]
    public async Task StatusMachine_ArchiveThenPurge_HappyPath()
    {
        await _fixture.ResetDatabaseAsync();
        var now = DateTime.UtcNow;
        var storeId = await SeedStoreAsync();
        var suspendedAt = now.AddDays(-91);

        StoreOperationalPurgeState state;
        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        using (tenant.RunAs(storeId, "purge-state-test"))
        {
            var repo = new OperationalPurgeRepository(ctx);
            await repo.EnsurePendingAsync(storeId, suspendedAt, now.AddDays(-1));
            await repo.MarkExportCompletedAsync(
                storeId, suspendedAt, now.AddDays(-1), ActorOid, ActorTid, Guid.NewGuid());
            state = await ctx.StoreOperationalPurgeStates.SingleAsync(s => s.StoreId == storeId);
        }

        state.BeginArchiving(now);
        Assert.Equal(OperationalPurgeStatus.Archiving, state.Status);
        state.MarkArchived("ArchiveVerify", "{}", now);
        Assert.Equal(OperationalPurgeStatus.Archived, state.Status);
        state.BeginPurging(now);
        state.MarkPurged("Complete", "{}", now);
        Assert.Equal(OperationalPurgeStatus.Purged, state.Status);
        Assert.True(state.IsAlreadyPurged);
    }

    [Fact]
    public void Audit_Rejects_Empty_Step_Or_Actor()
    {
        Assert.Throws<DomainValidationException>(() =>
            OperationalPurgeStepAudit.Create(Guid.NewGuid(), " ", null, DateTime.UtcNow, "job", Guid.NewGuid(), true, null, true));
        Assert.Throws<DomainValidationException>(() =>
            OperationalPurgeStepAudit.Create(Guid.NewGuid(), "GateCheck", null, DateTime.UtcNow, " ", Guid.NewGuid(), true, null, true));
    }

    private async Task<Guid> SeedStoreAsync()
    {
        var storeId = Guid.NewGuid();
        await new TestDataBuilder()
            .WithStore(storeId, "Purge State Store", "Calle 1", $"ps-{storeId:N}"[..16])
            .SaveAsync(_fixture.ConnectionString);
        return storeId;
    }
}

public class OperationalPurgeAuthorizationTests
    : IClassFixture<PostgreSqlDatabaseFixture<OperationalPurgeAuthorizationTests>>
{
    private readonly PostgreSqlDatabaseFixture<OperationalPurgeAuthorizationTests> _fixture;

    public OperationalPurgeAuthorizationTests(
        PostgreSqlDatabaseFixture<OperationalPurgeAuthorizationTests> fixture) =>
        _fixture = fixture;

    [Fact]
    public async Task Mint_ExpiresAt_IsApprovedAtPlus24h()
    {
        await _fixture.ResetDatabaseAsync();
        var storeId = await SeedStoreAsync();

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        using (tenant.RunAs(storeId, "purge-authorization-test"))
        {
            var repo = new OperationalPurgeRepository(ctx);
            var minted = await MintAsync(ctx, storeId, "decision-A");

            Assert.Equal(minted.ApprovedAt.AddHours(24), minted.ExpiresAt);
            var beforeExpiry = await repo.FindAvailableAuthorizationAsync(storeId, minted.ApprovedAt.AddHours(23));
            Assert.Equal(minted.AuthorizationId, beforeExpiry!.Id);
            Assert.Null(await repo.FindAvailableAuthorizationAsync(storeId, minted.ExpiresAt));
        }
    }

    [Fact]
    public async Task TryConsume_RejectsEmptyRunId_AndLeavesAuthorizationUnconsumed()
    {
        await _fixture.ResetDatabaseAsync();
        var storeId = await SeedStoreAsync();

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        using (tenant.RunAs(storeId, "purge-authorization-test"))
        {
            var repo = new OperationalPurgeRepository(ctx);
            var minted = await MintAsync(ctx, storeId, "empty-run-id");

            await Assert.ThrowsAsync<DomainValidationException>(() =>
                repo.TryConsumeAuthorizationAsync(minted.AuthorizationId, storeId, Guid.Empty, DateTime.UtcNow));

            var row = await ctx.OperationalPurgeAuthorizations.AsNoTracking().SingleAsync(a => a.Id == minted.AuthorizationId);
            Assert.Null(row.ConsumedAt);
            Assert.Null(row.RunId);
        }
    }

    [Fact]
    public async Task TryConsume_IsSingleUse()
    {
        await _fixture.ResetDatabaseAsync();
        var storeId = await SeedStoreAsync();

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        using (tenant.RunAs(storeId, "purge-authorization-test"))
        {
            var repo = new OperationalPurgeRepository(ctx);
            var minted = await MintAsync(ctx, storeId, "once");
            var runId = Guid.NewGuid();

            Assert.True(await repo.TryConsumeAuthorizationAsync(minted.AuthorizationId, storeId, runId, DateTime.UtcNow));
            Assert.False(await repo.TryConsumeAuthorizationAsync(minted.AuthorizationId, storeId, Guid.NewGuid(), DateTime.UtcNow));
            var row = await ctx.OperationalPurgeAuthorizations.AsNoTracking().SingleAsync(a => a.Id == minted.AuthorizationId);
            Assert.Equal(runId, row.RunId);
        }
    }

    private async Task<Guid> SeedStoreAsync()
    {
        var storeId = Guid.NewGuid();
        await new TestDataBuilder()
            .WithStore(storeId, "Purge Authorization Store", "Calle 1", $"pa-{storeId:N}"[..16])
            .SaveAsync(_fixture.ConnectionString);
        return storeId;
    }

    private static async Task<OperationalPurgeAuthorizationMintResult> MintAsync(
        PosDbContext ctx,
        Guid storeId,
        string reason)
    {
        await using var tx = await ctx.Database.BeginTransactionAsync();
        var minted = await new OperationalPurgeRepository(ctx).MintAuthorizationAsync(
            storeId,
            reason,
            Guid.NewGuid().ToString(),
            "purge-authorization-test",
            null,
            null,
            null,
            Guid.NewGuid());
        await tx.CommitAsync();
        return minted;
    }
}
