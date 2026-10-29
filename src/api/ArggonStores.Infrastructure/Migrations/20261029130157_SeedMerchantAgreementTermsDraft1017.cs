using ArggonStores.Infrastructure.Legal;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #1017: append-only seed of Merchant Agreement (Terms) snapshots
    /// <c>2026-10-29-draft-1017</c> (authority statement). Leaves draft-744 rows intact.
    /// lock_timeout 5s. Down disables the append-only trigger briefly to remove only these rows.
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
            // Table is append-only (UPDATE/DELETE blocked by trigger). Session-disable for this Down only.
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
