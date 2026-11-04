using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <inheritdoc />
    /// <summary>
    /// #1005b: expand constancia Channel/DeliveryStatus CHECKs, add DeliveredAt, create EmailSendRecords
    /// (masked recipient + idempotency). Grants UPDATE on constancias for delivery; send records INSERT+UPDATE.
    /// </summary>
    public partial class AddConstanciaDeliveryAndEmailSendRecords1005b : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SubscriptionConstancias_OverdueSweep",
                table: "SubscriptionConstancias");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SubscriptionConstancias_Channel",
                table: "SubscriptionConstancias");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SubscriptionConstancias_DeliveryStatus",
                table: "SubscriptionConstancias");

            migrationBuilder.AddColumn<DateTime>(
                name: "DeliveredAt",
                table: "SubscriptionConstancias",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "EmailSendRecords",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreId = table.Column<Guid>(type: "uuid", nullable: false),
                    IdempotencyKey = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    MessageType = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    MaskedTo = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ProviderMessageId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    ErrorCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmailSendRecords", x => x.Id);
                    table.CheckConstraint("CK_EmailSendRecords_Status", "\"Status\" IN ('Succeeded','Failed','Unknown')");
                    table.ForeignKey(
                        name: "FK_EmailSendRecords_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionConstancias_OverdueSweep",
                table: "SubscriptionConstancias",
                columns: new[] { "DeliveryStatus", "DueByAt", "Id" },
                filter: "\"DeliveryStatus\" IN ('Pending','Unknown')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SubscriptionConstancias_Channel",
                table: "SubscriptionConstancias",
                sql: "\"Channel\" IN ('Pendiente','Correo electrónico')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SubscriptionConstancias_DeliveryStatus",
                table: "SubscriptionConstancias",
                sql: "\"DeliveryStatus\" IN ('Pending','Delivered','Unknown')");

            migrationBuilder.CreateIndex(
                name: "UQ_EmailSendRecords_Store_IdempotencyKey",
                table: "EmailSendRecords",
                columns: new[] { "StoreId", "IdempotencyKey" },
                unique: true);

            // Delivery marks Channel/DeliveryStatus/DeliveredAt in place; send records are upserted.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        GRANT SELECT, INSERT, UPDATE ON TABLE public."SubscriptionConstancias" TO arggon_app;
                        REVOKE DELETE ON TABLE public."SubscriptionConstancias" FROM arggon_app;
                        REVOKE TRUNCATE, REFERENCES, TRIGGER ON TABLE public."SubscriptionConstancias" FROM arggon_app;
                        GRANT SELECT, INSERT, UPDATE ON TABLE public."EmailSendRecords" TO arggon_app;
                        REVOKE DELETE ON TABLE public."EmailSendRecords" FROM arggon_app;
                        REVOKE TRUNCATE, REFERENCES, TRIGGER ON TABLE public."EmailSendRecords" FROM arggon_app;
                    END IF;
                END $$;
                """);

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EmailSendRecords");

            migrationBuilder.DropIndex(
                name: "IX_SubscriptionConstancias_OverdueSweep",
                table: "SubscriptionConstancias");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SubscriptionConstancias_Channel",
                table: "SubscriptionConstancias");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SubscriptionConstancias_DeliveryStatus",
                table: "SubscriptionConstancias");

            migrationBuilder.DropColumn(
                name: "DeliveredAt",
                table: "SubscriptionConstancias");

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionConstancias_OverdueSweep",
                table: "SubscriptionConstancias",
                columns: new[] { "DeliveryStatus", "DueByAt", "Id" },
                filter: "\"DeliveryStatus\" = 'Pending'");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SubscriptionConstancias_Channel",
                table: "SubscriptionConstancias",
                sql: "\"Channel\" IN ('Pendiente')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SubscriptionConstancias_DeliveryStatus",
                table: "SubscriptionConstancias",
                sql: "\"DeliveryStatus\" IN ('Pending')");
        }
    }
}
