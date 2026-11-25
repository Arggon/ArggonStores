using ArggonStores.Infrastructure.Legal;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    public partial class SeedMerchantAgreementDpaDraft5LegalValidation : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            MerchantAgreementDocumentSeed.InsertDpaDraft5(migrationBuilder);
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
                    'cf2aecd2-0073-4985-8b8b-cac98c757f88',
                    'f884776b-ccd5-41eb-997b-341ae51702d9'
                );
                """);
            migrationBuilder.Sql(
                """ALTER TABLE "MerchantAgreementDocuments" ENABLE TRIGGER "trg_MerchantAgreementDocuments_append_only";""");
        }
    }
}
