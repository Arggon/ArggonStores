using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{







    public partial class ConstanciaDecidedNullable745 : Migration
    {

        protected override void Up(MigrationBuilder migrationBuilder)
        {

            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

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
                """);





            migrationBuilder.Sql(
                """
                SET LOCAL lock_timeout = '5s';

                -- The retention freeze trigger rejects any change once DecidedAt is set. Clearing a
                -- request-time placeholder is the one lawful correction, so the trigger is disabled
                -- for this backfill only (owner/migrator connection; ENABLE restores it atomically).
                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1 FROM pg_trigger
                        WHERE tgname = 'trg_subscription_constancia_retention_freeze'
                          AND tgrelid = 'public."SubscriptionConstancias"'::regclass
                    ) THEN
                        EXECUTE 'ALTER TABLE public."SubscriptionConstancias" DISABLE TRIGGER trg_subscription_constancia_retention_freeze';
                    END IF;
                END $$;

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

                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1 FROM pg_trigger
                        WHERE tgname = 'trg_subscription_constancia_retention_freeze'
                          AND tgrelid = 'public."SubscriptionConstancias"'::regclass
                    ) THEN
                        EXECUTE 'ALTER TABLE public."SubscriptionConstancias" ENABLE TRIGGER trg_subscription_constancia_retention_freeze';
                    END IF;
                END $$;
                """);
        }


        protected override void Down(MigrationBuilder migrationBuilder)
        {

            migrationBuilder.Sql(
                """
                SET LOCAL lock_timeout = '5s';

                UPDATE public."SubscriptionConstancias"
                SET "DecidedAt" = COALESCE("DecidedAt", "RequestedAt"),
                    "EffectiveAt" = COALESCE("EffectiveAt", "DecidedAt", "RequestedAt")
                WHERE "DecidedAt" IS NULL OR "EffectiveAt" IS NULL;
                """);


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
                """);

            migrationBuilder.AlterColumn<DateTime>(
                name: "EffectiveAt",
                table: "SubscriptionConstancias",
                type: "timestamp with time zone",
                nullable: false,
                oldClrType: typeof(DateTime),
                oldType: "timestamp with time zone",
                oldNullable: true);

            migrationBuilder.AlterColumn<DateTime>(
                name: "DecidedAt",
                table: "SubscriptionConstancias",
                type: "timestamp with time zone",
                nullable: false,
                oldClrType: typeof(DateTime),
                oldType: "timestamp with time zone",
                oldNullable: true);
        }
    }
}
