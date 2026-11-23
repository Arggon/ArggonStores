using ArggonStores.Infrastructure.Legal;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{












    public partial class SeedMerchantAgreementDpaDraft2 : Migration
    {

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            MerchantAgreementDocumentSeed.InsertDraft2Dpa(migrationBuilder);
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
                    'd88f4a96-9e5c-52a5-b595-5fbe0aba79c2',
                    '406834b0-722e-5503-a3dc-662edc4e3a09'
                );
                """);
            migrationBuilder.Sql(
                """ALTER TABLE "MerchantAgreementDocuments" ENABLE TRIGGER "trg_MerchantAgreementDocuments_append_only";""");
        }
    }
}
