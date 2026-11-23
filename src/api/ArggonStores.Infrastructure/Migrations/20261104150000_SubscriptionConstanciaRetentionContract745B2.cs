using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{










    public partial class SubscriptionConstanciaRetentionContract745B2 : Migration
    {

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
                -- Drop the IS NOT NULL CHECKs now redundant with column NOT NULL.
                -- Keep trg_subscription_constancia_retention_insert_fill + function (Architect M4):
                -- rolling deploy still serves old API until the new revision is healthy.
                ALTER TABLE public."SubscriptionConstancias"
                    DROP CONSTRAINT IF EXISTS "CK_SubscriptionConstancias_DecidedAt_NotNull";
                ALTER TABLE public."SubscriptionConstancias"
                    DROP CONSTRAINT IF EXISTS "CK_SubscriptionConstancias_EffectiveAt_NotNull";
                ALTER TABLE public."SubscriptionConstancias"
                    DROP CONSTRAINT IF EXISTS "CK_SubscriptionConstancias_RetainUntil_NotNull";
                """);
        }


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
