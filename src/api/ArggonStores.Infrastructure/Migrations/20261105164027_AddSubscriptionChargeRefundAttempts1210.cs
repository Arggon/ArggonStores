using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #1210: refund-attempt table + constancia Version for append-only decided copies.
    /// <c>Billing:ArrepentimientoAutoRefundEnabled</c> stays off.
    /// </summary>
    public partial class AddSubscriptionChargeRefundAttempts1210 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.DropIndex(
                name: "UQ_SubscriptionConstancias_CancellationRequestId",
                table: "SubscriptionConstancias");

            migrationBuilder.DropIndex(
                name: "UQ_SubscriptionConstancias_TramiteId",
                table: "SubscriptionConstancias");

            migrationBuilder.AddColumn<int>(
                name: "Version",
                table: "SubscriptionConstancias",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.CreateTable(
                name: "SubscriptionChargeRefundAttempts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreId = table.Column<Guid>(type: "uuid", nullable: false),
                    SubscriptionChargeId = table.Column<Guid>(type: "uuid", nullable: false),
                    CancellationRequestId = table.Column<Guid>(type: "uuid", nullable: true),
                    ProviderPaymentId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    IdempotencyKey = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    AmountArs = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    MpRefundId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    ErrorCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    RequestedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SettledAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SubscriptionChargeRefundAttempts", x => x.Id);
                    table.CheckConstraint("CK_SubChargeRefundAtt_AmountPos", "\"AmountArs\" > 0");
                    table.CheckConstraint("CK_SubChargeRefundAtt_Status", "\"Status\" IN (0, 1, 2, 3, 4)");
                    table.ForeignKey(
                        name: "FK_SubscriptionChargeRefundAttempts_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SubscriptionChargeRefundAttempts_SubscriptionCharges_Subscr~",
                        column: x => x.SubscriptionChargeId,
                        principalTable: "SubscriptionCharges",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionConstancias_TramiteId",
                table: "SubscriptionConstancias",
                column: "TramiteId");

            migrationBuilder.CreateIndex(
                name: "UQ_SubscriptionConstancias_CancellationRequestId_Version",
                table: "SubscriptionConstancias",
                columns: new[] { "CancellationRequestId", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UQ_SubscriptionConstancias_TramiteId_Version",
                table: "SubscriptionConstancias",
                columns: new[] { "TramiteId", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SubChargeRefundAtt_OverdueSweep",
                table: "SubscriptionChargeRefundAttempts",
                columns: new[] { "Status", "CreatedAt", "Id" },
                filter: "\"Status\" IN (0, 1, 4)");

            migrationBuilder.CreateIndex(
                name: "IX_SubChargeRefundAtt_StoreId",
                table: "SubscriptionChargeRefundAttempts",
                column: "StoreId");

            migrationBuilder.CreateIndex(
                name: "UQ_SubChargeRefundAtt_Charge_Open",
                table: "SubscriptionChargeRefundAttempts",
                column: "SubscriptionChargeId",
                unique: true,
                filter: "\"Status\" IN (0, 1, 4)");

            migrationBuilder.CreateIndex(
                name: "UQ_SubChargeRefundAtt_IdempotencyKey",
                table: "SubscriptionChargeRefundAttempts",
                column: "IdempotencyKey",
                unique: true);

            // Second partial unique: one Succeeded row per charge (EF cannot model two filtered
            // uniques on the same column via HasIndex — open unique is in the model; succeeded via SQL).
            migrationBuilder.Sql(
                """
                CREATE UNIQUE INDEX IF NOT EXISTS "UQ_SubChargeRefundAtt_Charge_Succeeded"
                    ON public."SubscriptionChargeRefundAttempts" ("SubscriptionChargeId")
                    WHERE "Status" = 2;

                COMMENT ON TABLE public."SubscriptionChargeRefundAttempts" IS
                  'Mutable state machine for automatic arrepentimiento MP refunds (#1210). IdempotencyKey stable per charge.';

                REVOKE ALL ON TABLE public."SubscriptionChargeRefundAttempts" FROM PUBLIC;
                DO $grant$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        EXECUTE 'GRANT SELECT, INSERT, UPDATE ON TABLE public."SubscriptionChargeRefundAttempts" TO arggon_app';
                        EXECUTE 'REVOKE DELETE, TRUNCATE, REFERENCES, TRIGGER ON TABLE public."SubscriptionChargeRefundAttempts" FROM arggon_app';
                    END IF;
                END
                $grant$;

                -- Freeze Version with other identity/content columns.
                CREATE OR REPLACE FUNCTION public.subscription_constancia_retention_freeze()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = pg_catalog, public
                AS $fn$
                BEGIN
                    IF NEW."Id" IS DISTINCT FROM OLD."Id"
                       OR NEW."StoreId" IS DISTINCT FROM OLD."StoreId"
                       OR NEW."StoreSubscriptionId" IS DISTINCT FROM OLD."StoreSubscriptionId"
                       OR NEW."CancellationRequestId" IS DISTINCT FROM OLD."CancellationRequestId"
                       OR NEW."Kind" IS DISTINCT FROM OLD."Kind"
                       OR NEW."TramiteId" IS DISTINCT FROM OLD."TramiteId"
                       OR NEW."Version" IS DISTINCT FROM OLD."Version"
                       OR NEW."RequestedAt" IS DISTINCT FROM OLD."RequestedAt"
                       OR NEW."DueByAt" IS DISTINCT FROM OLD."DueByAt"
                       OR NEW."Channel" IS DISTINCT FROM OLD."Channel"
                       OR NEW."DeliveryStatus" IS DISTINCT FROM OLD."DeliveryStatus"
                       OR NEW."ContentBody" IS DISTINCT FROM OLD."ContentBody"
                       OR NEW."TemplateKey" IS DISTINCT FROM OLD."TemplateKey"
                       OR NEW."CreatedAt" IS DISTINCT FROM OLD."CreatedAt"
                    THEN
                        RAISE EXCEPTION 'SubscriptionConstancias identity/content columns are immutable.'
                            USING ERRCODE = 'integrity_constraint_violation';
                    END IF;

                    IF NEW."RetainUntil" < OLD."RetainUntil" THEN
                        RAISE EXCEPTION 'SubscriptionConstancias.RetainUntil may only move later.'
                            USING ERRCODE = 'integrity_constraint_violation';
                    END IF;

                    IF OLD."DecidedAt" IS NOT NULL AND NEW."DecidedAt" IS DISTINCT FROM OLD."DecidedAt" THEN
                        RAISE EXCEPTION 'SubscriptionConstancias.DecidedAt is frozen once set.'
                            USING ERRCODE = 'integrity_constraint_violation';
                    END IF;
                    IF OLD."EffectiveAt" IS NOT NULL AND NEW."EffectiveAt" IS DISTINCT FROM OLD."EffectiveAt" THEN
                        RAISE EXCEPTION 'SubscriptionConstancias.EffectiveAt is frozen once set.'
                            USING ERRCODE = 'integrity_constraint_violation';
                    END IF;

                    IF OLD."LegalHold" IS TRUE AND NEW."LegalHold" IS NOT TRUE THEN
                        IF NOT EXISTS (
                            SELECT 1
                            FROM public."SubscriptionConstanciaRetentionEvents" e
                            WHERE e."ConstanciaId" = NEW."Id"
                              AND e."Action" = 'ClearHold'
                              AND e."CreatedXactId" = pg_current_xact_id()
                        ) THEN
                            RAISE EXCEPTION 'SubscriptionConstancias.LegalHold clear requires subscription_constancia_release_legal_hold (same-txn ClearHold audit).'
                                USING ERRCODE = 'integrity_constraint_violation';
                        END IF;
                    END IF;

                    RETURN NEW;
                END
                $fn$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            // Restore pre-#1210 freeze body (no Version) BEFORE dropping the Version column
            // so a rollback never leaves a trigger that references a missing column (Data #1218).
            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public.subscription_constancia_retention_freeze()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = pg_catalog, public
                AS $fn$
                BEGIN
                    IF NEW."Id" IS DISTINCT FROM OLD."Id"
                       OR NEW."StoreId" IS DISTINCT FROM OLD."StoreId"
                       OR NEW."StoreSubscriptionId" IS DISTINCT FROM OLD."StoreSubscriptionId"
                       OR NEW."CancellationRequestId" IS DISTINCT FROM OLD."CancellationRequestId"
                       OR NEW."Kind" IS DISTINCT FROM OLD."Kind"
                       OR NEW."TramiteId" IS DISTINCT FROM OLD."TramiteId"
                       OR NEW."RequestedAt" IS DISTINCT FROM OLD."RequestedAt"
                       OR NEW."DueByAt" IS DISTINCT FROM OLD."DueByAt"
                       OR NEW."Channel" IS DISTINCT FROM OLD."Channel"
                       OR NEW."DeliveryStatus" IS DISTINCT FROM OLD."DeliveryStatus"
                       OR NEW."ContentBody" IS DISTINCT FROM OLD."ContentBody"
                       OR NEW."TemplateKey" IS DISTINCT FROM OLD."TemplateKey"
                       OR NEW."CreatedAt" IS DISTINCT FROM OLD."CreatedAt"
                    THEN
                        RAISE EXCEPTION 'SubscriptionConstancias identity/content columns are immutable.'
                            USING ERRCODE = 'integrity_constraint_violation';
                    END IF;

                    IF NEW."RetainUntil" < OLD."RetainUntil" THEN
                        RAISE EXCEPTION 'SubscriptionConstancias.RetainUntil may only move later.'
                            USING ERRCODE = 'integrity_constraint_violation';
                    END IF;

                    IF OLD."DecidedAt" IS NOT NULL AND NEW."DecidedAt" IS DISTINCT FROM OLD."DecidedAt" THEN
                        RAISE EXCEPTION 'SubscriptionConstancias.DecidedAt is frozen once set.'
                            USING ERRCODE = 'integrity_constraint_violation';
                    END IF;
                    IF OLD."EffectiveAt" IS NOT NULL AND NEW."EffectiveAt" IS DISTINCT FROM OLD."EffectiveAt" THEN
                        RAISE EXCEPTION 'SubscriptionConstancias.EffectiveAt is frozen once set.'
                            USING ERRCODE = 'integrity_constraint_violation';
                    END IF;

                    IF OLD."LegalHold" IS TRUE AND NEW."LegalHold" IS NOT TRUE THEN
                        IF NOT EXISTS (
                            SELECT 1
                            FROM public."SubscriptionConstanciaRetentionEvents" e
                            WHERE e."ConstanciaId" = NEW."Id"
                              AND e."Action" = 'ClearHold'
                              AND e."CreatedXactId" = pg_current_xact_id()
                        ) THEN
                            RAISE EXCEPTION 'SubscriptionConstancias.LegalHold clear requires subscription_constancia_release_legal_hold (same-txn ClearHold audit).'
                                USING ERRCODE = 'integrity_constraint_violation';
                        END IF;
                    END IF;

                    RETURN NEW;
                END
                $fn$;
                """);

            migrationBuilder.Sql("""DROP INDEX IF EXISTS "UQ_SubChargeRefundAtt_Charge_Succeeded";""");
            migrationBuilder.DropTable(
                name: "SubscriptionChargeRefundAttempts");

            migrationBuilder.DropIndex(
                name: "IX_SubscriptionConstancias_TramiteId",
                table: "SubscriptionConstancias");

            migrationBuilder.DropIndex(
                name: "UQ_SubscriptionConstancias_CancellationRequestId_Version",
                table: "SubscriptionConstancias");

            migrationBuilder.DropIndex(
                name: "UQ_SubscriptionConstancias_TramiteId_Version",
                table: "SubscriptionConstancias");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "SubscriptionConstancias");

            migrationBuilder.CreateIndex(
                name: "UQ_SubscriptionConstancias_CancellationRequestId",
                table: "SubscriptionConstancias",
                column: "CancellationRequestId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UQ_SubscriptionConstancias_TramiteId",
                table: "SubscriptionConstancias",
                column: "TramiteId",
                unique: true);
        }
    }
}
