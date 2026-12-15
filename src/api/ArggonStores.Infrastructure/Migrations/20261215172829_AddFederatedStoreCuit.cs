using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations;

public partial class _20261215172829_AddFederatedStoreCuit : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

        migrationBuilder.AddColumn<string>(
            name: "Cuit",
            table: "FederatedStores",
            type: "character varying(11)",
            maxLength: 11,
            nullable: true);

        migrationBuilder.Sql(
            """
            DO $$
            BEGIN
                IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                    GRANT SELECT, INSERT, UPDATE ON TABLE public."FederatedStores" TO arggon_app;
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
                    REVOKE UPDATE ON TABLE public."FederatedStores" FROM arggon_app;
                END IF;
            END $$;
            """);

        migrationBuilder.DropColumn(
            name: "Cuit",
            table: "FederatedStores");
    }
}
