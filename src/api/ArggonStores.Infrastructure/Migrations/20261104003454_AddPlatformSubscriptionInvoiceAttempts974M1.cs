using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #974 Gonzalo M1 — append-only PlatformSubscriptionInvoiceAttempts (issue/consult audit).
    /// SELECT/INSERT only for arggon_app; XML size CHECKs + sanitization COMMENT.
    /// </summary>
    public partial class AddPlatformSubscriptionInvoiceAttempts974M1 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.CreateTable(
                name: "PlatformSubscriptionInvoiceAttempts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreId = table.Column<Guid>(type: "uuid", nullable: false),
                    InvoiceId = table.Column<Guid>(type: "uuid", nullable: false),
                    AttemptedCbteNro = table.Column<long>(type: "bigint", nullable: false),
                    Outcome = table.Column<int>(type: "integer", nullable: false),
                    ArcaRequestXml = table.Column<string>(type: "text", nullable: true),
                    ArcaResponseXml = table.Column<string>(type: "text", nullable: true),
                    ConsultResponseXml = table.Column<string>(type: "text", nullable: true),
                    Notes = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformSubscriptionInvoiceAttempts", x => x.Id);
                    table.CheckConstraint("CK_PlatformSubInvAtt_CbteNroPos", "\"AttemptedCbteNro\" > 0");
                    table.CheckConstraint("CK_PlatformSubInvAtt_ConsultXmlMax", "octet_length(COALESCE(\"ConsultResponseXml\", '')) <= 1048576");
                    table.CheckConstraint("CK_PlatformSubInvAtt_ReqXmlMax", "octet_length(COALESCE(\"ArcaRequestXml\", '')) <= 1048576");
                    table.CheckConstraint("CK_PlatformSubInvAtt_RespXmlMax", "octet_length(COALESCE(\"ArcaResponseXml\", '')) <= 1048576");
                    table.ForeignKey(
                        name: "FK_PlatformSubscriptionInvoiceAttempts_PlatformSubscriptionInv~",
                        column: x => x.InvoiceId,
                        principalTable: "PlatformSubscriptionInvoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PlatformSubscriptionInvoiceAttempts_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PlatformSubscriptionInvoiceAttempts_CreatedAt",
                table: "PlatformSubscriptionInvoiceAttempts",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformSubscriptionInvoiceAttempts_InvoiceId",
                table: "PlatformSubscriptionInvoiceAttempts",
                column: "InvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformSubscriptionInvoiceAttempts_StoreId",
                table: "PlatformSubscriptionInvoiceAttempts",
                column: "StoreId");

            migrationBuilder.Sql(
                """
                COMMENT ON COLUMN public."PlatformSubscriptionInvoiceAttempts"."ArcaRequestXml" IS
                  'MUST be sanitized before store: strip WSAA Token/Sign; parse with DTD off (XXE-safe); never log full XML; never expose to tenant APIs.';
                COMMENT ON COLUMN public."PlatformSubscriptionInvoiceAttempts"."ArcaResponseXml" IS
                  'MUST be sanitized before store: strip WSAA Token/Sign; parse with DTD off (XXE-safe); never log full XML; never expose to tenant APIs.';
                COMMENT ON COLUMN public."PlatformSubscriptionInvoiceAttempts"."ConsultResponseXml" IS
                  'MUST be sanitized before store: strip WSAA Token/Sign; parse with DTD off (XXE-safe); never log full XML; never expose to tenant APIs.';

                REVOKE ALL ON TABLE public."PlatformSubscriptionInvoiceAttempts" FROM PUBLIC;
                GRANT SELECT, INSERT ON TABLE public."PlatformSubscriptionInvoiceAttempts" TO arggon_app;
                REVOKE UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER ON TABLE public."PlatformSubscriptionInvoiceAttempts" FROM arggon_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.DropTable(
                name: "PlatformSubscriptionInvoiceAttempts");
        }
    }
}
