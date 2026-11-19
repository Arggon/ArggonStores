using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #1195 follow-up (task-1199-drop-constancia-insert-fill; Architect M4 from #1181):
    /// forward-only removal of the temporary INSERT fill trigger and function kept by
    /// <c>20261104143632</c> / <c>20261104150000</c> for the rolling deploy window, once every
    /// prod instance runs a build that always stamps the NOT NULL retention columns
    /// (<c>SubscriptionConstancia.Create</c>; #1184 blocker 7 made DecidedAt/EffectiveAt nullable
    /// and rewrote the fill to RetainUntil-only in <c>20261106004816</c>).
    /// <para>
    /// Ships in the FIRST release after the 2026-11-12 rollout, never in the release that
    /// introduced/served with the fill: this file did not exist on the finished release commit, so
    /// that release's bundle cannot carry it, and the ID sorts after the previous dev tip
    /// <c>20261111220000_DropPaymentTransactionStoreIdFillTrigger1036</c> so the next release's
    /// ordered expected-pending list can make it the last pending wave boundary. The ID alone is
    /// not the protection (EF applies any unrecorded migration); the release manifest is.
    /// </para>
    /// <para>
    /// SQL-only: the model snapshot does not change and the target model equals the tip's (the
    /// Designer is the tip <c>20261111220000</c> Designer with the class and <c>[Migration]</c> id
    /// renamed, so <c>BuildTargetModel</c> stays byte-identical — #1324/#1036 drop precedent).
    /// The Up is idempotent (<c>IF EXISTS</c>): a re-run with the trigger/function already gone is
    /// a no-op. No column or constraint changes: DecidedAt/EffectiveAt stay nullable by design and
    /// RetainUntil stays NOT NULL, so after this drop an INSERT without RetainUntil fails closed
    /// on NOT NULL (SQLSTATE 23502).
    /// </para>
    /// <para>
    /// Down recreates the function and trigger exactly as the tip defines them before this
    /// migration — i.e. the <c>20261106004816</c> Up body (RetainUntil-only fill, same plpgsql
    /// body/defaults, pinned search_path, default function ACL; the function is not SECURITY
    /// DEFINER, so no owner-only REVOKE applies). The #1181-era three-column body is deliberately
    /// NOT restored: it would re-inject request-time DecidedAt/EffectiveAt into pending rows and
    /// reintroduce the #1184 blocker-7 bug.
    /// </para>
    /// </summary>
    public partial class DropSubscriptionConstanciaInsertFill1195 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            // Idempotent metadata-only drop (brief ACCESS EXCLUSIVE on the trigger). The fill is
            // gone on the first apply; a re-run is a no-op. The columns/constraints are untouched.
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS trg_subscription_constancia_retention_insert_fill
                    ON public."SubscriptionConstancias";
                DROP FUNCTION IF EXISTS public.subscription_constancia_retention_insert_fill();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            // Byte-for-byte the current (post-#1184) fill definition: RetainUntil-only fill in the
            // ART calendar; DecidedAt/EffectiveAt are intentionally left NULL for pending rows.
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
