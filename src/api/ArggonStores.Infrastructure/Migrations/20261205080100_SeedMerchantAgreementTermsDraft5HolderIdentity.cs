using ArggonStores.Infrastructure.Legal;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    public partial class SeedMerchantAgreementTermsDraft5HolderIdentity : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            MerchantAgreementDocumentSeed.InsertTermsDraft5(migrationBuilder);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """ALTER TABLE "MerchantAgreementDocuments" DISABLE TRIGGER "trg_MerchantAgreementDocuments_append_only";""");
            migrationBuilder.Sql(
                """
                DELETE FROM "MerchantAgreementDocuments"
                WHERE "Id" IN (
                    'd71080c4-27e7-4495-8f12-dda563e050bc',
                    'f8db34ab-3a18-48a3-a4aa-d25dce7b58d0'
                );
                """);
            migrationBuilder.Sql(
                """ALTER TABLE "MerchantAgreementDocuments" ENABLE TRIGGER "trg_MerchantAgreementDocuments_append_only";""");
        }
    }
}
