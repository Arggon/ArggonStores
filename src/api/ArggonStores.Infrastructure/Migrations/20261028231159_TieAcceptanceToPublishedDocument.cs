using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// Data #1009 S1/N1: alternate key on published document snapshots plus composite FK
    /// from acceptances (ON DELETE RESTRICT), and drop the redundant 2-column StoreId+DocumentType
    /// index (prefix of the 3-column AcceptedAtUtc index). lock_timeout 5s.
    /// </summary>
    public partial class TieAcceptanceToPublishedDocument : Migration
    {
        /// <inheritdoc />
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

        /// <inheritdoc />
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
