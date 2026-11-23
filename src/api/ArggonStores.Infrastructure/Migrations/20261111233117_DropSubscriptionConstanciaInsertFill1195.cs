using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{

































    public partial class DropSubscriptionConstanciaInsertFill1195 : Migration
    {

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");



            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS trg_subscription_constancia_retention_insert_fill
                    ON public."SubscriptionConstancias";
                DROP FUNCTION IF EXISTS public.subscription_constancia_retention_insert_fill();
                """);
        }


        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");



            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public.subscription_constancia_retention_insert_fill()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = pg_catalog, public
                AS $fn$
                BEGIN
                    IF NEW."RetainUntil" IS NULL THEN
                        NEW."RetainUntil" := (
                            (NEW."CreatedAt" AT TIME ZONE 'America/Argentina/Buenos_Aires')::date
                            + INTERVAL '5 years'
                        )::date;
                    END IF;
                    RETURN NEW;
                END
                $fn$;

                DROP TRIGGER IF EXISTS trg_subscription_constancia_retention_insert_fill
                    ON public."SubscriptionConstancias";
                CREATE TRIGGER trg_subscription_constancia_retention_insert_fill
                    BEFORE INSERT ON public."SubscriptionConstancias"
                    FOR EACH ROW
                    EXECUTE FUNCTION public.subscription_constancia_retention_insert_fill();
                """);
        }
    }
}
