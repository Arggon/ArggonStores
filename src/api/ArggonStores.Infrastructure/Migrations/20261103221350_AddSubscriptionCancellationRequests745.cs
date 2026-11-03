using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <inheritdoc />
    /// <summary>
    /// #745: append-only request-log + acuse for botón de baja / arrepentimiento.
    /// After #974 HardenPlatformSubscriptionInvoice974Review. arggon_app SELECT+INSERT only
    /// (mirror StoreSubscriptionEvents); composite FK pins StoreId to StoreSubscriptions.
    /// </summary>
    public partial class AddSubscriptionCancellationRequests745 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddUniqueConstraint(
                name: "AK_StoreSubscriptions_Id_StoreId",
                table: "StoreSubscriptions",
                columns: new[] { "Id", "StoreId" });

            migrationBuilder.CreateTable(
                name: "SubscriptionCancellationRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreId = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreSubscriptionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    TramiteId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    RequestedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    RequestedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    HandledAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    HandlingDeadlineAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    MpPreapprovalId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SubscriptionCancellationRequests", x => x.Id);
                    table.CheckConstraint("CK_SubscriptionCancellationRequests_Kind", "\"Kind\" IN ('Baja','Arrepentimiento')");
                    table.ForeignKey(
                        name: "FK_SubscriptionCancellationRequests_StoreSubscriptions_StoreSu~",
                        columns: x => new { x.StoreSubscriptionId, x.StoreId },
                        principalTable: "StoreSubscriptions",
                        principalColumns: new[] { "Id", "StoreId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SubscriptionCancellationRequests_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionCancellationRequests_Store_Kind_RequestedAt",
                table: "SubscriptionCancellationRequests",
                columns: new[] { "StoreId", "Kind", "RequestedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionCancellationRequests_StoreSubscriptionId_StoreId",
                table: "SubscriptionCancellationRequests",
                columns: new[] { "StoreSubscriptionId", "StoreId" });

            migrationBuilder.CreateIndex(
                name: "UQ_SubscriptionCancellationRequests_TramiteId",
                table: "SubscriptionCancellationRequests",
                column: "TramiteId",
                unique: true);

            migrationBuilder.Sql(
                """
                REVOKE ALL ON TABLE public."SubscriptionCancellationRequests" FROM PUBLIC;

                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        GRANT SELECT, INSERT ON TABLE public."SubscriptionCancellationRequests" TO arggon_app;
                        REVOKE UPDATE, DELETE ON TABLE public."SubscriptionCancellationRequests" FROM arggon_app;
                        REVOKE TRUNCATE, REFERENCES, TRIGGER ON TABLE public."SubscriptionCancellationRequests" FROM arggon_app;
                    END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.DropTable(
                name: "SubscriptionCancellationRequests");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_StoreSubscriptions_Id_StoreId",
                table: "StoreSubscriptions");
        }
    }
}
