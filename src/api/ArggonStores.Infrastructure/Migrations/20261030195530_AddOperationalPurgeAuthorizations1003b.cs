using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #1003b Security P2-1: OperationalPurgeAuthorizations + ConsumedAuthorizationId.
    /// Create endpoint deferred to follow-up slice 1003b-auth (Gonzalo decision A:
    /// PlatformAdmin + step-up MFA, ExpiresAt = ApprovedAt + 24h). Expand-only.
    /// arggon_app: SELECT + UPDATE(ConsumedAt, RunId) only — no INSERT until 1003b-auth.
    /// </summary>
    public partial class AddOperationalPurgeAuthorizations1003b : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<Guid>(
                name: "ConsumedAuthorizationId",
                table: "StoreOperationalPurgeStates",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "OperationalPurgeAuthorizations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreId = table.Column<Guid>(type: "uuid", nullable: false),
                    ApprovedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    ApprovedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Reason = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ConsumedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    RunId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OperationalPurgeAuthorizations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OperationalPurgeAuthorizations_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OperationalPurgeAuthorizations_StoreId_ExpiresAt",
                table: "OperationalPurgeAuthorizations",
                columns: new[] { "StoreId", "ExpiresAt" });

            migrationBuilder.CreateIndex(
                name: "IX_OperationalPurgeAuthorizations_StoreId_Unconsumed",
                table: "OperationalPurgeAuthorizations",
                column: "StoreId",
                filter: "\"ConsumedAt\" IS NULL");

            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public."OperationalPurgeAuthorizations_guard"()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = public, pg_temp
                AS $$
                BEGIN
                    IF TG_OP = 'INSERT' THEN
                        RETURN NEW;
                    END IF;
                    IF TG_OP = 'TRUNCATE' THEN
                        RAISE EXCEPTION 'OperationalPurgeAuthorizations: TRUNCATE is not allowed'
                            USING ERRCODE = '42501';
                    END IF;
                    IF TG_OP = 'DELETE' THEN
                        RAISE EXCEPTION 'OperationalPurgeAuthorizations: DELETE is not allowed'
                            USING ERRCODE = '42501';
                    END IF;
                    IF TG_OP = 'UPDATE' THEN
                        IF OLD."ConsumedAt" IS NULL
                           AND NEW."ConsumedAt" IS NOT NULL
                           AND OLD."Id" = NEW."Id"
                           AND OLD."StoreId" = NEW."StoreId"
                           AND OLD."ApprovedBy" = NEW."ApprovedBy"
                           AND OLD."ApprovedAt" = NEW."ApprovedAt"
                           AND OLD."ExpiresAt" = NEW."ExpiresAt"
                           AND OLD."Reason" = NEW."Reason" THEN
                            RETURN NEW;
                        END IF;
                        RAISE EXCEPTION 'OperationalPurgeAuthorizations: only consume UPDATE is allowed'
                            USING ERRCODE = '42501';
                    END IF;
                    RAISE EXCEPTION 'OperationalPurgeAuthorizations: % is not allowed', TG_OP
                        USING ERRCODE = '42501';
                END $$;
                """);

            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS "trg_OperationalPurgeAuthorizations_guard" ON "OperationalPurgeAuthorizations";
                CREATE TRIGGER "trg_OperationalPurgeAuthorizations_guard"
                BEFORE INSERT OR UPDATE OR DELETE ON "OperationalPurgeAuthorizations"
                FOR EACH ROW EXECUTE FUNCTION public."OperationalPurgeAuthorizations_guard"();

                DROP TRIGGER IF EXISTS "trg_OperationalPurgeAuthorizations_no_truncate" ON "OperationalPurgeAuthorizations";
                CREATE TRIGGER "trg_OperationalPurgeAuthorizations_no_truncate"
                BEFORE TRUNCATE ON "OperationalPurgeAuthorizations"
                FOR EACH STATEMENT EXECUTE FUNCTION public."OperationalPurgeAuthorizations_guard"();
                """);

            // Fail-closed until 1003b-auth: app may SELECT + consume (UPDATE ConsumedAt/RunId only).
            // No INSERT — minting authorizations is out-of-band / PlatformAdmin endpoint later.
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        REVOKE ALL ON TABLE public."OperationalPurgeAuthorizations" FROM arggon_app;
                        GRANT SELECT ON TABLE public."OperationalPurgeAuthorizations" TO arggon_app;
                        GRANT UPDATE ("ConsumedAt", "RunId") ON TABLE public."OperationalPurgeAuthorizations" TO arggon_app;
                        REVOKE INSERT, DELETE ON TABLE public."OperationalPurgeAuthorizations" FROM arggon_app;
                        REVOKE TRUNCATE, REFERENCES, TRIGGER ON TABLE public."OperationalPurgeAuthorizations" FROM arggon_app;
                    END IF;
                END $$;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.Sql("""DROP TRIGGER IF EXISTS "trg_OperationalPurgeAuthorizations_no_truncate" ON "OperationalPurgeAuthorizations";""");
            migrationBuilder.Sql("""DROP TRIGGER IF EXISTS "trg_OperationalPurgeAuthorizations_guard" ON "OperationalPurgeAuthorizations";""");
            migrationBuilder.Sql("""DROP FUNCTION IF EXISTS public."OperationalPurgeAuthorizations_guard"();""");

            migrationBuilder.DropTable(name: "OperationalPurgeAuthorizations");

            migrationBuilder.DropColumn(
                name: "ConsumedAuthorizationId",
                table: "StoreOperationalPurgeStates");
        }
    }
}
