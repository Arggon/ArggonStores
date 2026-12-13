using ArggonStores.Application.Retention;
using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Domain.Exceptions;
using ArggonStores.Infrastructure.Data;
using ArggonStores.Infrastructure.Retention;
using ArggonStores.Infrastructure.Tenancy;
using ArggonStores.Tests.Common;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArggonStores.Tests.Domain;

public class OperationalPurgeStateAndRetainUntilTests
{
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
    public void MarkExportCompleted_IsIdempotent_KeepsFirstTimestamp()
    {
        var storeId = Guid.NewGuid();
        var first = new DateTime(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);
        var second = first.AddHours(3);
        var state = StoreOperationalPurgeState.CreatePending(
            storeId, first.AddDays(-91), first.AddDays(-1), first);
        state.MarkExportCompleted(first, first);
        state.MarkExportCompleted(second, second);
        Assert.Equal(first, state.ExportCompletedAt);
        Assert.Equal(first, state.UpdatedAt);
    }


    [Fact]
    public void RearmForNewEpisode_ClearsExportAndResetsPending()
    {
        var storeId = Guid.NewGuid();
        var ep1 = new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc);
        var exportAt = ep1.AddDays(5);
        var ep2 = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        var now = ep2.AddHours(1);
        var state = StoreOperationalPurgeState.CreatePending(storeId, ep1, ep1.AddDays(90), ep1);
        state.MarkExportCompleted(exportAt, exportAt);
        Assert.NotNull(state.ExportCompletedAt);

        state.RearmForNewEpisode(ep2, ep2.AddDays(90), now);
        Assert.Null(state.ExportCompletedAt);
        Assert.Equal(ep2, state.SuspendedAt);
        Assert.Equal(ep2.AddDays(90), state.PurgeEligibleAt);
        Assert.Equal(OperationalPurgeStatus.Pending, state.Status);
        Assert.Null(state.ConsumedAuthorizationId);
        Assert.Equal(now, state.UpdatedAt);
        Assert.True(state.IsSameEpisode(ep2));
        Assert.False(state.IsSameEpisode(ep1));
    }

    [Fact]
    public void RearmForNewEpisode_OnPurged_Throws()
    {
        var now = DateTime.UtcNow;
        var state = StoreOperationalPurgeState.CreatePending(Guid.NewGuid(), now.AddDays(-91), now.AddDays(-1), now);
        state.MarkExportCompleted(now, now);
        state.BeginArchiving(now);
        state.MarkArchived("ArchiveVerify", "{}", now);
        state.BeginPurging(now);
        state.MarkPurged("Complete", "{}", now);
        Assert.Throws<DomainValidationException>(() =>
            state.RearmForNewEpisode(now, now.AddDays(90), now));
    }

    [Fact]
    public void StatusMachine_ArchiveThenPurge_HappyPath()
    {
        var now = DateTime.UtcNow;
        var storeId = Guid.NewGuid();
        var state = StoreOperationalPurgeState.CreatePending(storeId, now.AddDays(-91), now.AddDays(-1), now);
        state.MarkExportCompleted(now, now);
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
    public async Task Consume_IsSingleUse()
    {
        await _fixture.ResetDatabaseAsync();
        var storeId = await SeedStoreAsync();

        var tenant = new TenantContext(NullLogger<TenantContext>.Instance);
        await using var ctx = _fixture.CreateContext(tenant);
        using (tenant.RunAs(storeId, "purge-authorization-test"))
        {
            var repo = new OperationalPurgeRepository(ctx);
            await MintAsync(ctx, storeId, "once");
            var auth = await repo.FindAvailableAuthorizationAsync(storeId, DateTime.UtcNow);
            var runId = Guid.NewGuid();
            auth!.Consume(runId, auth.ApprovedAt.AddMinutes(1));
            Assert.Equal(runId, auth.RunId);
            Assert.Throws<DomainValidationException>(() => auth.Consume(Guid.NewGuid(), auth.ApprovedAt.AddMinutes(2)));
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
