using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #1003b: OperationalPurgeStepAudits + Data hardening lows (search_path on
    /// append-only guard; REVOKE TRUNCATE/REFERENCES/TRIGGER on FiscalArchive*;
    /// BEFORE TRUNCATE statement triggers on append-only tables).
    /// Expand-only, reversible Down, lock_timeout 5s.
    /// </summary>
    public partial class AddOperationalPurgeStepAudit1003b : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.CreateTable(
                name: "OperationalPurgeStepAudits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreId = table.Column<Guid>(type: "uuid", nullable: false),
                    Step = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    CountsJson = table.Column<string>(type: "jsonb", nullable: true),
                    At = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ActorOrJobId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    CorrelationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Success = table.Column<bool>(type: "boolean", nullable: false),
                    ErrorCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    DryRun = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OperationalPurgeStepAudits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OperationalPurgeStepAudits_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OperationalPurgeStepAudits_CorrelationId",
                table: "OperationalPurgeStepAudits",
                column: "CorrelationId");

            migrationBuilder.CreateIndex(
                name: "IX_OperationalPurgeStepAudits_StoreId_At",
                table: "OperationalPurgeStepAudits",
                columns: new[] { "StoreId", "At" });

            // Append-only: same pattern as StoreLegalHoldEvents.
            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public."OperationalPurgeStepAudits_guard"()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = public, pg_temp
                AS $$
                BEGIN
                    IF TG_OP = 'INSERT' THEN
                        RETURN NEW;
                    END IF;
                    IF TG_OP = 'TRUNCATE' THEN
                        RAISE EXCEPTION 'OperationalPurgeStepAudits is append-only: TRUNCATE is not allowed'
                            USING ERRCODE = '42501';
                    END IF;
                    RAISE EXCEPTION 'OperationalPurgeStepAudits is append-only: % is not allowed', TG_OP
                        USING ERRCODE = '42501';
                END $$;
                """);

            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS "trg_OperationalPurgeStepAudits_append_only" ON "OperationalPurgeStepAudits";
                CREATE TRIGGER "trg_OperationalPurgeStepAudits_append_only"
                BEFORE INSERT OR UPDATE OR DELETE ON "OperationalPurgeStepAudits"
                FOR EACH ROW EXECUTE FUNCTION public."OperationalPurgeStepAudits_guard"();

                DROP TRIGGER IF EXISTS "trg_OperationalPurgeStepAudits_no_truncate" ON "OperationalPurgeStepAudits";
                CREATE TRIGGER "trg_OperationalPurgeStepAudits_no_truncate"
                BEFORE TRUNCATE ON "OperationalPurgeStepAudits"
                FOR EACH STATEMENT EXECUTE FUNCTION public."OperationalPurgeStepAudits_guard"();
                """);

            // Data low: SET search_path on existing legal-hold guard function.
            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public."StoreLegalHoldEvents_guard"()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = public, pg_temp
                AS $$
                BEGIN
                    IF TG_OP = 'INSERT' THEN
                        RETURN NEW;
                    END IF;
                    IF TG_OP = 'TRUNCATE' THEN
                        RAISE EXCEPTION 'StoreLegalHoldEvents is append-only: TRUNCATE is not allowed'
                            USING ERRCODE = '42501';
                    END IF;
                    RAISE EXCEPTION 'StoreLegalHoldEvents is append-only: % is not allowed', TG_OP
                        USING ERRCODE = '42501';
                END $$;
                """);

            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS "trg_StoreLegalHoldEvents_no_truncate" ON "StoreLegalHoldEvents";
                CREATE TRIGGER "trg_StoreLegalHoldEvents_no_truncate"
                BEFORE TRUNCATE ON "StoreLegalHoldEvents"
                FOR EACH STATEMENT EXECUTE FUNCTION public."StoreLegalHoldEvents_guard"();
                """);


            // Data low: BEFORE TRUNCATE statement triggers on FiscalArchive* (append-only).
            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public."FiscalArchive_no_truncate_guard"()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = public, pg_temp
                AS $$
                BEGIN
                    RAISE EXCEPTION '% is append-only: TRUNCATE is not allowed', TG_TABLE_NAME
                        USING ERRCODE = '42501';
                END $$;
                """);

            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS "trg_FiscalArchiveBillingCharges_no_truncate" ON "FiscalArchiveBillingCharges";
                CREATE TRIGGER "trg_FiscalArchiveBillingCharges_no_truncate"
                BEFORE TRUNCATE ON "FiscalArchiveBillingCharges"
                FOR EACH STATEMENT EXECUTE FUNCTION public."FiscalArchive_no_truncate_guard"();

                DROP TRIGGER IF EXISTS "trg_FiscalArchiveBillingEvents_no_truncate" ON "FiscalArchiveBillingEvents";
                CREATE TRIGGER "trg_FiscalArchiveBillingEvents_no_truncate"
                BEFORE TRUNCATE ON "FiscalArchiveBillingEvents"
                FOR EACH STATEMENT EXECUTE FUNCTION public."FiscalArchive_no_truncate_guard"();

                DROP TRIGGER IF EXISTS "trg_FiscalArchiveMpPayments_no_truncate" ON "FiscalArchiveMpPayments";
                CREATE TRIGGER "trg_FiscalArchiveMpPayments_no_truncate"
                BEFORE TRUNCATE ON "FiscalArchiveMpPayments"
                FOR EACH STATEMENT EXECUTE FUNCTION public."FiscalArchive_no_truncate_guard"();
                """);

            // Data low: defensive REVOKE TRUNCATE/REFERENCES/TRIGGER on FiscalArchive* + audit.
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        GRANT SELECT, INSERT ON TABLE public."OperationalPurgeStepAudits" TO arggon_app;
                        REVOKE UPDATE, DELETE ON TABLE public."OperationalPurgeStepAudits" FROM arggon_app;
                        REVOKE TRUNCATE, REFERENCES, TRIGGER ON TABLE public."OperationalPurgeStepAudits" FROM arggon_app;

                        REVOKE TRUNCATE, REFERENCES, TRIGGER ON TABLE public."FiscalArchiveBillingCharges" FROM arggon_app;
                        REVOKE TRUNCATE, REFERENCES, TRIGGER ON TABLE public."FiscalArchiveBillingEvents" FROM arggon_app;
                        REVOKE TRUNCATE, REFERENCES, TRIGGER ON TABLE public."FiscalArchiveMpPayments" FROM arggon_app;
                    END IF;
                END $$;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.Sql("""DROP TRIGGER IF EXISTS "trg_FiscalArchiveBillingCharges_no_truncate" ON "FiscalArchiveBillingCharges";""");
            migrationBuilder.Sql("""DROP TRIGGER IF EXISTS "trg_FiscalArchiveBillingEvents_no_truncate" ON "FiscalArchiveBillingEvents";""");
            migrationBuilder.Sql("""DROP TRIGGER IF EXISTS "trg_FiscalArchiveMpPayments_no_truncate" ON "FiscalArchiveMpPayments";""");
            migrationBuilder.Sql("""DROP FUNCTION IF EXISTS public."FiscalArchive_no_truncate_guard"();""");
            migrationBuilder.Sql("""DROP TRIGGER IF EXISTS "trg_StoreLegalHoldEvents_no_truncate" ON "StoreLegalHoldEvents";""");
            migrationBuilder.Sql("""DROP TRIGGER IF EXISTS "trg_OperationalPurgeStepAudits_no_truncate" ON "OperationalPurgeStepAudits";""");
            migrationBuilder.Sql("""DROP TRIGGER IF EXISTS "trg_OperationalPurgeStepAudits_append_only" ON "OperationalPurgeStepAudits";""");
            migrationBuilder.Sql("""DROP FUNCTION IF EXISTS public."OperationalPurgeStepAudits_guard"();""");

            // Restore prior legal-hold guard body without SET search_path (1003a shape).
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

            migrationBuilder.DropTable(name: "OperationalPurgeStepAudits");
        }
    }
}
