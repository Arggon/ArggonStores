using ArggonStores.Application.Billing.Constancia;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Tests.Common;
using Npgsql;

namespace ArggonStores.Tests.Repositories;

/// <summary>
/// QA MEDIUM (#1180): ListFailedForRetryAsync must pick newest-per-base across all statuses
/// before LIMIT, so exhausted / recovered / Unknown-newest leftovers cannot crowd out live retries.
/// </summary>
public class EmailSendRecordRepositoryPostgreSqlTests
    : IClassFixture<PostgreSqlDatabaseFixture<EmailSendRecordRepositoryPostgreSqlTests>>
{
    private readonly PostgreSqlDatabaseFixture<EmailSendRecordRepositoryPostgreSqlTests> _fixture;

    public EmailSendRecordRepositoryPostgreSqlTests(
        PostgreSqlDatabaseFixture<EmailSendRecordRepositoryPostgreSqlTests> fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task ListFailedForRetryAsync_150ExhaustedPlusOneLive_StillReturnsLive()
    {
        await _fixture.ResetDatabaseAsync();

        var storeId = Guid.Parse("e856f528-1180-4a00-9a00-000000000001");
        var now = DateTime.Parse("2026-11-04T15:00:00Z").ToUniversalTime();

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(
                storeId, "Acuse Exhaust Store", "1 Test St",
                null, null, null, null, null, null, "acuse-exh-1180", now));

            // 150 exhausted bases: older Failed leftovers + newest marked retries-exhausted.
            for (var i = 0; i < 150; i++)
            {
                var bas = $"acuse:TRAMITE-EXH-{i:D3}:Baja";
                seed.EmailSendRecords.Add(EmailSendRecord.Create(
                    storeId,
                    bas,
                    AcuseEmailTemplates.MessageType,
                    "a***@e***.com",
                    EmailSendRecord.StatusFailed,
                    now.AddMinutes(-30 - i),
                    errorCode: "acs-failed"));
                seed.EmailSendRecords.Add(EmailSendRecord.Create(
                    storeId,
                    $"{bas}:retry-1",
                    AcuseEmailTemplates.MessageType,
                    "a***@e***.com",
                    EmailSendRecord.StatusFailed,
                    now.AddMinutes(-20 - i),
                    errorCode: "acs-failed"));
                seed.EmailSendRecords.Add(EmailSendRecord.Create(
                    storeId,
                    $"{bas}:retry-5",
                    AcuseEmailTemplates.MessageType,
                    "a***@e***.com",
                    EmailSendRecord.StatusFailed,
                    now.AddMinutes(-10 - i),
                    errorCode: EmailConstanciaDelivery.ErrorRetriesExhausted));
            }

            // One live Failed acuse that must still be retried under take=100.
            seed.EmailSendRecords.Add(EmailSendRecord.Create(
                storeId,
                "acuse:TRAMITE-LIVE-001:Baja",
                AcuseEmailTemplates.MessageType,
                "l***@e***.com",
                EmailSendRecord.StatusFailed,
                now.AddMinutes(-1),
                errorCode: "acs-failed"));

            await seed.SaveChangesAsync();
        }

        await using var context = _fixture.CreateContext();
        var repo = new EmailSendRecordRepository(context);

        var listed = await repo.ListFailedForRetryAsync(
            AcuseEmailTemplates.MessageType,
            notBeforeUtc: now.AddDays(-1),
            take: 100);

        Assert.Contains(listed, r => r.IdempotencyKey == "acuse:TRAMITE-LIVE-001:Baja");
        Assert.DoesNotContain(listed, r =>
            r.ErrorCode == EmailConstanciaDelivery.ErrorRetriesExhausted);
        Assert.DoesNotContain(listed, r =>
            r.IdempotencyKey.StartsWith("acuse:TRAMITE-EXH-", StringComparison.Ordinal));
        Assert.Single(listed);
    }

    [Fact]
    public async Task ListFailedForRetryAsync_100RecoveredPlusOneOlderLive_StillReturnsLive()
    {
        // QA MEDIUM r6: Failed first attempt + Succeeded :retry-1 must not keep listing the
        // leftover Failed row (it filled take=100 and starved the live acuse forever).
        await _fixture.ResetDatabaseAsync();

        var storeId = Guid.Parse("e856f528-1180-4a00-9a00-000000000002");
        var now = DateTime.Parse("2026-11-04T18:00:00Z").ToUniversalTime();

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(
                storeId, "Acuse Recovered Store", "2 Test St",
                null, null, null, null, null, null, "acuse-rec-1180", now));

            // Live failed acuse is older than the recovered pile.
            seed.EmailSendRecords.Add(EmailSendRecord.Create(
                storeId,
                "acuse:TRAMITE-LIVE-REC:Baja",
                AcuseEmailTemplates.MessageType,
                "l***@e***.com",
                EmailSendRecord.StatusFailed,
                now.AddHours(-6),
                errorCode: "acs-failed"));

            for (var i = 0; i < 100; i++)
            {
                var bas = $"acuse:TRAMITE-REC-{i:D3}:Baja";
                seed.EmailSendRecords.Add(EmailSendRecord.Create(
                    storeId,
                    bas,
                    AcuseEmailTemplates.MessageType,
                    "r***@e***.com",
                    EmailSendRecord.StatusFailed,
                    now.AddMinutes(-90 - i),
                    errorCode: "acs-failed"));
                seed.EmailSendRecords.Add(EmailSendRecord.Create(
                    storeId,
                    $"{bas}:retry-1",
                    AcuseEmailTemplates.MessageType,
                    "r***@e***.com",
                    EmailSendRecord.StatusSucceeded,
                    now.AddMinutes(-i),
                    providerMessageId: $"op-rec-{i:D3}"));
            }

            await seed.SaveChangesAsync();
        }

        await using var context = _fixture.CreateContext();
        var repo = new EmailSendRecordRepository(context);

        var listed = await repo.ListFailedForRetryAsync(
            AcuseEmailTemplates.MessageType,
            notBeforeUtc: now.AddDays(-1),
            take: 100);

        Assert.Contains(listed, r => r.IdempotencyKey == "acuse:TRAMITE-LIVE-REC:Baja");
        Assert.DoesNotContain(listed, r =>
            r.IdempotencyKey.StartsWith("acuse:TRAMITE-REC-", StringComparison.Ordinal));
        Assert.DoesNotContain(listed, r => r.Status == EmailSendRecord.StatusSucceeded);
        Assert.Single(listed);
    }

    [Fact]
    public async Task ListFailedForRetryAsync_BoundedByRetryWindow_ExcludesExpiredNewest()
    {
        // #1184 blocker 8: the inner DISTINCT scan is bounded by notBeforeUtc. A base whose newest
        // row predates the 24h window cannot be retried by the caller, so it must not be scanned
        // into the DISTINCT set (that was the unbounded full-history sort); live bases stay.
        await _fixture.ResetDatabaseAsync();

        var storeId = Guid.Parse("e856f528-1180-4a00-9a00-000000000004");
        var now = DateTime.Parse("2026-11-04T20:00:00Z").ToUniversalTime();

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(
                storeId, "Acuse Window Store", "4 Test St",
                null, null, null, null, null, null, "acuse-win-1180", now));

            // Expired base: failed first attempt and its newest retry are both outside the window.
            seed.EmailSendRecords.Add(EmailSendRecord.Create(
                storeId, "acuse:TRAMITE-EXPIRED:Baja", AcuseEmailTemplates.MessageType,
                "x***@e***.com", EmailSendRecord.StatusFailed, now.AddHours(-40), errorCode: "acs-failed"));
            seed.EmailSendRecords.Add(EmailSendRecord.Create(
                storeId, "acuse:TRAMITE-EXPIRED:Baja:retry-1", AcuseEmailTemplates.MessageType,
                "x***@e***.com", EmailSendRecord.StatusFailed, now.AddHours(-30), errorCode: "acs-failed"));

            // Live base inside the window.
            seed.EmailSendRecords.Add(EmailSendRecord.Create(
                storeId, "acuse:TRAMITE-WINDOW-LIVE:Baja", AcuseEmailTemplates.MessageType,
                "w***@e***.com", EmailSendRecord.StatusFailed, now.AddHours(-2), errorCode: "acs-failed"));

            await seed.SaveChangesAsync();
        }

        await using var context = _fixture.CreateContext();
        var repo = new EmailSendRecordRepository(context);

        var listed = await repo.ListFailedForRetryAsync(
            AcuseEmailTemplates.MessageType,
            notBeforeUtc: now.AddHours(-24),
            take: 100);

        Assert.Contains(listed, r => r.IdempotencyKey == "acuse:TRAMITE-WINDOW-LIVE:Baja");
        Assert.DoesNotContain(listed, r =>
            r.IdempotencyKey.StartsWith("acuse:TRAMITE-EXPIRED", StringComparison.Ordinal));
        Assert.Single(listed);
    }

    [Fact]
    public async Task ListFailedForRetryAsync_QueryPlan_UsesRetryWindowIndex()
    {
        // #1184 blocker 8: the bounded scan must be backed by IX_EmailSendRecords_RetryWindow and
        // the planner must be able to use it (EXPLAIN evidence with seq scans disabled).
        await _fixture.ResetDatabaseAsync();

        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT count(*) FROM pg_indexes
            WHERE schemaname = 'public' AND tablename = 'EmailSendRecords'
              AND indexname = 'IX_EmailSendRecords_RetryWindow';
            """, conn))
        {
            Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        await using (var cmd = new NpgsqlCommand("SET enable_seqscan = off;", conn))
        {
            await cmd.ExecuteNonQueryAsync();
        }

        await using var explain = new NpgsqlCommand("""
            EXPLAIN (FORMAT TEXT)
            SELECT e."Id", e."StoreId", e."IdempotencyKey", e."MessageType", e."MaskedTo",
                   e."Status", e."ProviderMessageId", e."ErrorCode", e."CreatedAt", e."UpdatedAt"
            FROM (
                SELECT DISTINCT ON ("StoreId", regexp_replace("IdempotencyKey", ':retry-[0-9]+$', ''))
                       "Id", "StoreId", "IdempotencyKey", "MessageType", "MaskedTo",
                       "Status", "ProviderMessageId", "ErrorCode", "CreatedAt", "UpdatedAt"
                FROM "EmailSendRecords"
                WHERE "MessageType" = @messageType
                  AND "CreatedAt" >= @since
                ORDER BY "StoreId",
                         regexp_replace("IdempotencyKey", ':retry-[0-9]+$', ''),
                         "CreatedAt" DESC,
                         "Id" DESC
            ) e
            WHERE e."Status" = @failed
              AND (e."ErrorCode" IS NULL OR e."ErrorCode" <> @noEmail)
              AND e."ErrorCode" IS DISTINCT FROM @exhausted
            ORDER BY e."CreatedAt" DESC, e."Id" DESC
            LIMIT @take;
            """, conn);
        explain.Parameters.AddWithValue("messageType", AcuseEmailTemplates.MessageType);
        explain.Parameters.AddWithValue("since", DateTime.UtcNow.AddHours(-24));
        explain.Parameters.AddWithValue("failed", EmailSendRecord.StatusFailed);
        explain.Parameters.AddWithValue("noEmail", "no-email");
        explain.Parameters.AddWithValue("exhausted", EmailConstanciaDelivery.ErrorRetriesExhausted);
        explain.Parameters.AddWithValue("take", 100);

        var planLines = new List<string>();
        await using (var reader = await explain.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
                planLines.Add(reader.GetString(0));
        }

        var plan = string.Join("\n", planLines);
        Assert.Contains("IX_EmailSendRecords_RetryWindow", plan, StringComparison.Ordinal);
        Assert.DoesNotContain("Seq Scan on \"EmailSendRecords\"", plan, StringComparison.Ordinal);

        // The window predicate must be part of the index condition (range seek), not a post-filter.
        var indexCond = planLines.FirstOrDefault(l => l.Contains("Index Cond", StringComparison.Ordinal));
        Assert.NotNull(indexCond);
        Assert.Contains("CreatedAt", indexCond!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListFailedForRetryAsync_WhenNewestIsUnknown_DoesNotListOlderFailed()
    {
        // Reviewer low / QA r6: Unknown (or Succeeded) newest must drop the base — DISTINCT
        // over Failed-only would keep returning the older Failed attempt.
        await _fixture.ResetDatabaseAsync();

        var storeId = Guid.Parse("e856f528-1180-4a00-9a00-000000000003");
        var now = DateTime.Parse("2026-11-04T19:00:00Z").ToUniversalTime();

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(
                storeId, "Acuse Unknown Store", "3 Test St",
                null, null, null, null, null, null, "acuse-unk-1180", now));

            var bas = "acuse:TRAMITE-UNK-001:Baja";
            seed.EmailSendRecords.Add(EmailSendRecord.Create(
                storeId,
                bas,
                AcuseEmailTemplates.MessageType,
                "u***@e***.com",
                EmailSendRecord.StatusFailed,
                now.AddMinutes(-30),
                errorCode: "acs-failed"));
            seed.EmailSendRecords.Add(EmailSendRecord.Create(
                storeId,
                $"{bas}:retry-1",
                AcuseEmailTemplates.MessageType,
                "u***@e***.com",
                EmailSendRecord.StatusUnknown,
                now.AddMinutes(-5),
                providerMessageId: "op-unk-001"));

            // Control: a live Failed with no newer row must still appear.
            seed.EmailSendRecords.Add(EmailSendRecord.Create(
                storeId,
                "acuse:TRAMITE-LIVE-UNK:Baja",
                AcuseEmailTemplates.MessageType,
                "l***@e***.com",
                EmailSendRecord.StatusFailed,
                now.AddMinutes(-1),
                errorCode: "acs-failed"));

            await seed.SaveChangesAsync();
        }

        await using var context = _fixture.CreateContext();
        var repo = new EmailSendRecordRepository(context);

        var listed = await repo.ListFailedForRetryAsync(
            AcuseEmailTemplates.MessageType,
            notBeforeUtc: now.AddDays(-1),
            take: 100);

        Assert.DoesNotContain(listed, r =>
            r.IdempotencyKey.StartsWith("acuse:TRAMITE-UNK-001", StringComparison.Ordinal));
        Assert.DoesNotContain(listed, r => r.Status == EmailSendRecord.StatusUnknown);
        Assert.Contains(listed, r => r.IdempotencyKey == "acuse:TRAMITE-LIVE-UNK:Baja");
        Assert.Single(listed);
    }

    [Fact]
    public async Task ListStaleUnknownWithOperationIdAsync_BoundsWindow_ExcludesTooOldAndTooNew()
    {
        // Security P3 / Reviewer L-b: only [notBefore, olderThan) so the same Unknown
        // rows are not re-alerted forever once they age past the floor.
        await _fixture.ResetDatabaseAsync();

        var storeId = Guid.Parse("e856f528-1180-4a00-9a00-000000000120");
        var now = DateTime.Parse("2026-11-09T18:00:00Z").ToUniversalTime();
        var olderThan = now.AddHours(-24);
        var notBefore = now.AddHours(-48);

        await using (var seed = _fixture.CreateContext())
        {
            seed.Stores.Add(new Store(
                storeId, "Stale Unknown Store", "120 Test St",
                null, null, null, null, null, null, "stale-unk-1204", now));

            seed.EmailSendRecords.Add(EmailSendRecord.Create(
                storeId, "acuse:TRAMITE-OLD:Baja", AcuseEmailTemplates.MessageType,
                "a***@e.com", EmailSendRecord.StatusUnknown, notBefore.AddHours(-1),
                providerMessageId: "op-old"));
            seed.EmailSendRecords.Add(EmailSendRecord.Create(
                storeId, "acuse:TRAMITE-IN:Baja", AcuseEmailTemplates.MessageType,
                "a***@e.com", EmailSendRecord.StatusUnknown, notBefore.AddHours(1),
                providerMessageId: "op-in"));
            seed.EmailSendRecords.Add(EmailSendRecord.Create(
                storeId, "acuse:TRAMITE-NEW:Baja", AcuseEmailTemplates.MessageType,
                "a***@e.com", EmailSendRecord.StatusUnknown, olderThan.AddHours(1),
                providerMessageId: "op-new"));
            await seed.SaveChangesAsync();
        }

        await using var context = _fixture.CreateContext();
        var repo = new EmailSendRecordRepository(context);
        var listed = await repo.ListStaleUnknownWithOperationIdAsync(
            AcuseEmailTemplates.MessageType,
            olderThanUtc: olderThan,
            notBeforeUtc: notBefore,
            take: 100);

        Assert.Single(listed);
        Assert.Equal("acuse:TRAMITE-IN:Baja", listed[0].IdempotencyKey);
    }
}
