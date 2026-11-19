using ArggonStores.Infrastructure.Legal;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// ADR-0013: append-only seed of the DPA Annex A snapshot <c>2026-11-12-draft-3</c> (production
    /// PostgreSQL moves to Chile Central). Leaves the draft-2 rows intact (superseded in
    /// published-manifest). lock_timeout 5s on Up/Down.
    /// <para>
    /// Down is a <b>dev-only rollback</b> (Security P3): production never Downs past a Legal seed.
    /// <c>DISABLE TRIGGER</c> takes a table-wide ACCESS EXCLUSIVE lock and applies to all sessions
    /// until the transaction commits — not session-private. Use only under that lock_timeout and
    /// only to delete the two draft-3 Ids seeded here.
    /// </para>
    /// </summary>
    public partial class SeedMerchantAgreementDpaDraft3 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            MerchantAgreementDocumentSeed.InsertDpaDraft3(migrationBuilder);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """ALTER TABLE "MerchantAgreementDocuments" DISABLE TRIGGER "trg_MerchantAgreementDocuments_append_only";""");
            migrationBuilder.Sql(
                """
                DELETE FROM "MerchantAgreementDocuments"
                WHERE "Id" IN (
                    '25335414-5434-4ca5-a488-78b9637f7770',
                    'df441d39-d8a7-4ef2-9766-285880d78cd9'
                );
                """);
            migrationBuilder.Sql(
                """ALTER TABLE "MerchantAgreementDocuments" ENABLE TRIGGER "trg_MerchantAgreementDocuments_append_only";""");
        }
    }
}
