using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #1003a retention schema: StoreOperationalPurgeStates (ITenantScoped, platform-owned
    /// workflow row keyed by StoreId), Stores.LegalHold SoT columns, fiscal archive tables
    /// for data that exists today (billing charges/events + storefront MP payments via parent
    /// order). Factura C / credit-note archive deferred until #974 / ADR-0012.
    /// Expand-only, reversible Down. lock_timeout 5s on transactional DDL.
    /// Hot-table indexes (Stores.LegalHold, StoreSubscriptions.PurgeEligibility) are built
    /// CREATE INDEX CONCURRENTLY (suppressTransaction) — distinct from #1080
    /// IX_StoreSubscriptions_LifecycleSweep (Status, TrialEndsAt). arggon_app grants:
    /// purge state SELECT/INSERT/UPDATE (no DELETE); archive + StoreLegalHoldEvents
    /// SELECT/INSERT only (append-only trigger on events). Clear attribution columns on Stores.
    /// </summary>
    public partial class AddRetentionSchema1003a : Migration
    {
        private const string LegalHoldIndex = "IX_Stores_LegalHold";
        private const string PurgeEligibilityIndex = "IX_StoreSubscriptions_PurgeEligibility";
        private const long AdvisoryLockKey = 7591003;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<bool>(
                name: "LegalHold",
                table: "Stores",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "LegalHoldReasonCode",
                table: "Stores",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LegalHoldSetAt",
                table: "Stores",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LegalHoldSetBy",
                table: "Stores",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LegalHoldClearedBy",
                table: "Stores",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LegalHoldClearedAt",
                table: "Stores",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LegalHoldClearReason",
                table: "Stores",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "FiscalArchiveBillingCharges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceChargeId = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreSubscriptionId = table.Column<Guid>(type: "uuid", nullable: false),
                    PlanId = table.Column<Guid>(type: "uuid", nullable: false),
                    AmountArs = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    ProviderPaymentId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SourceCreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    StoreCuit = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: true),
                    StoreLegalName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    StoreBillingAddress = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    FiscalYearEnd = table.Column<DateOnly>(type: "date", nullable: false),
                    RetainUntil = table.Column<DateOnly>(type: "date", nullable: false),
                    ArchivedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FiscalArchiveBillingCharges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FiscalArchiveBillingCharges_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FiscalArchiveBillingEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceEventId = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreSubscriptionId = table.Column<Guid>(type: "uuid", nullable: false),
                    FromStatus = table.Column<int>(type: "integer", nullable: true),
                    ToStatus = table.Column<int>(type: "integer", nullable: false),
                    Reason = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ProviderReference = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    PayloadDigest = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    SourceCreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    StoreCuit = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: true),
                    StoreLegalName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    StoreBillingAddress = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    FiscalYearEnd = table.Column<DateOnly>(type: "date", nullable: false),
                    RetainUntil = table.Column<DateOnly>(type: "date", nullable: false),
                    ArchivedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FiscalArchiveBillingEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FiscalArchiveBillingEvents_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FiscalArchiveMpPayments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourcePaymentTransactionId = table.Column<Guid>(type: "uuid", nullable: true),
                    EcommerceOrderId = table.Column<Guid>(type: "uuid", nullable: true),
                    Provider = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ProviderPaymentId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    ProviderReference = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    RefundedAmount = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SourceCreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    StoreCuit = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: true),
                    StoreLegalName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    StoreBillingAddress = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    FiscalYearEnd = table.Column<DateOnly>(type: "date", nullable: false),
                    RetainUntil = table.Column<DateOnly>(type: "date", nullable: false),
                    ArchivedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FiscalArchiveMpPayments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FiscalArchiveMpPayments_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StoreOperationalPurgeStates",
                columns: table => new
                {
                    StoreId = table.Column<Guid>(type: "uuid", nullable: false),
                    SuspendedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PurgeEligibleAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExportCompletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    LastCompletedStep = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    CountsJson = table.Column<string>(type: "jsonb", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StoreOperationalPurgeStates", x => x.StoreId);
                    table.ForeignKey(
                        name: "FK_StoreOperationalPurgeStates_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });


            migrationBuilder.CreateTable(
                name: "StoreLegalHoldEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreId = table.Column<Guid>(type: "uuid", nullable: false),
                    Action = table.Column<int>(type: "integer", nullable: false),
                    ReasonCode = table.Column<int>(type: "integer", nullable: true),
                    ClearReason = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    Actor = table.Column<Guid>(type: "uuid", nullable: false),
                    At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StoreLegalHoldEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StoreLegalHoldEvents_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            // New empty tables — transactional CreateIndex is fine.
            migrationBuilder.CreateIndex(
                name: "IX_FiscalArchiveBillingCharges_StoreId_RetainUntil",
                table: "FiscalArchiveBillingCharges",
                columns: new[] { "StoreId", "RetainUntil" });

            migrationBuilder.CreateIndex(
                name: "UQ_FiscalArchiveBillingCharges_SourceChargeId",
                table: "FiscalArchiveBillingCharges",
                column: "SourceChargeId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FiscalArchiveBillingEvents_StoreId_RetainUntil",
                table: "FiscalArchiveBillingEvents",
                columns: new[] { "StoreId", "RetainUntil" });

            migrationBuilder.CreateIndex(
                name: "UQ_FiscalArchiveBillingEvents_SourceEventId",
                table: "FiscalArchiveBillingEvents",
                column: "SourceEventId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FiscalArchiveMpPayments_StoreId_RetainUntil",
                table: "FiscalArchiveMpPayments",
                columns: new[] { "StoreId", "RetainUntil" });

            migrationBuilder.CreateIndex(
                name: "UQ_FiscalArchiveMpPayments_SourcePaymentTransactionId",
                table: "FiscalArchiveMpPayments",
                column: "SourcePaymentTransactionId",
                unique: true,
                filter: "\"SourcePaymentTransactionId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_StoreOperationalPurgeStates_Status_PurgeEligibleAt",
                table: "StoreOperationalPurgeStates",
                columns: new[] { "Status", "PurgeEligibleAt" });

            migrationBuilder.CreateIndex(
                name: "IX_StoreLegalHoldEvents_StoreId_At",
                table: "StoreLegalHoldEvents",
                columns: new[] { "StoreId", "At" });

            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public."StoreLegalHoldEvents_guard"()
                RETURNS trigger
                LANGUAGE plpgsql
                AS $$
                BEGIN
                    IF TG_OP = 'INSERT' THEN
                        RETURN NEW;
                    END IF;
                    RAISE EXCEPTION 'StoreLegalHoldEvents is append-only: % is not allowed', TG_OP
                        USING ERRCODE = '42501';
                END $$;
                """);
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS "trg_StoreLegalHoldEvents_append_only" ON "StoreLegalHoldEvents";
                CREATE TRIGGER "trg_StoreLegalHoldEvents_append_only"
                BEFORE INSERT OR UPDATE OR DELETE ON "StoreLegalHoldEvents"
                FOR EACH ROW EXECUTE FUNCTION public."StoreLegalHoldEvents_guard"();
                """);

            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        GRANT SELECT, INSERT, UPDATE ON TABLE public."StoreOperationalPurgeStates" TO arggon_app;
                        REVOKE DELETE ON TABLE public."StoreOperationalPurgeStates" FROM arggon_app;

                        GRANT SELECT, INSERT ON TABLE public."FiscalArchiveBillingCharges" TO arggon_app;
                        REVOKE UPDATE, DELETE ON TABLE public."FiscalArchiveBillingCharges" FROM arggon_app;

                        GRANT SELECT, INSERT ON TABLE public."FiscalArchiveBillingEvents" TO arggon_app;
                        REVOKE UPDATE, DELETE ON TABLE public."FiscalArchiveBillingEvents" FROM arggon_app;

                        GRANT SELECT, INSERT ON TABLE public."FiscalArchiveMpPayments" TO arggon_app;
                        REVOKE UPDATE, DELETE ON TABLE public."FiscalArchiveMpPayments" FROM arggon_app;

                        GRANT SELECT, INSERT ON TABLE public."StoreLegalHoldEvents" TO arggon_app;
                        REVOKE UPDATE, DELETE ON TABLE public."StoreLegalHoldEvents" FROM arggon_app;
                        REVOKE TRUNCATE, REFERENCES, TRIGGER ON TABLE public."StoreLegalHoldEvents" FROM arggon_app;
                    END IF;
                END $$;
                """);

            // Hot tables may have rows — CREATE INDEX CONCURRENTLY outside the migration txn.
            CreateIndexConcurrently(
                migrationBuilder,
                LegalHoldIndex,
                """CREATE INDEX CONCURRENTLY IF NOT EXISTS "IX_Stores_LegalHold" ON "Stores" ("LegalHold") WHERE "LegalHold" = TRUE;""");

            CreateIndexConcurrently(
                migrationBuilder,
                PurgeEligibilityIndex,
                """CREATE INDEX CONCURRENTLY IF NOT EXISTS "IX_StoreSubscriptions_PurgeEligibility" ON "StoreSubscriptions" ("SuspendedSince") WHERE "Status" = 5;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                $"""DROP INDEX CONCURRENTLY IF EXISTS "{LegalHoldIndex}";""",
                suppressTransaction: true);
            migrationBuilder.Sql(
                $"""DROP INDEX CONCURRENTLY IF EXISTS "{PurgeEligibilityIndex}";""",
                suppressTransaction: true);

            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.Sql("""DROP TRIGGER IF EXISTS "trg_StoreLegalHoldEvents_append_only" ON "StoreLegalHoldEvents";""");
            migrationBuilder.Sql("""DROP FUNCTION IF EXISTS public."StoreLegalHoldEvents_guard"();""");

            migrationBuilder.DropTable(name: "FiscalArchiveBillingCharges");
            migrationBuilder.DropTable(name: "FiscalArchiveBillingEvents");
            migrationBuilder.DropTable(name: "FiscalArchiveMpPayments");
            migrationBuilder.DropTable(name: "StoreLegalHoldEvents");
            migrationBuilder.DropTable(name: "StoreOperationalPurgeStates");

            migrationBuilder.DropColumn(name: "LegalHold", table: "Stores");
            migrationBuilder.DropColumn(name: "LegalHoldReasonCode", table: "Stores");
            migrationBuilder.DropColumn(name: "LegalHoldSetAt", table: "Stores");
            migrationBuilder.DropColumn(name: "LegalHoldSetBy", table: "Stores");
            migrationBuilder.DropColumn(name: "LegalHoldClearedBy", table: "Stores");
            migrationBuilder.DropColumn(name: "LegalHoldClearedAt", table: "Stores");
            migrationBuilder.DropColumn(name: "LegalHoldClearReason", table: "Stores");
        }

        private static void CreateIndexConcurrently(
            MigrationBuilder migrationBuilder,
            string indexName,
            string createSql)
        {
            migrationBuilder.Sql("SET lock_timeout = '5s';", suppressTransaction: true);

            migrationBuilder.Sql(
                $"""
                DO $$
                BEGIN
                    IF NOT pg_try_advisory_lock({AdvisoryLockKey}) THEN
                        RAISE EXCEPTION 'Advisory lock {AdvisoryLockKey} is held; retry once it finishes';
                    END IF;
                END $$;
                """,
                suppressTransaction: true);

            migrationBuilder.Sql(
                $"""
                DO $$
                DECLARE r record;
                BEGIN
                    FOR r IN
                        SELECT c.relname
                        FROM pg_index i
                        JOIN pg_class c ON c.oid = i.indexrelid
                        WHERE c.relname = '{indexName}'
                          AND NOT i.indisvalid
                    LOOP
                        EXECUTE format('ALTER INDEX %I RENAME TO %I', r.relname, r.relname || '_inv1003');
                    END LOOP;
                END $$;
                """,
                suppressTransaction: true);

            migrationBuilder.Sql(
                $"""DROP INDEX CONCURRENTLY IF EXISTS "{indexName}_inv1003";""",
                suppressTransaction: true);

            migrationBuilder.Sql("SET lock_timeout = 0;", suppressTransaction: true);
            migrationBuilder.Sql(createSql, suppressTransaction: true);

            migrationBuilder.Sql(
                $"""
                DO $$
                BEGIN
                    IF NOT EXISTS (
                        SELECT 1
                        FROM pg_index i
                        JOIN pg_class c ON c.oid = i.indexrelid
                        WHERE c.relname = '{indexName}'
                          AND i.indisvalid
                    ) THEN
                        RAISE EXCEPTION '#1003a index {indexName} missing or INVALID after CREATE INDEX CONCURRENTLY';
                    END IF;
                END $$;
                """,
                suppressTransaction: true);

            migrationBuilder.Sql($"SELECT pg_advisory_unlock({AdvisoryLockKey});", suppressTransaction: true);
            migrationBuilder.Sql("RESET lock_timeout;", suppressTransaction: true);
        }
    }
}
