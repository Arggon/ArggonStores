using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #745 B2 / #1184 flag-on blocker 7: a pending arrepentimiento must not store a false decision
    /// date. <c>DecidedAt</c>/<c>EffectiveAt</c> become nullable; the request-time placeholder
    /// (DecidedAt = EffectiveAt = RequestedAt on the version-1 row) is cleared for rows whose refund
    /// is still pending (approved charge with RefundPending=true). Decided rows keep their dates and
    /// the settle-time version-2 row is appended as before. Legal/Architect L1 / Reviewer L-d.
    /// </summary>
    public partial class ConstanciaDecidedNullable745 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<DateTime>(
                name: "EffectiveAt",
                table: "SubscriptionConstancias",
                type: "timestamp with time zone",
                nullable: true,
                oldClrType: typeof(DateTime),
                oldType: "timestamp with time zone");

            migrationBuilder.AlterColumn<DateTime>(
                name: "DecidedAt",
                table: "SubscriptionConstancias",
                type: "timestamp with time zone",
                nullable: true,
                oldClrType: typeof(DateTime),
                oldType: "timestamp with time zone");

            // Clear the request-time placeholder only where the refund is genuinely still pending:
            // version-1 arrepentimiento rows with DecidedAt = EffectiveAt = RequestedAt AND an
            // approved charge still flagged RefundPending. Rows decided immediately (no pending
            // refund) keep their real decision timestamps.
            migrationBuilder.Sql(
                """
                SET LOCAL lock_timeout = '5s';

                -- The retention freeze trigger rejects any change once DecidedAt is set. Clearing a
                -- request-time placeholder is the one lawful correction, so the trigger is disabled
                -- for this backfill only (owner/migrator connection; ENABLE restores it atomically).
                ALTER TABLE public."SubscriptionConstancias"
                    DISABLE TRIGGER trg_subscription_constancia_retention_freeze;

                UPDATE public."SubscriptionConstancias" c
                SET "DecidedAt" = NULL,
                    "EffectiveAt" = NULL
                WHERE c."Kind" = 'Arrepentimiento'
                  AND c."Version" = 1
                  AND c."DecidedAt" IS NOT NULL
                  AND c."DecidedAt" = c."RequestedAt"
                  AND c."EffectiveAt" = c."DecidedAt"
                  AND EXISTS (
                      SELECT 1
                      FROM public."SubscriptionCharges" ch
                      WHERE ch."StoreSubscriptionId" = c."StoreSubscriptionId"
                        AND ch."RefundPending" = TRUE
                        AND ch."Status" = 'Approved'
                  );

                ALTER TABLE public."SubscriptionConstancias"
                    ENABLE TRIGGER trg_subscription_constancia_retention_freeze;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Restore the pre-745 placeholder shape before re-imposing NOT NULL.
            migrationBuilder.Sql(
                """
                SET LOCAL lock_timeout = '5s';

                UPDATE public."SubscriptionConstancias"
                SET "DecidedAt" = COALESCE("DecidedAt", "RequestedAt"),
                    "EffectiveAt" = COALESCE("EffectiveAt", "DecidedAt", "RequestedAt")
                WHERE "DecidedAt" IS NULL OR "EffectiveAt" IS NULL;
                """);

            migrationBuilder.AlterColumn<DateTime>(
                name: "EffectiveAt",
                table: "SubscriptionConstancias",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified),
                oldClrType: typeof(DateTime),
                oldType: "timestamp with time zone",
                oldNullable: true);

            migrationBuilder.AlterColumn<DateTime>(
                name: "DecidedAt",
                table: "SubscriptionConstancias",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified),
                oldClrType: typeof(DateTime),
                oldType: "timestamp with time zone",
                oldNullable: true);
        }
    }
}
