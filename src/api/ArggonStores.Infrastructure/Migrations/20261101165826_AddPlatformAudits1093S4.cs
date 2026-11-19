using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #1093 S4 / ADR-0010 F7/F16/M6 — insert-only PlatformAudits (grants + append-only trigger).
    /// Expand-only, reversible Down, lock_timeout 5s.
    /// </summary>
    public partial class AddPlatformAudits1093S4 : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.CreateTable(
                name: "PlatformAudits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ActorOid = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ActorTid = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Action = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ResourceType = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ResourceId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AuthTime = table.Column<long>(type: "bigint", nullable: true),
                    AmrSummary = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    AcrsSummary = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    Reason = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    CorrelationId = table.Column<Guid>(type: "uuid", nullable: false),
                    BeforeJson = table.Column<string>(type: "jsonb", nullable: true),
                    AfterJson = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformAudits", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PlatformAudits_ActorOid",
                table: "PlatformAudits",
                column: "ActorOid");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformAudits_ActorTid",
                table: "PlatformAudits",
                column: "ActorTid");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformAudits_AtUtc",
                table: "PlatformAudits",
                column: "AtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformAudits_CorrelationId",
                table: "PlatformAudits",
                column: "CorrelationId");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformAudits_Resource_AtUtc",
                table: "PlatformAudits",
                columns: new[] { "ResourceType", "ResourceId", "AtUtc" });

            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public."PlatformAudits_guard"()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = public, pg_temp
                AS $$
                BEGIN
                    IF TG_OP = 'INSERT' THEN
                        RETURN NEW;
                    END IF;
                    IF TG_OP = 'TRUNCATE' THEN
                        RAISE EXCEPTION 'PlatformAudits is append-only: TRUNCATE is not allowed'
                            USING ERRCODE = '42501';
                    END IF;
                    RAISE EXCEPTION 'PlatformAudits is append-only: % is not allowed', TG_OP
                        USING ERRCODE = '42501';
                END $$;
                """);

            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS "trg_PlatformAudits_append_only" ON "PlatformAudits";
                CREATE TRIGGER "trg_PlatformAudits_append_only"
                BEFORE INSERT OR UPDATE OR DELETE ON "PlatformAudits"
                FOR EACH ROW EXECUTE FUNCTION public."PlatformAudits_guard"();

                DROP TRIGGER IF EXISTS "trg_PlatformAudits_no_truncate" ON "PlatformAudits";
                CREATE TRIGGER "trg_PlatformAudits_no_truncate"
                BEFORE TRUNCATE ON "PlatformAudits"
                FOR EACH STATEMENT EXECUTE FUNCTION public."PlatformAudits_guard"();
                """);

            // arggon_app: INSERT + SELECT only; UPDATE/DELETE/TRUNCATE revoked (M6).
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        REVOKE ALL ON TABLE public."PlatformAudits" FROM arggon_app;
                        GRANT SELECT, INSERT ON TABLE public."PlatformAudits" TO arggon_app;
                        REVOKE UPDATE, DELETE ON TABLE public."PlatformAudits" FROM arggon_app;
                        REVOKE TRUNCATE, REFERENCES, TRIGGER ON TABLE public."PlatformAudits" FROM arggon_app;
                    END IF;
                END $$;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""DROP TRIGGER IF EXISTS "trg_PlatformAudits_no_truncate" ON "PlatformAudits";""");
            migrationBuilder.Sql("""DROP TRIGGER IF EXISTS "trg_PlatformAudits_append_only" ON "PlatformAudits";""");
            migrationBuilder.Sql("""DROP FUNCTION IF EXISTS public."PlatformAudits_guard"();""");
            migrationBuilder.DropTable(name: "PlatformAudits");
        }
    }
}
