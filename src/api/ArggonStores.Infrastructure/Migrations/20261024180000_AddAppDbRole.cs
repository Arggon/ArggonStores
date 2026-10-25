using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #853 (#815 T0a, ADR-0008): non-owner app role. Tables stay owned by the migrator
    /// identity that runs this migration (#820). The API's login is granted membership in the
    /// NOLOGIN group role <c>arggon_app</c> by DevOps, never in the migrator/owner role.
    /// <list type="bullet">
    /// <item>Creates <c>arggon_app</c> NOLOGIN if it is missing. That needs CREATEROLE; if the
    /// role was created beforehand, the migration needs no extra right.</item>
    /// <item>Existing tables: SELECT, INSERT, UPDATE, DELETE, except the append-only
    /// <c>OrderAttentionHistory</c> (SELECT, INSERT) and <c>__EFMigrationsHistory</c>
    /// (SELECT). No TRUNCATE, REFERENCES, TRIGGER or DDL. Sequences get USAGE and SELECT.</item>
    /// <item>Default privileges for the migrator: a table created by a later migration gives
    /// the app SELECT and INSERT only. UPDATE/DELETE must be granted per table, explicitly,
    /// in that table's migration.</item>
    /// </list>
    /// No lock beyond a catalog update (GRANT takes no table lock that blocks DML). No data
    /// change. Every statement is idempotent, so a re-run is safe. Down revokes the grants and
    /// default privileges. It keeps the role, because roles are cluster-wide and may hold
    /// members or grants in other databases. Drop it by hand if needed.
    /// </summary>
    public partial class AddAppDbRole : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        CREATE ROLE arggon_app NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS;
                    END IF;
                EXCEPTION
                    -- Roles are cluster-wide: a parallel migration of another database may
                    -- create it between the check and the CREATE.
                    WHEN duplicate_object OR unique_violation THEN NULL;
                END
                $$;
                """);
            migrationBuilder.Sql("""
                GRANT USAGE ON SCHEMA public TO arggon_app;
                GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO arggon_app;
                REVOKE UPDATE, DELETE ON TABLE public."OrderAttentionHistory" FROM arggon_app;
                REVOKE INSERT, UPDATE, DELETE ON TABLE public."__EFMigrationsHistory" FROM arggon_app;
                REVOKE TRUNCATE, REFERENCES, TRIGGER ON ALL TABLES IN SCHEMA public FROM arggon_app;
                GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA public TO arggon_app;
                ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA public GRANT SELECT, INSERT ON TABLES TO arggon_app;
                ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA public GRANT USAGE, SELECT ON SEQUENCES TO arggon_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA public REVOKE ALL ON TABLES FROM arggon_app;
                        ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA public REVOKE ALL ON SEQUENCES FROM arggon_app;
                        REVOKE ALL ON ALL TABLES IN SCHEMA public FROM arggon_app;
                        REVOKE ALL ON ALL SEQUENCES IN SCHEMA public FROM arggon_app;
                        REVOKE USAGE ON SCHEMA public FROM arggon_app;
                    END IF;
                END
                $$;
                """);
        }
    }
}
