using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <inheritdoc />
    /// <summary>
    /// #1005b: EmailSendRecords + append-only SubscriptionConstanciaDeliveries.
    /// Constancia rows stay create-time Pending (no delivery columns / no SentAt).
    /// 72h sweep pending = NOT EXISTS Delivered delivery row.
    /// Online-safe AK/index on SubscriptionConstancias (lock_timeout + CONCURRENTLY).
    /// </summary>
    public partial class AddConstanciaDeliveriesAndEmailSendRecords1005b : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Data/Reviewer M1/M3: bound locks; online-safe index/AK changes on live constancias.
            migrationBuilder.Sql("SET lock_timeout = '5s';", suppressTransaction: true);

            migrationBuilder.Sql(
                """DROP INDEX CONCURRENTLY IF EXISTS "IX_SubscriptionConstancias_OverdueSweep";""",
                suppressTransaction: true);

            migrationBuilder.Sql(
                """
                CREATE UNIQUE INDEX CONCURRENTLY IF NOT EXISTS "AK_SubscriptionConstancias_Id_StoreId"
                ON public."SubscriptionConstancias" ("Id", "StoreId");
                """,
                suppressTransaction: true);

            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF NOT EXISTS (
                        SELECT 1 FROM pg_constraint
                        WHERE conname = 'AK_SubscriptionConstancias_Id_StoreId'
                          AND conrelid = 'public."SubscriptionConstancias"'::regclass
                    ) THEN
                        ALTER TABLE public."SubscriptionConstancias"
                            ADD CONSTRAINT "AK_SubscriptionConstancias_Id_StoreId"
                            UNIQUE USING INDEX "AK_SubscriptionConstancias_Id_StoreId";
                    END IF;
                END $$;
                """,
                suppressTransaction: true);

            // Partial sweep index (create-time Pending; delivered exclusion is NOT EXISTS on deliveries).
            migrationBuilder.Sql(
                """
                CREATE INDEX CONCURRENTLY IF NOT EXISTS "IX_SubscriptionConstancias_OverdueSweep"
                ON public."SubscriptionConstancias" ("DueByAt", "Id")
                WHERE "DeliveryStatus" = 'Pending';
                """,
                suppressTransaction: true);

            migrationBuilder.Sql("RESET lock_timeout;", suppressTransaction: true);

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

            // Architect M1 / Security P2 / Data M2: never re-grant all columns.
            // Strip table-level UPDATE if present; then GRANT RetainUntil/LegalHold only when those cols exist (#1181).
            // Never SentAt. Deliveries SELECT/INSERT. EmailSendRecords column-scoped UPDATE only.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        IF EXISTS (
                            SELECT 1
                            FROM information_schema.table_privileges
                            WHERE grantee = 'arggon_app'
                              AND table_schema = 'public'
                              AND table_name = 'SubscriptionConstancias'
                              AND privilege_type = 'UPDATE'
                        ) THEN
                            EXECUTE 'REVOKE UPDATE ON TABLE public."SubscriptionConstancias" FROM arggon_app';
                        END IF;

                        IF EXISTS (
                            SELECT 1 FROM information_schema.columns
                            WHERE table_schema = 'public' AND table_name = 'SubscriptionConstancias'
                              AND column_name = 'RetainUntil'
                        ) AND EXISTS (
                            SELECT 1 FROM information_schema.columns
                            WHERE table_schema = 'public' AND table_name = 'SubscriptionConstancias'
                              AND column_name = 'LegalHold'
                        ) THEN
                            EXECUTE 'GRANT UPDATE ("RetainUntil", "LegalHold") ON TABLE public."SubscriptionConstancias" TO arggon_app';
                        END IF;

                        REVOKE DELETE ON TABLE public."SubscriptionConstancias" FROM arggon_app;
                        REVOKE TRUNCATE, REFERENCES, TRIGGER ON TABLE public."SubscriptionConstancias" FROM arggon_app;

                        REVOKE ALL ON TABLE public."SubscriptionConstanciaDeliveries" FROM PUBLIC;
                        GRANT SELECT, INSERT ON TABLE public."SubscriptionConstanciaDeliveries" TO arggon_app;
                        REVOKE UPDATE, DELETE ON TABLE public."SubscriptionConstanciaDeliveries" FROM arggon_app;
                        REVOKE TRUNCATE, REFERENCES, TRIGGER ON TABLE public."SubscriptionConstanciaDeliveries" FROM arggon_app;

                        REVOKE ALL ON TABLE public."EmailSendRecords" FROM PUBLIC;
                        GRANT SELECT, INSERT ON TABLE public."EmailSendRecords" TO arggon_app;
                        GRANT UPDATE ("Status", "ProviderMessageId", "ErrorCode", "UpdatedAt")
                            ON TABLE public."EmailSendRecords" TO arggon_app;
                        REVOKE DELETE ON TABLE public."EmailSendRecords" FROM arggon_app;
                        REVOKE TRUNCATE, REFERENCES, TRIGGER ON TABLE public."EmailSendRecords" FROM arggon_app;
                    END IF;
                END $$;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET lock_timeout = '5s';", suppressTransaction: true);

            migrationBuilder.DropTable(
                name: "SubscriptionConstanciaDeliveries");

            migrationBuilder.DropTable(
                name: "EmailSendRecords");

            migrationBuilder.Sql(
                """DROP INDEX CONCURRENTLY IF EXISTS "IX_SubscriptionConstancias_OverdueSweep";""",
                suppressTransaction: true);

            migrationBuilder.Sql(
                """
                ALTER TABLE public."SubscriptionConstancias"
                    DROP CONSTRAINT IF EXISTS "AK_SubscriptionConstancias_Id_StoreId";
                """,
                suppressTransaction: true);

            migrationBuilder.Sql(
                """DROP INDEX CONCURRENTLY IF EXISTS "AK_SubscriptionConstancias_Id_StoreId";""",
                suppressTransaction: true);

            migrationBuilder.Sql(
                """
                CREATE INDEX CONCURRENTLY IF NOT EXISTS "IX_SubscriptionConstancias_OverdueSweep"
                ON public."SubscriptionConstancias" ("DeliveryStatus", "DueByAt", "Id")
                WHERE "DeliveryStatus" = 'Pending';
                """,
                suppressTransaction: true);

            migrationBuilder.Sql("RESET lock_timeout;", suppressTransaction: true);
        }
    }
}
