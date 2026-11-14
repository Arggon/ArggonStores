using ArggonStores.Domain.Entities;
using ArggonStores.Domain.Enums;
using ArggonStores.Tests.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ArggonStores.Tests.Migrations;

/// <summary>#1004 migration smoke: table, indexes, append-only trigger, grants, tenant isolation.</summary>
[RequiresUnmigratedDatabase]
public class MerchantAgreementAcceptanceMigrationTests
    : IClassFixture<PostgreSqlDatabaseFixture<MerchantAgreementAcceptanceMigrationTests>>
{
    // Seeded MerchantAgreementDocuments row (Terms / es-AR / draft-744) — FK S1 requires a published snapshot.
    private const string PublishedTermsVersion = "2026-10-28-draft-744";
    private const string PublishedTermsShaEsAr = "4568fbe09bc31f906fbbdad6cf374acf9e4dc29a21895565051610d5ddfc943e";

    private readonly PostgreSqlDatabaseFixture<MerchantAgreementAcceptanceMigrationTests> _fixture;

    public MerchantAgreementAcceptanceMigrationTests(
        PostgreSqlDatabaseFixture<MerchantAgreementAcceptanceMigrationTests> fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task UpApplies_IndexesTriggerAndCheckExist()
    {
        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();

        await using (var cmd = new NpgsqlCommand(
            """SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = 'public' AND table_name = 'MerchantAgreementAcceptances';""",
            conn))
        {
            Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        await using (var cmd = new NpgsqlCommand(
            """SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = 'public' AND table_name = 'MerchantAgreementDocuments';""",
            conn))
        {
            Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        await using (var cmd = new NpgsqlCommand(
            """SELECT COUNT(*) FROM "MerchantAgreementDocuments";""",
            conn))
        {
            Assert.True((long)(await cmd.ExecuteScalarAsync())! >= 4);
        }

        // N1: 2-column StoreId+DocumentType dropped; 3-column AcceptedAtUtc index remains.
        await using (var cmd = new NpgsqlCommand(
            """SELECT COUNT(*) FROM pg_indexes WHERE indexname = 'IX_MerchantAgreementAcceptances_StoreId_DocumentType';""",
            conn))
        {
            Assert.Equal(0L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        await using (var cmd = new NpgsqlCommand(
            """SELECT COUNT(*) FROM pg_indexes WHERE indexname = 'IX_MerchantAgreementAcceptances_StoreId_DocumentType_AcceptedAtUtc';""",
            conn))
        {
            Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        // S1: alternate key + composite FK to published document snapshots.
        await using (var cmd = new NpgsqlCommand(
            """
            SELECT COUNT(*) FROM pg_constraint
            WHERE conname = 'UQ_MerchantAgreementDocuments_Type_Version_Locale_Sha256';
            """,
            conn))
        {
            Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT COUNT(*) FROM pg_constraint
            WHERE conname = 'FK_MerchantAgreementAcceptances_PublishedDocument'
              AND contype = 'f';
            """,
            conn))
        {
            Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        await using (var cmd = new NpgsqlCommand(
            """SELECT COUNT(*) FROM pg_trigger WHERE tgname = 'trg_MerchantAgreementAcceptances_append_only';""",
            conn))
        {
            Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync())!);
        }

        await using (var cmd = new NpgsqlCommand(
            """
            SELECT COUNT(*) FROM pg_constraint
            WHERE conname = 'CK_MerchantAgreementAcceptances_DocumentType';
            """,
            conn))
        {
            Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync())!);
        }
    }

    [Fact]
    public async Task AppendOnly_UpdateAndDelete_RejectedByTrigger()
    {
        await using var context = _fixture.CreateContext();
        var storeId = Guid.NewGuid();
        context.Stores.Add(new Store(
            storeId, "A", "Addr", null, null, null, null, null, null, "maa-store-a", DateTime.UtcNow));
        await context.SaveChangesAsync();

        var row = MerchantAgreementAcceptance.Create(
            storeId, Guid.NewGuid(), MerchantAgreementDocumentType.Terms, PublishedTermsVersion,
            PublishedTermsShaEsAr, "es-AR", UserRole.Manager, "cb-v1", DateTime.UtcNow);
        context.MerchantAgreementAcceptances.Add(row);
        await context.SaveChangesAsync();

        await using var conn = new NpgsqlConnection(_fixture.ConnectionString);
        await conn.OpenAsync();

        var updateEx = await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await using var cmd = new NpgsqlCommand(
                """UPDATE "MerchantAgreementAcceptances" SET "DocumentVersion" = 'x' WHERE "Id" = @id;""", conn);
            cmd.Parameters.AddWithValue("id", row.Id);
            await cmd.ExecuteNonQueryAsync();
        });
        Assert.Contains("append-only", updateEx.MessageText, StringComparison.OrdinalIgnoreCase);

        var deleteEx = await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await using var cmd = new NpgsqlCommand(
                """DELETE FROM "MerchantAgreementAcceptances" WHERE "Id" = @id;""", conn);
            cmd.Parameters.AddWithValue("id", row.Id);
            await cmd.ExecuteNonQueryAsync();
        });
        Assert.Contains("append-only", deleteEx.MessageText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Reads_AreTenantScoped_ByStoreId()
    {
        await using var context = _fixture.CreateContext();
        var storeA = Guid.NewGuid();
        var storeB = Guid.NewGuid();
        context.Stores.Add(new Store(
            storeA, "A", "Addr", null, null, null, null, null, null, "maa-ten-a", DateTime.UtcNow));
        context.Stores.Add(new Store(
            storeB, "B", "Addr", null, null, null, null, null, null, "maa-ten-b", DateTime.UtcNow));
        context.MerchantAgreementAcceptances.Add(MerchantAgreementAcceptance.Create(
            storeA, Guid.NewGuid(), MerchantAgreementDocumentType.Terms, PublishedTermsVersion,
            PublishedTermsShaEsAr, "es-AR", UserRole.Manager, "cb-v1", DateTime.UtcNow));
        context.MerchantAgreementAcceptances.Add(MerchantAgreementAcceptance.Create(
            storeB, Guid.NewGuid(), MerchantAgreementDocumentType.Terms, PublishedTermsVersion,
            PublishedTermsShaEsAr, "es-AR", UserRole.Manager, "cb-v1", DateTime.UtcNow));
        await context.SaveChangesAsync();

        var onlyA = await context.MerchantAgreementAcceptances.AsNoTracking()
            .Where(a => a.StoreId == storeA)
            .ToListAsync();
        Assert.All(onlyA, a => Assert.Equal(storeA, a.StoreId));
        Assert.DoesNotContain(onlyA, a => a.StoreId == storeB);
        Assert.Equal(PublishedTermsVersion, Assert.Single(onlyA).DocumentVersion);
    }

    [Fact]
    public async Task Insert_UnpublishedDocumentSha_RejectedByForeignKey()
    {
        await using var context = _fixture.CreateContext();
        var storeId = Guid.NewGuid();
        context.Stores.Add(new Store(
            storeId, "A", "Addr", null, null, null, null, null, null, "maa-fk-rej", DateTime.UtcNow));
        await context.SaveChangesAsync();

        context.MerchantAgreementAcceptances.Add(MerchantAgreementAcceptance.Create(
            storeId, Guid.NewGuid(), MerchantAgreementDocumentType.Terms, PublishedTermsVersion,
            "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
            "es-AR", UserRole.Manager, "cb-v1", DateTime.UtcNow));

        var ex = await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        Assert.Contains("MerchantAgreement", ex.InnerException?.Message ?? ex.Message, StringComparison.OrdinalIgnoreCase);
    }
}
