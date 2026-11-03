using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <inheritdoc />
    /// <summary>
    /// #745: request-log + acuse rows for botón de baja / arrepentimiento (TramiteId unique).
    /// </summary>
    public partial class AddSubscriptionCancellationRequests745 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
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
                    table.ForeignKey(
                        name: "FK_SubscriptionCancellationRequests_StoreSubscriptions_StoreSu~",
                        column: x => x.StoreSubscriptionId,
                        principalTable: "StoreSubscriptions",
                        principalColumn: "Id",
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
                name: "IX_SubscriptionCancellationRequests_StoreSubscriptionId",
                table: "SubscriptionCancellationRequests",
                column: "StoreSubscriptionId");

            migrationBuilder.CreateIndex(
                name: "UQ_SubscriptionCancellationRequests_TramiteId",
                table: "SubscriptionCancellationRequests",
                column: "TramiteId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SubscriptionCancellationRequests");
        }
    }
}
