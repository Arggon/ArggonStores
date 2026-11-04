using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #745 B2 retention contract: SET DecidedAt/EffectiveAt/RetainUntil NOT NULL and drop the
    /// temporary INSERT fill trigger. Sorts after #1180 (20261104145407) so expand grants/schema
    /// land first when #1180 merges. Applied in the same <c>database update</c> as Expand (143632) —
    /// not a separately gated post-deploy step. Same-deploy is safe: Expand already installs the
    /// insert-fill trigger and validated IS NOT NULL CHECKs, so older API instances cannot insert
    /// nulls; SET NOT NULL only hardens the catalog (Architect M4 / Reviewer L-2 honest note).
    /// </summary>
    public partial class SubscriptionConstanciaRetentionContract745B2 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """
                -- Preconditions: expand migration validated IS NOT NULL CHECKs; fill trigger still present.
                ALTER TABLE public."SubscriptionConstancias"
                    ALTER COLUMN "DecidedAt" SET NOT NULL,
                    ALTER COLUMN "EffectiveAt" SET NOT NULL,
                    ALTER COLUMN "RetainUntil" SET NOT NULL;
                """);

            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """
                ALTER TABLE public."SubscriptionConstancias"
                    DROP CONSTRAINT IF EXISTS "CK_SubscriptionConstancias_DecidedAt_NotNull";
                ALTER TABLE public."SubscriptionConstancias"
                    DROP CONSTRAINT IF EXISTS "CK_SubscriptionConstancias_EffectiveAt_NotNull";
                ALTER TABLE public."SubscriptionConstancias"
                    DROP CONSTRAINT IF EXISTS "CK_SubscriptionConstancias_RetainUntil_NotNull";
                DROP TRIGGER IF EXISTS trg_subscription_constancia_retention_insert_fill
                    ON public."SubscriptionConstancias";
                DROP FUNCTION IF EXISTS public.subscription_constancia_retention_insert_fill();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """
                ALTER TABLE public."SubscriptionConstancias"
                    ALTER COLUMN "DecidedAt" DROP NOT NULL,
                    ALTER COLUMN "EffectiveAt" DROP NOT NULL,
                    ALTER COLUMN "RetainUntil" DROP NOT NULL;
                """);

            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public.subscription_constancia_retention_insert_fill()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = pg_catalog, public
                AS $fn$
                BEGIN
                    IF NEW."DecidedAt" IS NULL THEN
                        NEW."DecidedAt" := NEW."RequestedAt";
                    END IF;
                    IF NEW."EffectiveAt" IS NULL THEN
                        NEW."EffectiveAt" := COALESCE(NEW."DecidedAt", NEW."RequestedAt");
                    END IF;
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

                -- ADD … NOT VALID in this short transaction (ACCESS EXCLUSIVE released at commit).
                ALTER TABLE public."SubscriptionConstancias"
                    DROP CONSTRAINT IF EXISTS "CK_SubscriptionConstancias_DecidedAt_NotNull";
                ALTER TABLE public."SubscriptionConstancias"
                    ADD CONSTRAINT "CK_SubscriptionConstancias_DecidedAt_NotNull"
                    CHECK ("DecidedAt" IS NOT NULL) NOT VALID;
                ALTER TABLE public."SubscriptionConstancias"
                    DROP CONSTRAINT IF EXISTS "CK_SubscriptionConstancias_EffectiveAt_NotNull";
                ALTER TABLE public."SubscriptionConstancias"
                    ADD CONSTRAINT "CK_SubscriptionConstancias_EffectiveAt_NotNull"
                    CHECK ("EffectiveAt" IS NOT NULL) NOT VALID;
                ALTER TABLE public."SubscriptionConstancias"
                    DROP CONSTRAINT IF EXISTS "CK_SubscriptionConstancias_RetainUntil_NotNull";
                ALTER TABLE public."SubscriptionConstancias"
                    ADD CONSTRAINT "CK_SubscriptionConstancias_RetainUntil_NotNull"
                    CHECK ("RetainUntil" IS NOT NULL) NOT VALID;
                """);

            // VALIDATE in a later transaction (SHARE UPDATE EXCLUSIVE only; Reviewer N1).
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """
                ALTER TABLE public."SubscriptionConstancias"
                    VALIDATE CONSTRAINT "CK_SubscriptionConstancias_DecidedAt_NotNull";
                ALTER TABLE public."SubscriptionConstancias"
                    VALIDATE CONSTRAINT "CK_SubscriptionConstancias_EffectiveAt_NotNull";
                ALTER TABLE public."SubscriptionConstancias"
                    VALIDATE CONSTRAINT "CK_SubscriptionConstancias_RetainUntil_NotNull";
                """);
        }
    }
}
