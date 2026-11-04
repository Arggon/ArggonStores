using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #974 Gonzalo M1 / Architect M2–M5 / Legal S1–S2 — append-only PlatformSubscriptionInvoiceAttempts.
    /// AttemptKey unique per invoice (not #1168 MP key); composite FK (InvoiceId, StoreId);
    /// RetainUntil/LegalHold + DEFINER purge (flags stay off); ReasonCode replaces free-text Notes;
    /// release of CbteNro requires a matching attempt audit row in-txn; XML 1 MiB CHECKs.
    /// Forward-only once attempts are written in prod (Down drops the table).
    /// </summary>
    public partial class AddPlatformSubscriptionInvoiceAttempts974M1 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            // M3: alternate key for composite FK from attempts.
            migrationBuilder.Sql(
                """
                ALTER TABLE public."PlatformSubscriptionInvoices"
                  ADD CONSTRAINT "AK_PlatformSubscriptionInvoices_Id_StoreId" UNIQUE ("Id", "StoreId");
                """);

            migrationBuilder.CreateTable(
                name: "PlatformSubscriptionInvoiceAttempts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreId = table.Column<Guid>(type: "uuid", nullable: false),
                    InvoiceId = table.Column<Guid>(type: "uuid", nullable: false),
                    AttemptKey = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    AttemptedCbteNro = table.Column<long>(type: "bigint", nullable: false),
                    Outcome = table.Column<int>(type: "integer", nullable: false),
                    ReasonCode = table.Column<int>(type: "integer", nullable: false),
                    ArcaRequestXml = table.Column<string>(type: "text", nullable: true),
                    ArcaResponseXml = table.Column<string>(type: "text", nullable: true),
                    ConsultResponseXml = table.Column<string>(type: "text", nullable: true),
                    FiscalYearEnd = table.Column<DateOnly>(type: "date", nullable: false),
                    RetainUntil = table.Column<DateOnly>(type: "date", nullable: false),
                    LegalHold = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformSubscriptionInvoiceAttempts", x => x.Id);
                    table.CheckConstraint("CK_PlatformSubInvAtt_CbteNroPos", "\"AttemptedCbteNro\" > 0");
                    table.CheckConstraint("CK_PlatformSubInvAtt_ConsultXmlMax", "octet_length(COALESCE(\"ConsultResponseXml\", '')) <= 1048576");
                    table.CheckConstraint("CK_PlatformSubInvAtt_ReqXmlMax", "octet_length(COALESCE(\"ArcaRequestXml\", '')) <= 1048576");
                    table.CheckConstraint("CK_PlatformSubInvAtt_RespXmlMax", "octet_length(COALESCE(\"ArcaResponseXml\", '')) <= 1048576");
                    table.CheckConstraint("CK_PlatformSubInvAtt_RetainUntilOnOrAfterFye", "\"RetainUntil\" >= \"FiscalYearEnd\"");
                    table.ForeignKey(
                        name: "FK_PlatformSubscriptionInvoiceAttempts_Invoices_Id_StoreId",
                        columns: x => new { x.InvoiceId, x.StoreId },
                        principalTable: "PlatformSubscriptionInvoices",
                        principalColumns: new[] { "Id", "StoreId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PlatformSubscriptionInvoiceAttempts_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PlatformSubscriptionInvoiceAttempts_CreatedAt",
                table: "PlatformSubscriptionInvoiceAttempts",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformSubscriptionInvoiceAttempts_InvoiceId",
                table: "PlatformSubscriptionInvoiceAttempts",
                column: "InvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformSubscriptionInvoiceAttempts_LegalHold",
                table: "PlatformSubscriptionInvoiceAttempts",
                column: "LegalHold");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformSubscriptionInvoiceAttempts_StoreId",
                table: "PlatformSubscriptionInvoiceAttempts",
                column: "StoreId");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformSubscriptionInvoiceAttempts_StoreId_RetainUntil",
                table: "PlatformSubscriptionInvoiceAttempts",
                columns: new[] { "StoreId", "RetainUntil" });

            migrationBuilder.CreateIndex(
                name: "UQ_PlatformSubInvAtt_Invoice_AttemptKey",
                table: "PlatformSubscriptionInvoiceAttempts",
                columns: new[] { "InvoiceId", "AttemptKey" },
                unique: true);

            migrationBuilder.Sql(
                """
                COMMENT ON COLUMN public."PlatformSubscriptionInvoiceAttempts"."ArcaRequestXml" IS
                  'MUST be sanitized before store: strip WSAA Token/Sign; parse with DtdProcessing.Prohibit / XmlResolver=null (XXE-safe); never log full XML; never expose to tenant APIs.';
                COMMENT ON COLUMN public."PlatformSubscriptionInvoiceAttempts"."ArcaResponseXml" IS
                  'MUST be sanitized before store: strip WSAA Token/Sign; parse with DtdProcessing.Prohibit / XmlResolver=null (XXE-safe); never log full XML; never expose to tenant APIs.';
                COMMENT ON COLUMN public."PlatformSubscriptionInvoiceAttempts"."ConsultResponseXml" IS
                  'MUST be sanitized before store: strip WSAA Token/Sign; parse with DtdProcessing.Prohibit / XmlResolver=null (XXE-safe); never log full XML; never expose to tenant APIs.';
                COMMENT ON COLUMN public."PlatformSubscriptionInvoiceAttempts"."AttemptKey" IS
                  'Stable idempotency key unique per InvoiceId. Separate from #1168 MP X-Idempotency-Key. Writers INSERT … ON CONFLICT DO NOTHING (never catch 23505).';
                COMMENT ON COLUMN public."PlatformSubscriptionInvoiceAttempts"."ReasonCode" IS
                  'Controlled enum (PlatformSubscriptionInvoiceAttemptReason). No free-text PII/XML.';
                COMMENT ON COLUMN public."PlatformSubscriptionInvoiceAttempts"."RetainUntil" IS
                  'FYE+10y (CCyC 328 / Ley 11.683 art. 56 / Dec. 1397/79 art. 48). Never-reached attempts stay with Rejected invoice for numbering audit.';
                COMMENT ON TABLE public."PlatformSubscriptionInvoiceAttempts" IS
                  'Append-only ARCA issue/consult audit. Excluded from 90-day store purge. Long purge only via DEFINER platform_subscription_invoice_attempts_purge_expired (flags stay off).';

                REVOKE ALL ON TABLE public."PlatformSubscriptionInvoiceAttempts" FROM PUBLIC;
                DO $grant$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        EXECUTE 'GRANT SELECT, INSERT ON TABLE public."PlatformSubscriptionInvoiceAttempts" TO arggon_app';
                        EXECUTE 'REVOKE UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER ON TABLE public."PlatformSubscriptionInvoiceAttempts" FROM arggon_app';
                    END IF;
                END
                $grant$;

                -- Reviewer L2 / Architect H10: top-level xid at INSERT (survives EF savepoints; xmin does not).
                ALTER TABLE public."PlatformSubscriptionInvoiceAttempts"
                  ADD COLUMN "CreatedXactId" xid8 NOT NULL DEFAULT pg_current_xact_id();
                COMMENT ON COLUMN public."PlatformSubscriptionInvoiceAttempts"."CreatedXactId" IS
                  'Top-level pg_current_xact_id() at INSERT. Release trigger matches this, not xmin, so savepoint/subtransaction inserts still satisfy same-txn audit.';

                -- Architect M6a: ANY non-NULL→NULL CbteNro requires Status=Rejected(3) + same-txn attempt.
                -- Architect M6 / Reviewer L-b: AttemptedCbteNro must equal released N; Outcome IN (2,4).
                -- Reviewer L2 / Architect H10: compare CreatedXactId (= pg_current_xact_id() at INSERT)
                -- not xmin, so EF savepoints / subtransactions still match the top-level xid.
                -- Do not split attempt INSERT and release UPDATE across separate top-level transactions.
                CREATE OR REPLACE FUNCTION public.platform_subscription_invoice_require_release_attempt()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = pg_catalog, public
                AS $fn$
                BEGIN
                    IF OLD."CbteNro" IS NOT NULL
                       AND NEW."CbteNro" IS NULL THEN
                        IF NEW."Status" IS DISTINCT FROM 3 THEN
                            RAISE EXCEPTION 'Nulling CbteNro is only allowed when Status becomes Rejected (3).'
                                USING ERRCODE = '23514';
                        END IF;
                        IF NOT EXISTS (
                            SELECT 1
                              FROM public."PlatformSubscriptionInvoiceAttempts" a
                             WHERE a."InvoiceId" = NEW."Id"
                               AND a."StoreId" = NEW."StoreId"
                               AND a."AttemptedCbteNro" = OLD."CbteNro"
                               AND a."Outcome" IN (2, 4) -- NeverReceivedReleased, RejectedClearR
                               AND a."CreatedXactId" = pg_current_xact_id()
                       ) THEN
                            RAISE EXCEPTION 'Releasing CbteNro requires a same-transaction PlatformSubscriptionInvoiceAttempts audit row (matching AttemptedCbteNro; NeverReceivedReleased or RejectedClearR).'
                                USING ERRCODE = '23514';
                        END IF;
                    END IF;
                    RETURN NEW;
                END
                $fn$;

                DROP TRIGGER IF EXISTS trg_platform_subscription_invoice_require_release_attempt
                    ON public."PlatformSubscriptionInvoices";
                CREATE TRIGGER trg_platform_subscription_invoice_require_release_attempt
                    BEFORE UPDATE OF "CbteNro", "Status"
                    ON public."PlatformSubscriptionInvoices"
                    FOR EACH ROW
                    EXECUTE FUNCTION public.platform_subscription_invoice_require_release_attempt();

                -- Architect M5: tenant-scoped DEFINER purge — required p_store_id (ADR-0008 RunAs(storeId)).
                -- Caller iterates stores under RunAs(storeId). NULL store id fails closed.
                CREATE OR REPLACE FUNCTION public.platform_subscription_invoice_attempts_purge_expired(
                    p_store_id uuid,
                    p_as_of date,
                    p_limit int DEFAULT 5000
                )
                RETURNS bigint
                LANGUAGE plpgsql
                SECURITY DEFINER
                SET search_path = pg_catalog, public
                AS $fn$
                DECLARE
                    v_deleted bigint;
                BEGIN
                    IF p_store_id IS NULL THEN
                        RAISE EXCEPTION 'p_store_id is required' USING ERRCODE = '22004';
                    END IF;
                    IF p_as_of IS NULL THEN
                        RAISE EXCEPTION 'p_as_of is required' USING ERRCODE = '22004';
                    END IF;
                    IF p_limit IS NULL OR p_limit < 1 OR p_limit > 50000 THEN
                        RAISE EXCEPTION 'p_limit out of range' USING ERRCODE = '22023';
                    END IF;

                    WITH doomed AS (
                        SELECT a."Id"
                          FROM public."PlatformSubscriptionInvoiceAttempts" a
                         WHERE a."StoreId" = p_store_id
                           AND a."LegalHold" = false
                           AND a."RetainUntil" < p_as_of
                         ORDER BY a."RetainUntil", a."Id"
                         LIMIT p_limit
                        FOR UPDATE SKIP LOCKED
                    )
                    DELETE FROM public."PlatformSubscriptionInvoiceAttempts" a
                     USING doomed d
                     WHERE a."Id" = d."Id";

                    GET DIAGNOSTICS v_deleted = ROW_COUNT;
                    RETURN v_deleted;
                END
                $fn$;

                REVOKE ALL ON FUNCTION public.platform_subscription_invoice_attempts_purge_expired(uuid, date, int) FROM PUBLIC;
                -- Flags stay off: withhold EXECUTE from arggon_app until Gonzalo enables long-retention purge.
                DO $revoke$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        EXECUTE 'REVOKE ALL ON FUNCTION public.platform_subscription_invoice_attempts_purge_expired(uuid, date, int) FROM arggon_app';
                    END IF;
                END
                $revoke$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS trg_platform_subscription_invoice_require_release_attempt
                    ON public."PlatformSubscriptionInvoices";
                DROP FUNCTION IF EXISTS public.platform_subscription_invoice_require_release_attempt();
                                DROP FUNCTION IF EXISTS public.platform_subscription_invoice_attempts_purge_expired(uuid, date, int);
                """);
            migrationBuilder.DropTable(
                name: "PlatformSubscriptionInvoiceAttempts");
            migrationBuilder.Sql(
                """
                ALTER TABLE public."PlatformSubscriptionInvoices"
                  DROP CONSTRAINT IF EXISTS "AK_PlatformSubscriptionInvoices_Id_StoreId";
                """);
        }
    }
}
