using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations;

public partial class _20261216000000_GrantAppRoleOrderWithdrawalAndProductImages : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
        migrationBuilder.Sql(
            """
            DO $$
            BEGIN
                IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                    GRANT UPDATE ON TABLE public."OrderWithdrawalRequests" TO arggon_app;
                    GRANT UPDATE, DELETE ON TABLE public."ProductImages" TO arggon_app;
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
                    REVOKE UPDATE ON TABLE public."OrderWithdrawalRequests" FROM arggon_app;
                    REVOKE UPDATE, DELETE ON TABLE public."ProductImages" FROM arggon_app;
                END IF;
            END $$;
            """);
    }
}
