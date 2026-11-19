using ArggonStores.Infrastructure.Legal;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #1017: append-only seed of Merchant Agreement (Terms) snapshots
    /// <c>2026-10-29-draft-1017</c> (authority + Legal §5.2 wording). Leaves draft-744 rows intact.
    /// lock_timeout 5s on Up/Down.
    /// <para>
    /// Down is a <b>dev-only rollback</b> (Security P3): production never Downs past a Legal seed.
    /// <c>DISABLE TRIGGER</c> takes a table-wide ACCESS EXCLUSIVE lock and applies to all sessions
    /// until the transaction commits — not session-private. Use only under that lock_timeout and
    /// only to delete the two draft-1017 Ids seeded here.
    /// </para>
    /// </summary>
    public partial class SeedMerchantAgreementTermsDraft1017 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            MerchantAgreementDocumentSeed.InsertDraft1017Terms(migrationBuilder);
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
                    'b44a248b-01f4-5783-b0cc-8dfcac7f3d63',
                    'a5221be8-6bcd-5fce-8d9a-646e2db6aa7b'
                );
                """);
            migrationBuilder.Sql(
                """ALTER TABLE "MerchantAgreementDocuments" ENABLE TRIGGER "trg_MerchantAgreementDocuments_append_only";""");
        }
    }
}
