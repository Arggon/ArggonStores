using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #745 B2 retention contract: SET DecidedAt/EffectiveAt/RetainUntil NOT NULL.
    /// Keeps the temporary INSERT fill trigger for the rolling deploy window (Architect M4 reopen):
    /// migrate-before-deploy leaves the old API revision serving until the new revision is active,
    /// so dropping the fill here would let old-build inserts omit DecidedAt/EffectiveAt/RetainUntil
    /// and fail NOT NULL. Drop the fill in a later post-rollout contract (follow-up / #1184 cleanup;
    /// this PR does not edit #1184). Sorts after #1180 (20261104145407). Applied in the same
    /// <c>database update</c> as Expand (143632) — SET NOT NULL hardens the catalog while the fill
    /// still covers old-build inserts.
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

            // Fill trigger was never dropped in Up (Architect M4); leave it in place.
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
