using ArggonStores.Application.Billing.Constancia;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Tests.Common;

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
}
