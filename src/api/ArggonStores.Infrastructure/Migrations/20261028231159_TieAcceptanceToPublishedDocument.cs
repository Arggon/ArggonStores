using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{





    public partial class TieAcceptanceToPublishedDocument : Migration
    {

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.DropIndex(
                name: "IX_MerchantAgreementAcceptances_StoreId_DocumentType",
                table: "MerchantAgreementAcceptances");

            migrationBuilder.AddUniqueConstraint(
                name: "UQ_MerchantAgreementDocuments_Type_Version_Locale_Sha256",
                table: "MerchantAgreementDocuments",
                columns: new[] { "DocumentType", "Version", "Locale", "Sha256" });

            migrationBuilder.CreateIndex(
                name: "IX_MerchantAgreementAcceptances_DocumentType_DocumentVersion_L~",
                table: "MerchantAgreementAcceptances",
                columns: new[] { "DocumentType", "DocumentVersion", "Locale", "DocumentSha256" });

            migrationBuilder.AddForeignKey(
                name: "FK_MerchantAgreementAcceptances_PublishedDocument",
                table: "MerchantAgreementAcceptances",
                columns: new[] { "DocumentType", "DocumentVersion", "Locale", "DocumentSha256" },
                principalTable: "MerchantAgreementDocuments",
                principalColumns: new[] { "DocumentType", "Version", "Locale", "Sha256" },
                onDelete: ReferentialAction.Restrict);
        }


        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.DropForeignKey(
                name: "FK_MerchantAgreementAcceptances_PublishedDocument",
                table: "MerchantAgreementAcceptances");

            migrationBuilder.DropUniqueConstraint(
                name: "UQ_MerchantAgreementDocuments_Type_Version_Locale_Sha256",
                table: "MerchantAgreementDocuments");

            migrationBuilder.DropIndex(
                name: "IX_MerchantAgreementAcceptances_DocumentType_DocumentVersion_L~",
                table: "MerchantAgreementAcceptances");

            migrationBuilder.CreateIndex(
                name: "IX_MerchantAgreementAcceptances_StoreId_DocumentType",
                table: "MerchantAgreementAcceptances",
                columns: new[] { "StoreId", "DocumentType" });
        }
    }
}
