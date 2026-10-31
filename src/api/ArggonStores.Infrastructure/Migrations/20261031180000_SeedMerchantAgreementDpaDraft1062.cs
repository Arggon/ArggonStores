using ArggonStores.Infrastructure.Legal;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #1062: append-only seed of DPA Annex A snapshots
    /// <c>2026-10-31-draft-1062</c> (plain-language public text; no issue/TODO/code names).
    /// Leaves draft-744 DPA rows intact (superseded in published-manifest).
    /// lock_timeout 5s on Up/Down.
    /// <para>
    /// Down is a <b>dev-only rollback</b> (Security P3): production never Downs past a Legal seed.
    /// <c>DISABLE TRIGGER</c> takes a table-wide ACCESS EXCLUSIVE lock and applies to all sessions
    /// until the transaction commits — not session-private. Use only under that lock_timeout and
    /// only to delete the two draft-1062 Ids seeded here.
    /// </para>
    /// </summary>
    public partial class SeedMerchantAgreementDpaDraft1062 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            MerchantAgreementDocumentSeed.InsertDraft1062Dpa(migrationBuilder);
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
                    '37105ef0-c2d0-5e10-8823-4186ef93570f',
                    'f86b778d-8107-5840-a741-98db9c6c6261'
                );
                """);
            migrationBuilder.Sql(
                """ALTER TABLE "MerchantAgreementDocuments" ENABLE TRIGGER "trg_MerchantAgreementDocuments_append_only";""");
        }
    }
}
