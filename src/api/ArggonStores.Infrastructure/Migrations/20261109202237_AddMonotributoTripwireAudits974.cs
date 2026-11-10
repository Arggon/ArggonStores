using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #974 monotributo tripwire: append-only audit table (track × level × ART day).
    /// Expand-only, reversible Down, lock_timeout 5s. Grants INSERT+SELECT only.
    /// CHECK constraints mirror MonotributoTripwireAudit.Create; MonthsOfHistory is
    /// numeric(18,6) for exact-fraction months (Finance #1255; min ≥ 1 when set).
    /// </summary>
    public partial class AddMonotributoTripwireAudits974 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.CreateTable(
                name: "MonotributoTripwireAudits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EvaluationDateArt = table.Column<DateOnly>(type: "date", nullable: false),
                    Track = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    Level = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    CapLabel = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CapArs = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    MetricValueArs = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    Ratio = table.Column<decimal>(type: "numeric(18,6)", nullable: false),
                    WindowFromArt = table.Column<DateOnly>(type: "date", nullable: false),
                    WindowToArt = table.Column<DateOnly>(type: "date", nullable: false),
                    IsProjection = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    IsAnnualized = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    MonthsOfHistory = table.Column<decimal>(type: "numeric(18,6)", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonotributoTripwireAudits", x => x.Id);
                    table.CheckConstraint(
                        "CK_MonotributoTripwireAudits_Track",
                        "\"Track\" IN ('recategorization','regime-exit','annualized-recategorization','annualized-regime-exit','projection-recategorization','projection-regime-exit')");
                    table.CheckConstraint(
                        "CK_MonotributoTripwireAudits_Level",
                        "\"Level\" IN ('none','watch','urgent','breach')");
                    table.CheckConstraint(
                        "CK_MonotributoTripwireAudits_CapArs",
                        "\"CapArs\" > 0");
                    table.CheckConstraint(
                        "CK_MonotributoTripwireAudits_MetricValueArs",
                        "\"MetricValueArs\" >= 0");
                    table.CheckConstraint(
                        "CK_MonotributoTripwireAudits_Ratio",
                        "\"Ratio\" >= 0");
                    table.CheckConstraint(
                        "CK_MonotributoTripwireAudits_Window",
                        "\"WindowFromArt\" <= \"WindowToArt\"");
                    table.CheckConstraint(
                        "CK_MonotributoTripwireAudits_MonthsOfHistory",
                        "\"MonthsOfHistory\" IS NULL OR \"MonthsOfHistory\" >= 1");
                });

            migrationBuilder.CreateIndex(
                name: "IX_MonotributoTripwireAudits_CreatedAtUtc",
                table: "MonotributoTripwireAudits",
                column: "CreatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "UQ_MonotributoTripwireAudits_Day_Track_Level",
                table: "MonotributoTripwireAudits",
                columns: new[] { "EvaluationDateArt", "Track", "Level" },
                unique: true);

            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public."MonotributoTripwireAudits_guard"()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = pg_catalog, public, pg_temp
                AS $$
                BEGIN
                    IF TG_OP = 'INSERT' THEN
                        RETURN NEW;
                    END IF;
                    IF TG_OP = 'TRUNCATE' THEN
                        RAISE EXCEPTION 'MonotributoTripwireAudits is append-only: TRUNCATE is not allowed'
                            USING ERRCODE = '42501';
                    END IF;
                    RAISE EXCEPTION 'MonotributoTripwireAudits is append-only: % is not allowed', TG_OP
                        USING ERRCODE = '42501';
                END $$;
                """);

            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS "trg_MonotributoTripwireAudits_append_only" ON "MonotributoTripwireAudits";
                CREATE TRIGGER "trg_MonotributoTripwireAudits_append_only"
                BEFORE INSERT OR UPDATE OR DELETE ON "MonotributoTripwireAudits"
                FOR EACH ROW EXECUTE FUNCTION public."MonotributoTripwireAudits_guard"();

                DROP TRIGGER IF EXISTS "trg_MonotributoTripwireAudits_no_truncate" ON "MonotributoTripwireAudits";
                CREATE TRIGGER "trg_MonotributoTripwireAudits_no_truncate"
                BEFORE TRUNCATE ON "MonotributoTripwireAudits"
                FOR EACH STATEMENT EXECUTE FUNCTION public."MonotributoTripwireAudits_guard"();
                """);

            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        REVOKE ALL ON TABLE public."MonotributoTripwireAudits" FROM arggon_app;
                        GRANT SELECT, INSERT ON TABLE public."MonotributoTripwireAudits" TO arggon_app;
                        REVOKE UPDATE, DELETE ON TABLE public."MonotributoTripwireAudits" FROM arggon_app;
                        REVOKE TRUNCATE, REFERENCES, TRIGGER ON TABLE public."MonotributoTripwireAudits" FROM arggon_app;
                    END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            // Same pattern as #1207 / #1215 channel-widen Down: refuse when history exists (ERRCODE 55000).
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM public."MonotributoTripwireAudits") THEN
                        RAISE EXCEPTION
                            '#974 Down refused: MonotributoTripwireAudits rows exist; export and delete MonotributoTripwireAudits rows first, or keep the migration. See docs/runbooks/migrate-before-deploy.md#974-monotributo-tripwire-audit-history'
                            USING ERRCODE = '55000';
                    END IF;
                END $$;
                """);
            migrationBuilder.Sql("""DROP TRIGGER IF EXISTS "trg_MonotributoTripwireAudits_no_truncate" ON "MonotributoTripwireAudits";""");
            migrationBuilder.Sql("""DROP TRIGGER IF EXISTS "trg_MonotributoTripwireAudits_append_only" ON "MonotributoTripwireAudits";""");
            migrationBuilder.Sql("""DROP FUNCTION IF EXISTS public."MonotributoTripwireAudits_guard"();""");
            migrationBuilder.DropTable(name: "MonotributoTripwireAudits");
        }
    }
}
