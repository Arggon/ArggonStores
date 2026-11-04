using ArggonStores.Application.Billing.Constancia;
using ArggonStores.Domain.Entities;
using ArggonStores.Infrastructure.Repositories;
using ArggonStores.Tests.Common;

namespace ArggonStores.Tests.Repositories;

/// <summary>
/// QA MEDIUM (#1180): ListFailedForRetryAsync must exclude exhausted bases in SQL before LIMIT
/// so older Failed rows of dead acuses cannot crowd out live retries.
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
}
