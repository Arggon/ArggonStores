using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <inheritdoc />
    /// <summary>
    /// #974 / #1266 receptor profile columns + NeedsReceptor support.
    /// ReceptorProfileVersion is integer NOT NULL DEFAULT 0 (literal constant; metadata-only
    /// on PG 15/16). Down DROPS the receptor profile columns (CUIT/DNI, name, condition) and
    /// ReceptorRequeuedAt — stored receptor PII is removed on rollback and cannot be recovered
    /// from this migration. lock_timeout 5s on Up and Down. CHECKs added NOT VALID then VALIDATE.
    /// Parent: 20261109202237_AddMonotributoTripwireAudits974 (#1255, re-chained on merge).
    /// </summary>
    public partial class AddStoreReceptorProfile974 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<DateTime>(
                name: "ReceptorRequeuedAt",
                table: "SubscriptionInvoiceHooks",
                type: "timestamp with time zone",
                nullable: true);

            // One ALTER for the Stores expand (nullable columns + NOT NULL DEFAULT 0 version).
            migrationBuilder.Sql(
                """
                ALTER TABLE "Stores"
                    ADD COLUMN "ReceptorCondicionIvaId" integer,
                    ADD COLUMN "ReceptorConditionKey" character varying(30),
                    ADD COLUMN "ReceptorDocNro" character varying(11),
                    ADD COLUMN "ReceptorDocTipo" integer,
                    ADD COLUMN "ReceptorName" character varying(200),
                    ADD COLUMN "ReceptorProfileVersion" integer NOT NULL DEFAULT 0,
                    ADD COLUMN "ReceptorUpdatedAt" timestamp with time zone;
                """);

            // Manual-mode + automated snapshot of CondicionIVAReceptorId (ops / Comprobantes en línea).
            migrationBuilder.AddColumn<int>(
                name: "CondicionIvaReceptorId",
                table: "PlatformSubscriptionInvoices",
                type: "integer",
                nullable: true);

            // Data M2: CHECKs because TrySaveAsync's ExecuteUpdate bypasses Store.SetReceptorProfile.
            // NOT VALID (brief ACCESS EXCLUSIVE) then VALIDATE (SHARE UPDATE EXCLUSIVE).
            migrationBuilder.Sql(
                """
                ALTER TABLE "Stores"
                    ADD CONSTRAINT "CK_Stores_ReceptorDocNro_Digits"
                    CHECK ("ReceptorDocNro" IS NULL OR "ReceptorDocNro" ~ '^[0-9]{1,11}$') NOT VALID;
                ALTER TABLE "Stores"
                    ADD CONSTRAINT "CK_Stores_ReceptorDocTipo_Positive"
                    CHECK ("ReceptorDocTipo" IS NULL OR "ReceptorDocTipo" > 0) NOT VALID;
                ALTER TABLE "Stores"
                    ADD CONSTRAINT "CK_Stores_ReceptorCondicionIvaId_Positive"
                    CHECK ("ReceptorCondicionIvaId" IS NULL OR "ReceptorCondicionIvaId" > 0) NOT VALID;
                ALTER TABLE "Stores"
                    ADD CONSTRAINT "CK_Stores_ReceptorProfileVersion_NonNegative"
                    CHECK ("ReceptorProfileVersion" >= 0) NOT VALID;
                ALTER TABLE "Stores"
                    ADD CONSTRAINT "CK_Stores_ReceptorName_Length"
                    CHECK ("ReceptorName" IS NULL OR (char_length(btrim("ReceptorName")) BETWEEN 1 AND 200)) NOT VALID;
                ALTER TABLE "Stores"
                    ADD CONSTRAINT "CK_Stores_ReceptorProfile_AllOrNone"
                    CHECK (
                        ("ReceptorConditionKey" IS NULL
                         AND "ReceptorCondicionIvaId" IS NULL
                         AND "ReceptorDocTipo" IS NULL
                         AND "ReceptorDocNro" IS NULL
                         AND "ReceptorName" IS NULL)
                        OR
                        ("ReceptorConditionKey" IS NOT NULL
                         AND "ReceptorCondicionIvaId" IS NOT NULL
                         AND "ReceptorDocTipo" IS NOT NULL
                         AND "ReceptorDocNro" IS NOT NULL
                         AND "ReceptorName" IS NOT NULL)
                    ) NOT VALID;
                """);

            migrationBuilder.Sql("""ALTER TABLE "Stores" VALIDATE CONSTRAINT "CK_Stores_ReceptorDocNro_Digits";""");
            migrationBuilder.Sql("""ALTER TABLE "Stores" VALIDATE CONSTRAINT "CK_Stores_ReceptorDocTipo_Positive";""");
            migrationBuilder.Sql("""ALTER TABLE "Stores" VALIDATE CONSTRAINT "CK_Stores_ReceptorCondicionIvaId_Positive";""");
            migrationBuilder.Sql("""ALTER TABLE "Stores" VALIDATE CONSTRAINT "CK_Stores_ReceptorProfileVersion_NonNegative";""");
            migrationBuilder.Sql("""ALTER TABLE "Stores" VALIDATE CONSTRAINT "CK_Stores_ReceptorName_Length";""");
            migrationBuilder.Sql("""ALTER TABLE "Stores" VALIDATE CONSTRAINT "CK_Stores_ReceptorProfile_AllOrNone";""");

            // Data L3: the invoice snapshot is written by SQL paths that skip the entity.
            migrationBuilder.Sql(
                """
                ALTER TABLE "PlatformSubscriptionInvoices"
                    ADD CONSTRAINT "CK_PlatformSubscriptionInvoices_CondicionIvaReceptorId_Positive"
                    CHECK ("CondicionIvaReceptorId" IS NULL OR "CondicionIvaReceptorId" > 0) NOT VALID;
                """);
            migrationBuilder.Sql(
                """ALTER TABLE "PlatformSubscriptionInvoices" VALIDATE CONSTRAINT "CK_PlatformSubscriptionInvoices_CondicionIvaReceptorId_Positive";""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Down drops receptor profiles (CUIT/DNI, name, condition, version) and cannot restore them.
            // Reviewer N3 / Data L4: refuse when Status=3 hooks or invoice snapshots exist so a
            // rollback cannot strand NeedsReceptor rows or drop CondicionIvaReceptorId history.
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                  IF EXISTS (SELECT 1 FROM public."SubscriptionInvoiceHooks" WHERE "Status" = 3)
                     OR EXISTS (SELECT 1 FROM public."PlatformSubscriptionInvoices" WHERE "CondicionIvaReceptorId" IS NOT NULL) THEN
                    RAISE EXCEPTION
                      '#974 Down refused: NeedsReceptor hooks (Status=3) or PlatformSubscriptionInvoices.CondicionIvaReceptorId snapshots exist. Down is not supported once those rows exist; keep the migration and roll back only the app. A point-in-time restore needs Gonzalo''s explicit OK and MUST be followed by a re-sync from ARCA (FECompConsultar) before issuing resumes. See docs/runbooks/migrate-before-deploy.md#974-receptor-profile-and-invoice-snapshot'
                      USING ERRCODE = '55000';
                  END IF;
                END $$;
                """);

            migrationBuilder.Sql(
                """
                ALTER TABLE "PlatformSubscriptionInvoices" DROP CONSTRAINT IF EXISTS "CK_PlatformSubscriptionInvoices_CondicionIvaReceptorId_Positive";
                ALTER TABLE "Stores" DROP CONSTRAINT IF EXISTS "CK_Stores_ReceptorProfile_AllOrNone";
                ALTER TABLE "Stores" DROP CONSTRAINT IF EXISTS "CK_Stores_ReceptorName_Length";
                ALTER TABLE "Stores" DROP CONSTRAINT IF EXISTS "CK_Stores_ReceptorProfileVersion_NonNegative";
                ALTER TABLE "Stores" DROP CONSTRAINT IF EXISTS "CK_Stores_ReceptorCondicionIvaId_Positive";
                ALTER TABLE "Stores" DROP CONSTRAINT IF EXISTS "CK_Stores_ReceptorDocTipo_Positive";
                ALTER TABLE "Stores" DROP CONSTRAINT IF EXISTS "CK_Stores_ReceptorDocNro_Digits";
                """);

            migrationBuilder.DropColumn(
                name: "CondicionIvaReceptorId",
                table: "PlatformSubscriptionInvoices");

            migrationBuilder.DropColumn(
                name: "ReceptorRequeuedAt",
                table: "SubscriptionInvoiceHooks");

            migrationBuilder.Sql(
                """
                ALTER TABLE "Stores"
                    DROP COLUMN "ReceptorCondicionIvaId",
                    DROP COLUMN "ReceptorConditionKey",
                    DROP COLUMN "ReceptorDocNro",
                    DROP COLUMN "ReceptorDocTipo",
                    DROP COLUMN "ReceptorName",
                    DROP COLUMN "ReceptorProfileVersion",
                    DROP COLUMN "ReceptorUpdatedAt";
                """);
        }
    }
}
