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

            // Deliveries append-only (SELECT/INSERT). EmailSendRecords may UPDATE (not append-only).
            // Constancias: do NOT blanket-REVOKE UPDATE — that would strip #1181 column grants
            // (RetainUntil/LegalHold/SentAt). Only remove table-level UPDATE if present, then
            // re-grant any captured column UPDATE privileges (#1181 owns those grants).
            migrationBuilder.Sql("""
                DO $$
                DECLARE
                    cols text;
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        -- Strip table-level UPDATE only when present; preserve column UPDATE (#1181).
                        IF EXISTS (
                            SELECT 1
                            FROM information_schema.table_privileges
                            WHERE grantee = 'arggon_app'
                              AND table_schema = 'public'
                              AND table_name = 'SubscriptionConstancias'
                              AND privilege_type = 'UPDATE'
                        ) THEN
                            SELECT string_agg(quote_ident(cp.column_name), ', ' ORDER BY cp.column_name)
                            INTO cols
                            FROM information_schema.column_privileges cp
                            WHERE cp.grantee = 'arggon_app'
                              AND cp.table_schema = 'public'
                              AND cp.table_name = 'SubscriptionConstancias'
                              AND cp.privilege_type = 'UPDATE';

                            EXECUTE 'REVOKE UPDATE ON TABLE public."SubscriptionConstancias" FROM arggon_app';

                            IF cols IS NOT NULL THEN
                                EXECUTE format(
                                    'GRANT UPDATE (%s) ON TABLE public."SubscriptionConstancias" TO arggon_app',
                                    cols);
                            END IF;
                        END IF;

                        REVOKE DELETE ON TABLE public."SubscriptionConstancias" FROM arggon_app;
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
