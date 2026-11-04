using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

/// <summary>
/// Cheap DB-level coverage for #745 B2 retention triggers / CHECK / DEFINER (Architect M1/M3, QA 2–3).
/// </summary>
public class SubscriptionConstanciaRetention745B2MigrationTests
    : IClassFixture<PostgreSqlDatabaseFixture<SubscriptionConstanciaRetention745B2MigrationTests>>
{
    private readonly PostgreSqlDatabaseFixture<SubscriptionConstanciaRetention745B2MigrationTests> _fixture;

    public SubscriptionConstanciaRetention745B2MigrationTests(
        PostgreSqlDatabaseFixture<SubscriptionConstanciaRetention745B2MigrationTests> fixture) =>
        _fixture = fixture;

    [Fact]
    public async Task TriggersCheckAndDefiner_Exist()
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT COUNT(*) FROM pg_trigger
            WHERE NOT tgisinternal AND tgname IN (
                'trg_subscription_constancia_retention_freeze',
                'trg_subscription_constancia_retention_delete_guard',
                'trg_subscription_constancia_retention_block_truncate',
                'trg_subscription_constancia_retention_audit');
            """,
            conn))
        {
            Assert.Equal(4L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT pg_get_constraintdef(c.oid)
            FROM pg_constraint c
            JOIN pg_class t ON t.oid = c.conrelid
            WHERE t.relname = 'SubscriptionConstancias'
              AND c.conname = 'CK_SubscriptionConstancias_RetainUntil_GeCreatedArt';
            """,
            conn))
        {
            var def = (string?)await cmd.ExecuteScalarAsync();
            Assert.NotNull(def);
            Assert.Contains("5 years", def, StringComparison.OrdinalIgnoreCase);
        }

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT COUNT(*) FROM pg_proc p
            WHERE p.pronamespace = 'public'::regnamespace
              AND p.proname = 'subscription_constancia_release_legal_hold'
              AND p.prosecdef;
            """,
            conn))
        {
            Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync())!);
        }
    }

    [Fact]
    public async Task DeleteTruncateHoldAuditAndFiveYearCheck_Behave()
    {
        await _fixture.ResetDatabaseAsync();
        await EnsurePlanAsync();

        var now = DateTime.Parse("2026-11-04T15:00:00Z").ToUniversalTime();
        var storeId = Guid.Parse("745b2000-0000-4000-8000-000000000001");

        Guid liveId;
        Guid expiredId;
        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(
                storeId, "Ret745", "Addr", null, null, null, null, null, null, "ret745-1", now));
            await seed.SaveChangesAsync();

            var sub = StoreSubscription.CreateTrial(storeId, now.AddDays(-20), SubscriptionPlan.SeedIds.B0);
            sub.ActivateFromTrialWithPeriod(now.AddDays(-19), now.AddDays(-19), now.AddDays(-19).AddMonths(1));
            sub.CancelByBaja(now);
            seed.StoreSubscriptions.Add(sub);
            await seed.SaveChangesAsync();

            var reqLive = SubscriptionCancellationRequest.Create(
                storeId, sub.Id, SubscriptionCancelReasons.Baja, "TRAMITE-745-LIVE", now, null, null, null);
            var reqExp = SubscriptionCancellationRequest.Create(
                storeId, sub.Id, SubscriptionCancelReasons.Baja, "TRAMITE-745-EXP", now, null, null, null);
            seed.SubscriptionCancellationRequests.AddRange(reqLive, reqExp);
            await seed.SaveChangesAsync();

            var live = SubscriptionConstancia.Create(
                storeId, sub.Id, reqLive.Id, SubscriptionCancelReasons.Baja, reqLive.TramiteId,
                requestedAtUtc: now,
                contentBody: "templateKey=" + SubscriptionConstancia.PlaceholderTemplateKey + "\ntramiteId=LIVE",
                templateKey: SubscriptionConstancia.PlaceholderTemplateKey,
                createdAtUtc: now);
            var expired = SubscriptionConstancia.Create(
                storeId, sub.Id, reqExp.Id, SubscriptionCancelReasons.Baja, reqExp.TramiteId,
                requestedAtUtc: now.AddYears(-6),
                contentBody: "templateKey=" + SubscriptionConstancia.PlaceholderTemplateKey + "\ntramiteId=EXP",
                templateKey: SubscriptionConstancia.PlaceholderTemplateKey,
                createdAtUtc: now.AddYears(-6));
            seed.SubscriptionConstancias.AddRange(live, expired);
            await seed.SaveChangesAsync();
            liveId = live.Id;
            expiredId = expired.Id;
        }

        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();

        // Force expired row's RetainUntil into the past (domain stamped +5y from CreatedAt which is still future-relative to "today" if CreatedAt is -6y: -6+5=-1y → past). Verify.
        await using (var cmd = new NpgsqlCommand(
            """SELECT "RetainUntil" <= CURRENT_DATE FROM "SubscriptionConstancias" WHERE "Id" = @id;""",
            conn))
        {
            cmd.Parameters.AddWithValue("id", expiredId);
            Assert.True((bool)(await cmd.ExecuteScalarAsync())!);
        }

        // Future RetainUntil → DELETE blocked.
        await using (var cmd = new NpgsqlCommand(
            """DELETE FROM "SubscriptionConstancias" WHERE "Id" = @id;""", conn))
        {
            cmd.Parameters.AddWithValue("id", liveId);
            var ex = await Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteNonQueryAsync());
            Assert.Contains("DELETE blocked", ex.MessageText, StringComparison.OrdinalIgnoreCase);
        }

        // TRUNCATE always blocked.
        await using (var cmd = new NpgsqlCommand("""TRUNCATE "SubscriptionConstancias";""", conn))
        {
            var ex = await Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteNonQueryAsync());
            Assert.Contains("TRUNCATE", ex.MessageText, StringComparison.OrdinalIgnoreCase);
        }

        // CHECK +5y on INSERT: RetainUntil = ART(CreatedAt) only.
        await using (var cmd = new NpgsqlCommand(
            """
            INSERT INTO "SubscriptionConstancias" (
                "Id", "StoreId", "StoreSubscriptionId", "CancellationRequestId",
                "Kind", "TramiteId", "RequestedAt", "DueByAt", "Channel", "DeliveryStatus",
                "ContentBody", "TemplateKey", "CreatedAt", "DecidedAt", "EffectiveAt",
                "RetainUntil", "LegalHold")
            SELECT
                gen_random_uuid(), c."StoreId", c."StoreSubscriptionId", gen_random_uuid(),
                c."Kind", 'TRAMITE-745-CHK', c."RequestedAt", c."DueByAt", c."Channel", c."DeliveryStatus",
                c."ContentBody", c."TemplateKey", c."CreatedAt", c."DecidedAt", c."EffectiveAt",
                ((c."CreatedAt" AT TIME ZONE 'America/Argentina/Buenos_Aires')::date), FALSE
            FROM "SubscriptionConstancias" c WHERE c."Id" = @id;
            """,
            conn))
        {
            cmd.Parameters.AddWithValue("id", liveId);
            var ex = await Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteNonQueryAsync());
            // FK on CancellationRequestId may fire first; use a real cancel id below if so.
            Assert.True(
                ex.SqlState is "23514" or "23503",
                $"expected check or fk, got {ex.SqlState}: {ex.MessageText}");
        }

        // Proper CHECK test with a real cancel row and RetainUntil below +5y floor.
        var chkCancelId = Guid.NewGuid();
        await using (var cmd = new NpgsqlCommand(
            """
            INSERT INTO "SubscriptionCancellationRequests" (
                "Id", "StoreId", "StoreSubscriptionId", "Kind", "TramiteId",
                "RequestedByUserId", "RequestedAt", "HandledAt", "HandlingDeadlineAt",
                "Note", "MpPreapprovalId")
            SELECT @cid, c."StoreId", c."StoreSubscriptionId", c."Kind", 'TRAMITE-745-CHK',
                   NULL, c."RequestedAt", c."RequestedAt", c."RequestedAt" + INTERVAL '72 hours',
                   NULL, NULL
            FROM "SubscriptionConstancias" c WHERE c."Id" = @id;
            """,
            conn))
        {
            cmd.Parameters.AddWithValue("cid", chkCancelId);
            cmd.Parameters.AddWithValue("id", liveId);
            await cmd.ExecuteNonQueryAsync();
        }

        await using (var cmd = new NpgsqlCommand(
            """
            INSERT INTO "SubscriptionConstancias" (
                "Id", "StoreId", "StoreSubscriptionId", "CancellationRequestId",
                "Kind", "TramiteId", "RequestedAt", "DueByAt", "Channel", "DeliveryStatus",
                "ContentBody", "TemplateKey", "CreatedAt", "DecidedAt", "EffectiveAt",
                "RetainUntil", "LegalHold")
            SELECT
                gen_random_uuid(), c."StoreId", c."StoreSubscriptionId", @cid,
                c."Kind", 'TRAMITE-745-CHK', c."RequestedAt", c."DueByAt", c."Channel", c."DeliveryStatus",
                c."ContentBody", c."TemplateKey", c."CreatedAt", c."DecidedAt", c."EffectiveAt",
                ((c."CreatedAt" AT TIME ZONE 'America/Argentina/Buenos_Aires')::date), FALSE
            FROM "SubscriptionConstancias" c WHERE c."Id" = @id;
            """,
            conn))
        {
            cmd.Parameters.AddWithValue("cid", chkCancelId);
            cmd.Parameters.AddWithValue("id", liveId);
            var ex = await Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteNonQueryAsync());
            Assert.Equal("23514", ex.SqlState);
        }

        // LegalHold set audits; plain clear blocked; DEFINER clears + audits.
        await using (var cmd = new NpgsqlCommand(
            """UPDATE "SubscriptionConstancias" SET "LegalHold" = TRUE WHERE "Id" = @id;""", conn))
        {
            cmd.Parameters.AddWithValue("id", liveId);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        }

        await using (var cmd = new NpgsqlCommand(
            """UPDATE "SubscriptionConstancias" SET "LegalHold" = FALSE WHERE "Id" = @id;""", conn))
        {
            cmd.Parameters.AddWithValue("id", liveId);
            var ex = await Assert.ThrowsAsync<PostgresException>(async () => await cmd.ExecuteNonQueryAsync());
            Assert.Contains("release_legal_hold", ex.MessageText, StringComparison.OrdinalIgnoreCase);
        }

        await using (var cmd = new NpgsqlCommand(
            """SELECT public.subscription_constancia_release_legal_hold(@id, 'qa-clear', NULL);""", conn))
        {
            cmd.Parameters.AddWithValue("id", liveId);
            await cmd.ExecuteNonQueryAsync();
        }

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT COUNT(*) FILTER (WHERE "Action" = 'SetHold'),
                   COUNT(*) FILTER (WHERE "Action" = 'ClearHold' AND "Reason" = 'qa-clear')
            FROM "SubscriptionConstanciaRetentionEvents"
            WHERE "ConstanciaId" = @id;
            """,
            conn))
        {
            cmd.Parameters.AddWithValue("id", liveId);
            await using var r = await cmd.ExecuteReaderAsync();
            Assert.True(await r.ReadAsync());
            Assert.Equal(1L, r.GetInt64(0));
            Assert.Equal(1L, r.GetInt64(1));
        }

        // Expired + no hold → DELETE allowed.
        await using (var cmd = new NpgsqlCommand(
            """DELETE FROM "SubscriptionConstancias" WHERE "Id" = @id;""", conn))
        {
            cmd.Parameters.AddWithValue("id", expiredId);
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        }
    }

    private async Task EnsurePlanAsync()
    {
        await using var context = _fixture.CreateContext();
        if (await context.SubscriptionPlans.AnyAsync(p => p.Id == SubscriptionPlan.SeedIds.B0))
            return;
        context.SubscriptionPlans.Add(SubscriptionPlan.Create(
            SubscriptionPlan.SeedIds.B0,
            "B0",
            "Emprendedor",
            19999.00m,
            0m,
            1_500_001m,
            isSelfServe: true,
            DateTime.UtcNow));
        await context.SaveChangesAsync();
    }
}
