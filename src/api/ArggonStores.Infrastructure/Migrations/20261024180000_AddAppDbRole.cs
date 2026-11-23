using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{



















    public partial class AddAppDbRole : Migration
    {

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
