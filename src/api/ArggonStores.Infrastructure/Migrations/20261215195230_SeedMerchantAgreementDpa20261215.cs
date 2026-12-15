using ArggonStores.Infrastructure.Legal;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations;

public partial class _20261215195230_SeedMerchantAgreementDpa20261215 : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
        MerchantAgreementDocumentSeed.InsertDpa20261215(migrationBuilder);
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
                '0cc203fd-1c25-473a-9634-1bb0c70e8f6d',
                '22d268a4-0191-46dd-9b8c-5ef5a50cd014'
            );
            """);
        migrationBuilder.Sql(
            """ALTER TABLE "MerchantAgreementDocuments" ENABLE TRIGGER "trg_MerchantAgreementDocuments_append_only";""");
    }
}
