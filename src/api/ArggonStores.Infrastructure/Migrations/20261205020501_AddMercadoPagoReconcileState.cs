using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    public partial class AddMercadoPagoReconcileState : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.Sql(
                """
                CREATE TABLE public."MercadoPagoReconcileStates" (
                    "Id" integer NOT NULL,
                    "LastOkAtUtc" timestamp with time zone,
                    "LastErrorAtUtc" timestamp with time zone,
                    "DriftSweeps" integer NOT NULL DEFAULT 0,
                    CONSTRAINT "PK_MercadoPagoReconcileStates" PRIMARY KEY ("Id"),
                    CONSTRAINT "CK_MercadoPagoReconcileStates_Id" CHECK ("Id" = 1),
                    CONSTRAINT "CK_MercadoPagoReconcileStates_DriftSweeps" CHECK ("DriftSweeps" >= 0)
                );
                """);

            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        GRANT SELECT, INSERT, UPDATE ON TABLE public."MercadoPagoReconcileStates" TO arggon_app;
                    END IF;
                END
                $$;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.Sql(
                """
                DROP TABLE public."MercadoPagoReconcileStates";
                """);
        }
    }
}
