using ArggonStores.Infrastructure.Legal;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// Append-only seed of the Merchant Terms snapshot <c>2026-11-14-draft-4</c> (contract
    /// coherence: document map, B2B framing, change/notice clause). Draft text: counsel approval
    /// pending and <c>MerchantAgreement:Published</c> stays closed. Leaves the earlier Terms rows
    /// intact (superseded in published-manifest). lock_timeout 5s on Up/Down.
    /// <para>
    /// Down is a <b>dev-only rollback</b> (Security P3): production never Downs past a Legal seed.
    /// <c>DISABLE TRIGGER</c> takes a table-wide ACCESS EXCLUSIVE lock and applies to all sessions
    /// until the transaction commits — not session-private. Use only under that lock_timeout and
    /// only to delete the two draft-4 Ids seeded here.
    /// </para>
    /// </summary>
    public partial class SeedMerchantAgreementTermsDraft4ContractsCoherence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            MerchantAgreementDocumentSeed.InsertTermsDraft4(migrationBuilder);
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
                    '8afa2c92-6a74-49e2-8476-2aa0585459dc',
                    '5512f490-2986-4a45-b867-11fc04b9265a'
                );
                """);
            migrationBuilder.Sql(
                """ALTER TABLE "MerchantAgreementDocuments" ENABLE TRIGGER "trg_MerchantAgreementDocuments_append_only";""");
        }
    }
}
