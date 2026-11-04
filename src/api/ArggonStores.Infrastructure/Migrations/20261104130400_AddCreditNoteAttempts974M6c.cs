using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>#974 Architect M6c — credit-note attempts audit + release trigger + store-scoped DEFINER purge.</summary>
    public partial class AddCreditNoteAttempts974M6c : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Reviewer M1 / Architect H9: lock_timeout BEFORE ACCESS EXCLUSIVE on existing CN table.
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddUniqueConstraint(
                name: "AK_PlatformSubscriptionCreditNotes_Id_StoreId",
                table: "PlatformSubscriptionCreditNotes",
                columns: new[] { "Id", "StoreId" });

            migrationBuilder.CreateTable(
                name: "PlatformSubscriptionCreditNoteAttempts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreditNoteId = table.Column<Guid>(type: "uuid", nullable: false),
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
                    table.PrimaryKey("PK_PlatformSubscriptionCreditNoteAttempts", x => x.Id);
                    table.CheckConstraint("CK_PlatformSubCnAtt_CbteNroPos", "\"AttemptedCbteNro\" > 0");
                    table.CheckConstraint("CK_PlatformSubCnAtt_ConsultXmlMax", "octet_length(COALESCE(\"ConsultResponseXml\", '')) <= 1048576");
                    table.CheckConstraint("CK_PlatformSubCnAtt_ReqXmlMax", "octet_length(COALESCE(\"ArcaRequestXml\", '')) <= 1048576");
                    table.CheckConstraint("CK_PlatformSubCnAtt_RespXmlMax", "octet_length(COALESCE(\"ArcaResponseXml\", '')) <= 1048576");
                    table.CheckConstraint("CK_PlatformSubCnAtt_RetainUntilOnOrAfterFye", "\"RetainUntil\" >= \"FiscalYearEnd\"");
                    table.ForeignKey(
                        name: "FK_PlatformSubscriptionCreditNoteAttempts_PlatformSubscription~",
                        columns: x => new { x.CreditNoteId, x.StoreId },
                        principalTable: "PlatformSubscriptionCreditNotes",
                        principalColumns: new[] { "Id", "StoreId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PlatformSubscriptionCreditNoteAttempts_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PlatformSubscriptionCreditNoteAttempts_CreatedAt",
                table: "PlatformSubscriptionCreditNoteAttempts",
                column: "CreatedAt");

            // H9: drop redundant IX_CreditNoteId — covered by IX_CreditNoteId_StoreId + UQ AttemptKey.
            migrationBuilder.CreateIndex(
                name: "IX_PlatformSubscriptionCreditNoteAttempts_CreditNoteId_StoreId",
                table: "PlatformSubscriptionCreditNoteAttempts",
                columns: new[] { "CreditNoteId", "StoreId" });

            migrationBuilder.CreateIndex(
                name: "IX_PlatformSubscriptionCreditNoteAttempts_LegalHold",
                table: "PlatformSubscriptionCreditNoteAttempts",
                column: "LegalHold");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformSubscriptionCreditNoteAttempts_StoreId",
                table: "PlatformSubscriptionCreditNoteAttempts",
                column: "StoreId");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformSubscriptionCreditNoteAttempts_StoreId_RetainUntil",
                table: "PlatformSubscriptionCreditNoteAttempts",
                columns: new[] { "StoreId", "RetainUntil" });

            migrationBuilder.CreateIndex(
                name: "UQ_PlatformSubCnAtt_CreditNote_AttemptKey",
                table: "PlatformSubscriptionCreditNoteAttempts",
                columns: new[] { "CreditNoteId", "AttemptKey" },
                unique: true);

            migrationBuilder.Sql(
                """
                -- Reviewer L2 / Architect H10: top-level xid at INSERT (survives EF savepoints; xmin does not).
                ALTER TABLE public."PlatformSubscriptionCreditNoteAttempts"
                  ADD COLUMN "CreatedXactId" xid8 NOT NULL DEFAULT pg_current_xact_id();
                COMMENT ON COLUMN public."PlatformSubscriptionCreditNoteAttempts"."CreatedXactId" IS
                  'Top-level pg_current_xact_id() at INSERT. Release trigger matches this, not xmin, so savepoint/subtransaction inserts still satisfy same-txn audit.';

                COMMENT ON TABLE public."PlatformSubscriptionCreditNoteAttempts" IS
                  'Append-only ARCA issue/consult audit for credit notes (#974 M6c). Excluded from 90-day store purge. Long purge only via DEFINER platform_subscription_credit_note_attempts_purge_expired (flags stay off).';

                REVOKE ALL ON TABLE public."PlatformSubscriptionCreditNoteAttempts" FROM PUBLIC;
                DO $grant$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        EXECUTE 'GRANT SELECT, INSERT ON TABLE public."PlatformSubscriptionCreditNoteAttempts" TO arggon_app';
                        EXECUTE 'REVOKE UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER ON TABLE public."PlatformSubscriptionCreditNoteAttempts" FROM arggon_app';
                    END IF;
                END
                $grant$;

                -- Architect M6a: ANY non-NULL→NULL CbteNro requires Status=Rejected(3) + same-txn attempt.
                -- Reviewer L2 / Architect H10: CreatedXactId = pg_current_xact_id() (not xmin).
                CREATE OR REPLACE FUNCTION public.platform_subscription_credit_note_require_release_attempt()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = pg_catalog, public
                AS $fn$
                BEGIN
                    IF OLD."CbteNro" IS NOT NULL
                       AND NEW."CbteNro" IS NULL THEN
                        IF NEW."Status" IS DISTINCT FROM 3 THEN
                            RAISE EXCEPTION 'Nulling credit-note CbteNro is only allowed when Status becomes Rejected (3).'
                                USING ERRCODE = '23514';
                        END IF;
                        IF NOT EXISTS (
                            SELECT 1
                              FROM public."PlatformSubscriptionCreditNoteAttempts" a
                             WHERE a."CreditNoteId" = NEW."Id"
                               AND a."StoreId" = NEW."StoreId"
                               AND a."AttemptedCbteNro" = OLD."CbteNro"
                               AND a."Outcome" IN (2, 4)
                               AND a."CreatedXactId" = pg_current_xact_id()
                       ) THEN
                            RAISE EXCEPTION 'Releasing credit-note CbteNro requires a same-transaction PlatformSubscriptionCreditNoteAttempts audit row (matching AttemptedCbteNro; NeverReceivedReleased or RejectedClearR).'
                                USING ERRCODE = '23514';
                        END IF;
                    END IF;
                    RETURN NEW;
                END
                $fn$;

                DROP TRIGGER IF EXISTS trg_platform_subscription_credit_note_require_release_attempt
                    ON public."PlatformSubscriptionCreditNotes";
                CREATE TRIGGER trg_platform_subscription_credit_note_require_release_attempt
                    BEFORE UPDATE OF "CbteNro", "Status"
                    ON public."PlatformSubscriptionCreditNotes"
                    FOR EACH ROW
                    EXECUTE FUNCTION public.platform_subscription_credit_note_require_release_attempt();

                CREATE OR REPLACE FUNCTION public.platform_subscription_credit_note_attempts_purge_expired(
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
                          FROM public."PlatformSubscriptionCreditNoteAttempts" a
                         WHERE a."StoreId" = p_store_id
                           AND a."LegalHold" = false
                           AND a."RetainUntil" < p_as_of
                         ORDER BY a."RetainUntil", a."Id"
                         LIMIT p_limit
                        FOR UPDATE SKIP LOCKED
                    )
                    DELETE FROM public."PlatformSubscriptionCreditNoteAttempts" a
                     USING doomed d
                     WHERE a."Id" = d."Id";

                    GET DIAGNOSTICS v_deleted = ROW_COUNT;
                    RETURN v_deleted;
                END
                $fn$;

                REVOKE ALL ON FUNCTION public.platform_subscription_credit_note_attempts_purge_expired(uuid, date, int) FROM PUBLIC;
                DO $revoke$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        EXECUTE 'REVOKE ALL ON FUNCTION public.platform_subscription_credit_note_attempts_purge_expired(uuid, date, int) FROM arggon_app';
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
                DROP TRIGGER IF EXISTS trg_platform_subscription_credit_note_require_release_attempt
                    ON public."PlatformSubscriptionCreditNotes";
                DROP FUNCTION IF EXISTS public.platform_subscription_credit_note_require_release_attempt();
                DROP FUNCTION IF EXISTS public.platform_subscription_credit_note_attempts_purge_expired(uuid, date, int);
                """);

            migrationBuilder.DropTable(
                name: "PlatformSubscriptionCreditNoteAttempts");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_PlatformSubscriptionCreditNotes_Id_StoreId",
                table: "PlatformSubscriptionCreditNotes");
        }
    }
}
