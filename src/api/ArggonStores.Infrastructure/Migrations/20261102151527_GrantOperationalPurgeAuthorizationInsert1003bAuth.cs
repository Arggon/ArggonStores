using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #1003b-auth / F20: grant arggon_app INSERT on OperationalPurgeAuthorizations now that the
    /// PlatformAdmin + RequireRecentStepUp mint endpoint ships. Keeps SELECT + column UPDATE
    /// (ConsumedAt, RunId); DELETE/TRUNCATE still revoked. Expand-only; reversible Down.
    /// </summary>
    public partial class GrantOperationalPurgeAuthorizationInsert1003bAuth : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        GRANT INSERT ON TABLE public."OperationalPurgeAuthorizations" TO arggon_app;
                        -- Re-assert consume-only UPDATE + no DELETE/TRUNCATE (idempotent).
                        GRANT SELECT ON TABLE public."OperationalPurgeAuthorizations" TO arggon_app;
                        GRANT UPDATE ("ConsumedAt", "RunId") ON TABLE public."OperationalPurgeAuthorizations" TO arggon_app;
                        REVOKE DELETE ON TABLE public."OperationalPurgeAuthorizations" FROM arggon_app;
                        REVOKE TRUNCATE, REFERENCES, TRIGGER ON TABLE public."OperationalPurgeAuthorizations" FROM arggon_app;
                    END IF;
                END $$;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        REVOKE INSERT ON TABLE public."OperationalPurgeAuthorizations" FROM arggon_app;
                    END IF;
                END $$;
                """);
        }
    }
}
