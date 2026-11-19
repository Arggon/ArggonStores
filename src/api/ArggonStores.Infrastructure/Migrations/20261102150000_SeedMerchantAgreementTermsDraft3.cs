using ArggonStores.Infrastructure.Legal;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #1064a: append-only seed of Merchant Agreement (Terms) snapshots
    /// <c>2026-11-02-draft-3</c> (plain-language Acuerdo; no issue/TODO/code names). Leaves prior Terms rows intact.
    /// lock_timeout 5s on Up/Down.
    /// <para>
    /// Down is a <b>dev-only rollback</b> (Security P3): production never Downs past a Legal seed.
    /// <c>DISABLE TRIGGER</c> takes a table-wide ACCESS EXCLUSIVE lock and applies to all sessions
    /// until the transaction commits — not session-private. Use only under that lock_timeout and
    /// only to delete the two draft-3 Ids seeded here.
    /// </para>
    /// </summary>
    public partial class SeedMerchantAgreementTermsDraft3 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            MerchantAgreementDocumentSeed.InsertDraft3Terms(migrationBuilder);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            // Dev-only rollback. DISABLE TRIGGER is table-wide ACCESS EXCLUSIVE until commit
            // (affects all sessions, not just this one). Re-ENABLE before the transaction ends.
            migrationBuilder.Sql(
                """ALTER TABLE "MerchantAgreementDocuments" DISABLE TRIGGER "trg_MerchantAgreementDocuments_append_only";""");
            migrationBuilder.Sql(
                """
                DELETE FROM "MerchantAgreementDocuments"
                WHERE "Id" IN (
                    '29802e00-85ff-598f-9dfd-d898b1b9ffce',
                    '57a621c0-b1ed-5059-9200-ca4dfb2dd881'
                );
                """);
            migrationBuilder.Sql(
                """ALTER TABLE "MerchantAgreementDocuments" ENABLE TRIGGER "trg_MerchantAgreementDocuments_append_only";""");
        }
    }
}
