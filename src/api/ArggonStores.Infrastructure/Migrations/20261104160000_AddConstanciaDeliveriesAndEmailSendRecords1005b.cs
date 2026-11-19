using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <inheritdoc />
    /// <summary>
    /// #1005b: EmailSendRecords + append-only SubscriptionConstanciaDeliveries.
    /// Constancia rows stay create-time Pending (no delivery columns / no SentAt).
    /// 72h sweep pending = NOT EXISTS Delivered delivery row with MessageType=Constancia.
    /// Online-safe AK/index on SubscriptionConstancias (lock_timeout + CONCURRENTLY).
    /// Down discards EmailSendRecords and SubscriptionConstanciaDeliveries history (expand-only rollback).
    /// #1181 owns all SubscriptionConstancias grants — this migration does not touch them.
    /// </summary>
    public partial class AddConstanciaDeliveriesAndEmailSendRecords1005b : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Data M1/M2 / Reviewer N3: bound locks; online-safe index/AK changes on live constancias.
            migrationBuilder.Sql("SET lock_timeout = '5s';", suppressTransaction: true);

            // Data M1: drop INVALID leftovers (non-CONCURRENTLY DROP is OK for INVALID indexes
            // inside a DO block). Then CREATE CONCURRENTLY only when the AK constraint is missing.
            // Manual cleanup if stuck: DROP INDEX CONCURRENTLY IF EXISTS "AK_SubscriptionConstancias_Id_StoreId";
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM pg_class c
                        JOIN pg_index i ON i.indexrelid = c.oid
                        JOIN pg_namespace n ON n.oid = c.relnamespace
                        WHERE n.nspname = 'public'
                          AND c.relname = 'AK_SubscriptionConstancias_Id_StoreId'
                          AND NOT i.indisvalid
                    ) THEN
                        EXECUTE 'DROP INDEX IF EXISTS public."AK_SubscriptionConstancias_Id_StoreId"';
                    END IF;
                END $$;
                """,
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

            // Data L2: build sweep index under a temp name, then swap (no gap with no index).
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM pg_class c
                        JOIN pg_index i ON i.indexrelid = c.oid
                        JOIN pg_namespace n ON n.oid = c.relnamespace
                        WHERE n.nspname = 'public'
                          AND c.relname = 'IX_SubscriptionConstancias_OverdueSweep_tmp'
                          AND NOT i.indisvalid
                    ) THEN
                        EXECUTE 'DROP INDEX IF EXISTS public."IX_SubscriptionConstancias_OverdueSweep_tmp"';
                    END IF;
                END $$;
                """,
                suppressTransaction: true);

            migrationBuilder.Sql(
                """DROP INDEX CONCURRENTLY IF EXISTS "IX_SubscriptionConstancias_OverdueSweep_tmp";""",
                suppressTransaction: true);

            migrationBuilder.Sql(
                """
                CREATE INDEX CONCURRENTLY "IX_SubscriptionConstancias_OverdueSweep_tmp"
                ON public."SubscriptionConstancias" ("DueByAt", "Id")
                WHERE "DeliveryStatus" = 'Pending';
                """,
                suppressTransaction: true);

            migrationBuilder.Sql(
                """DROP INDEX CONCURRENTLY IF EXISTS "IX_SubscriptionConstancias_OverdueSweep";""",
                suppressTransaction: true);

            migrationBuilder.Sql(
                """ALTER INDEX "IX_SubscriptionConstancias_OverdueSweep_tmp" RENAME TO "IX_SubscriptionConstancias_OverdueSweep";""",
                suppressTransaction: true);

            // Transactional section: SET LOCAL first (Data M2 / Reviewer N3). Keep lock_timeout until end.
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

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
                    MessageType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    OccurredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    EmailSendRecordId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SubscriptionConstanciaDeliveries", x => x.Id);
                    table.CheckConstraint("CK_SubscriptionConstanciaDeliveries_Channel", "\"Channel\" IN ('Correo electrónico')");
                    table.CheckConstraint("CK_SubscriptionConstanciaDeliveries_Outcome", "\"Outcome\" IN ('Delivered','Unknown','Failed')");
                    table.CheckConstraint("CK_SubscriptionConstanciaDeliveries_MessageType", "\"MessageType\" IN ('Acuse','Constancia')");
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
                columns: new[] { "ConstanciaId", "StoreId", "MessageType" },
                unique: true,
                filter: "\"Outcome\" = 'Delivered'");

            // #1181 owns all SubscriptionConstancias grants — do not revoke/re-grant here.
            // Deliveries SELECT/INSERT. EmailSendRecords column-scoped UPDATE only.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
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

            migrationBuilder.Sql("RESET lock_timeout;");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Data L4: Down discards delivery and send history (expand-only rollback).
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

            // Data low: Down rebuilds OverdueSweep CONCURRENTLY — drop INVALID leftover first (same as Up).
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM pg_class c
                        JOIN pg_index i ON i.indexrelid = c.oid
                        JOIN pg_namespace n ON n.oid = c.relnamespace
                        WHERE n.nspname = 'public'
                          AND c.relname = 'IX_SubscriptionConstancias_OverdueSweep'
                          AND NOT i.indisvalid
                    ) THEN
                        EXECUTE 'DROP INDEX IF EXISTS public."IX_SubscriptionConstancias_OverdueSweep"';
                    END IF;
                END $$;
                """,
                suppressTransaction: true);

            migrationBuilder.Sql(
                """DROP INDEX CONCURRENTLY IF EXISTS "IX_SubscriptionConstancias_OverdueSweep";""",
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
