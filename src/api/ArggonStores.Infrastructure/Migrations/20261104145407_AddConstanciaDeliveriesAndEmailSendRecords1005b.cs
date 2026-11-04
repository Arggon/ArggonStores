using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <inheritdoc />
    /// <summary>
    /// #1005b: EmailSendRecords + append-only SubscriptionConstanciaDeliveries.
    /// Constancia rows stay SELECT/INSERT (no DeliveredAt / no UPDATE grant).
    /// 72h sweep pending = NOT EXISTS Delivered delivery row.
    /// </summary>
    public partial class AddConstanciaDeliveriesAndEmailSendRecords1005b : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SubscriptionConstancias_OverdueSweep",
                table: "SubscriptionConstancias");

            migrationBuilder.AddUniqueConstraint(
                name: "AK_SubscriptionConstancias_Id_StoreId",
                table: "SubscriptionConstancias",
                columns: new[] { "Id", "StoreId" });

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

            migrationBuilder.CreateTable(
                name: "SubscriptionConstanciaDeliveries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ConstanciaId = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreId = table.Column<Guid>(type: "uuid", nullable: false),
                    Channel = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Outcome = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    OccurredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    EmailSendRecordId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SubscriptionConstanciaDeliveries", x => x.Id);
                    table.CheckConstraint("CK_SubscriptionConstanciaDeliveries_Channel", "\"Channel\" IN ('Correo electrónico')");
                    table.CheckConstraint("CK_SubscriptionConstanciaDeliveries_Outcome", "\"Outcome\" IN ('Delivered','Unknown','Failed')");
                    table.ForeignKey(
                        name: "FK_SubscriptionConstanciaDeliveries_EmailSendRecords_EmailSend~",
                        column: x => x.EmailSendRecordId,
                        principalTable: "EmailSendRecords",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SubscriptionConstanciaDeliveries_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SubscriptionConstanciaDeliveries_SubscriptionConstancias_Co~",
                        columns: x => new { x.ConstanciaId, x.StoreId },
                        principalTable: "SubscriptionConstancias",
                        principalColumns: new[] { "Id", "StoreId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionConstancias_OverdueSweep",
                table: "SubscriptionConstancias",
                columns: new[] { "DueByAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "UQ_EmailSendRecords_Store_IdempotencyKey",
                table: "EmailSendRecords",
                columns: new[] { "StoreId", "IdempotencyKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionConstanciaDeliveries_Constancia_OccurredAt",
                table: "SubscriptionConstanciaDeliveries",
                columns: new[] { "ConstanciaId", "StoreId", "OccurredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionConstanciaDeliveries_EmailSendRecordId",
                table: "SubscriptionConstanciaDeliveries",
                column: "EmailSendRecordId");

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionConstanciaDeliveries_StoreId",
                table: "SubscriptionConstanciaDeliveries",
                column: "StoreId");

            migrationBuilder.CreateIndex(
                name: "UQ_SubscriptionConstanciaDeliveries_Delivered",
                table: "SubscriptionConstanciaDeliveries",
                columns: new[] { "ConstanciaId", "StoreId" },
                unique: true,
                filter: "\"Outcome\" = 'Delivered'");

            // Constancia stays SELECT/INSERT (append-only). Deliveries are append-only too.
            // EmailSendRecords may UPDATE (ApplyOutcome) — not on the append-only list.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        GRANT SELECT, INSERT ON TABLE public."SubscriptionConstancias" TO arggon_app;
                        REVOKE UPDATE, DELETE ON TABLE public."SubscriptionConstancias" FROM arggon_app;
                        REVOKE TRUNCATE, REFERENCES, TRIGGER ON TABLE public."SubscriptionConstancias" FROM arggon_app;

                        REVOKE ALL ON TABLE public."SubscriptionConstanciaDeliveries" FROM PUBLIC;
                        GRANT SELECT, INSERT ON TABLE public."SubscriptionConstanciaDeliveries" TO arggon_app;
                        REVOKE UPDATE, DELETE ON TABLE public."SubscriptionConstanciaDeliveries" FROM arggon_app;
                        REVOKE TRUNCATE, REFERENCES, TRIGGER ON TABLE public."SubscriptionConstanciaDeliveries" FROM arggon_app;

                        REVOKE ALL ON TABLE public."EmailSendRecords" FROM PUBLIC;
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
                name: "SubscriptionConstanciaDeliveries");

            migrationBuilder.DropTable(
                name: "EmailSendRecords");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_SubscriptionConstancias_Id_StoreId",
                table: "SubscriptionConstancias");

            migrationBuilder.DropIndex(
                name: "IX_SubscriptionConstancias_OverdueSweep",
                table: "SubscriptionConstancias");

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionConstancias_OverdueSweep",
                table: "SubscriptionConstancias",
                columns: new[] { "DeliveryStatus", "DueByAt", "Id" },
                filter: "\"DeliveryStatus\" = 'Pending'");
        }
    }
}
