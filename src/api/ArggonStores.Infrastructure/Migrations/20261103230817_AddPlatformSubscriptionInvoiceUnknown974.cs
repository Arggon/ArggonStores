using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #974 1a Unknown invoice/NC state (task-974-schema-unknown-invoice-state) + NC concurrency leaf follow-up:
    ///   - Status Unknown (=5): keeps CbteNro reserved after WSFE timeout / ambiguous result
    ///   - LastConsultedAt / LastConsultResponseXml for FECompConsultar before Unknown → Authorized|Rejected
    ///   - CHECKs: Unknown requires CbteNro; Requesting/Authorized/Unknown require CbteNro
    ///     (PendingManual / Rejected / Failed may be null; clear ARCA R still nulls; never-received keeps number)
    ///   - Product decision (board A5 open closed): Unknown never-received → Rejected keeps CbteNro;
    ///     partial unique (CbteNro IS NOT NULL) still reserves it — no predicate change required
    ///   - Freeze remains Authorized-only (Unknown is not frozen until resolved)
    ///   - Recalc remaining-balance excludes Unknown NCs (and Rejected) until resolved
    /// Expand-only; lock_timeout 5s; reversible Down. FOR UPDATE on parent already on #1162; concurrency test covers it.
    /// </summary>
    public partial class AddPlatformSubscriptionInvoiceUnknown974 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<string>(
                name: "LastConsultResponseXml",
                table: "PlatformSubscriptionInvoices",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastConsultedAt",
                table: "PlatformSubscriptionInvoices",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastConsultResponseXml",
                table: "PlatformSubscriptionCreditNotes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastConsultedAt",
                table: "PlatformSubscriptionCreditNotes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_PlatformSubInv_NumberedRequireCbteNro",
                table: "PlatformSubscriptionInvoices",
                sql: "\"Status\" NOT IN (1, 2, 5) OR \"CbteNro\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PlatformSubInv_UnknownRequiresCbteNro",
                table: "PlatformSubscriptionInvoices",
                sql: "\"Status\" <> 5 OR \"CbteNro\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PlatformSubCN_NumberedRequireCbteNro",
                table: "PlatformSubscriptionCreditNotes",
                sql: "\"Status\" NOT IN (1, 2, 5) OR \"CbteNro\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PlatformSubCN_UnknownRequiresCbteNro",
                table: "PlatformSubscriptionCreditNotes",
                sql: "\"Status\" <> 5 OR \"CbteNro\" IS NOT NULL");

            migrationBuilder.Sql(
                """
                REVOKE UPDATE ON TABLE public."PlatformSubscriptionInvoices" FROM arggon_app;
                GRANT UPDATE (
                    "Id", "StoreId", "StoreSubscriptionId", "SubscriptionChargeId", "SubscriptionInvoiceHookId",
                    "AuthorizedPaymentId", "IssuerId", "Environment",
                    "ReceiverDocTipo", "ReceiverDocNro", "ReceiverName", "ReceiverIvaCondition",
                    "CbteTipo", "PtoVta", "CbteNro", "CbteFch", "AmountArs", "Currency",
                    "PdfBlobUri", "ArcaResultCode", "Observations", "ArcaRequestXml", "ArcaResponseXml",
                    "LastConsultedAt", "LastConsultResponseXml",
                    "Status", "IssuingMode", "CreatedAt", "UpdatedAt", "LegalHold", "FiscalYearEnd",
                    "RetainUntil", "CreditedAmountArs"
                ) ON TABLE public."PlatformSubscriptionInvoices" TO arggon_app;

                REVOKE UPDATE ON TABLE public."PlatformSubscriptionCreditNotes" FROM arggon_app;
                GRANT UPDATE (
                    "Id", "StoreId", "OriginalInvoiceId", "IssuerId", "Environment", "Reason", "ExternalRefundId",
                    "CbteTipo", "PtoVta", "CbteNro", "CbteFch", "AmountArs", "Currency",
                    "PdfBlobUri", "ArcaResultCode", "Observations", "ArcaRequestXml", "ArcaResponseXml",
                    "LastConsultedAt", "LastConsultResponseXml",
                    "Status", "IssuingMode", "CreatedAt", "UpdatedAt", "LegalHold", "FiscalYearEnd", "RetainUntil"
                ) ON TABLE public."PlatformSubscriptionCreditNotes" TO arggon_app;
                """);

            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public.platform_subscription_credit_note_recalc_credited()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = pg_catalog, public
                AS $fn$
                DECLARE
                    v_invoice_id uuid;
                    v_sum numeric(18,2);
                    v_amount numeric(18,2);
                BEGIN
                    IF TG_OP = 'DELETE' THEN
                        v_invoice_id := OLD."OriginalInvoiceId";
                    ELSE
                        v_invoice_id := NEW."OriginalInvoiceId";
                    END IF;

                    SELECT i."AmountArs"
                      INTO v_amount
                      FROM public."PlatformSubscriptionInvoices" i
                     WHERE i."Id" = v_invoice_id
                     FOR UPDATE;

                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'Original invoice % not found for credit note remaining-balance.', v_invoice_id
                            USING ERRCODE = 'P0002';
                    END IF;

                    SELECT COALESCE(SUM(n."AmountArs"), 0)
                      INTO v_sum
                      FROM public."PlatformSubscriptionCreditNotes" n
                     WHERE n."OriginalInvoiceId" = v_invoice_id
                       AND n."Status" NOT IN (3, 5); -- Rejected, Unknown

                    IF v_sum > v_amount THEN
                        RAISE EXCEPTION 'Credit notes total % exceeds invoice AmountArs %.', v_sum, v_amount
                            USING ERRCODE = '23514';
                    END IF;

                    UPDATE public."PlatformSubscriptionInvoices"
                       SET "CreditedAmountArs" = v_sum,
                           "UpdatedAt" = clock_timestamp()
                     WHERE "Id" = v_invoice_id;

                    IF TG_OP = 'UPDATE'
                       AND OLD."OriginalInvoiceId" IS DISTINCT FROM NEW."OriginalInvoiceId" THEN
                        SELECT COALESCE(SUM(n."AmountArs"), 0)
                          INTO v_sum
                          FROM public."PlatformSubscriptionCreditNotes" n
                         WHERE n."OriginalInvoiceId" = OLD."OriginalInvoiceId"
                           AND n."Status" NOT IN (3, 5);
                        UPDATE public."PlatformSubscriptionInvoices"
                           SET "CreditedAmountArs" = v_sum,
                               "UpdatedAt" = clock_timestamp()
                         WHERE "Id" = OLD."OriginalInvoiceId";
                    END IF;

                    IF TG_OP = 'DELETE' THEN
                        RETURN OLD;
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

            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public.platform_subscription_credit_note_recalc_credited()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = pg_catalog, public
                AS $fn$
                DECLARE
                    v_invoice_id uuid;
                    v_sum numeric(18,2);
                    v_amount numeric(18,2);
                BEGIN
                    IF TG_OP = 'DELETE' THEN
                        v_invoice_id := OLD."OriginalInvoiceId";
                    ELSE
                        v_invoice_id := NEW."OriginalInvoiceId";
                    END IF;

                    SELECT i."AmountArs"
                      INTO v_amount
                      FROM public."PlatformSubscriptionInvoices" i
                     WHERE i."Id" = v_invoice_id
                     FOR UPDATE;

                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'Original invoice % not found for credit note remaining-balance.', v_invoice_id
                            USING ERRCODE = 'P0002';
                    END IF;

                    SELECT COALESCE(SUM(n."AmountArs"), 0)
                      INTO v_sum
                      FROM public."PlatformSubscriptionCreditNotes" n
                     WHERE n."OriginalInvoiceId" = v_invoice_id
                       AND n."Status" <> 3;

                    IF v_sum > v_amount THEN
                        RAISE EXCEPTION 'Credit notes total % exceeds invoice AmountArs %.', v_sum, v_amount
                            USING ERRCODE = '23514';
                    END IF;

                    UPDATE public."PlatformSubscriptionInvoices"
                       SET "CreditedAmountArs" = v_sum,
                           "UpdatedAt" = clock_timestamp()
                     WHERE "Id" = v_invoice_id;

                    IF TG_OP = 'UPDATE'
                       AND OLD."OriginalInvoiceId" IS DISTINCT FROM NEW."OriginalInvoiceId" THEN
                        SELECT COALESCE(SUM(n."AmountArs"), 0)
                          INTO v_sum
                          FROM public."PlatformSubscriptionCreditNotes" n
                         WHERE n."OriginalInvoiceId" = OLD."OriginalInvoiceId"
                           AND n."Status" <> 3;
                        UPDATE public."PlatformSubscriptionInvoices"
                           SET "CreditedAmountArs" = v_sum,
                               "UpdatedAt" = clock_timestamp()
                         WHERE "Id" = OLD."OriginalInvoiceId";
                    END IF;

                    IF TG_OP = 'DELETE' THEN
                        RETURN OLD;
                    END IF;
                    RETURN NEW;
                END
                $fn$;
                """);

            migrationBuilder.DropCheckConstraint(
                name: "CK_PlatformSubInv_NumberedRequireCbteNro",
                table: "PlatformSubscriptionInvoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PlatformSubInv_UnknownRequiresCbteNro",
                table: "PlatformSubscriptionInvoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PlatformSubCN_NumberedRequireCbteNro",
                table: "PlatformSubscriptionCreditNotes");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PlatformSubCN_UnknownRequiresCbteNro",
                table: "PlatformSubscriptionCreditNotes");

            migrationBuilder.Sql(
                """
                REVOKE UPDATE ON TABLE public."PlatformSubscriptionInvoices" FROM arggon_app;
                GRANT UPDATE (
                    "Id", "StoreId", "StoreSubscriptionId", "SubscriptionChargeId", "SubscriptionInvoiceHookId",
                    "AuthorizedPaymentId", "IssuerId", "Environment",
                    "ReceiverDocTipo", "ReceiverDocNro", "ReceiverName", "ReceiverIvaCondition",
                    "CbteTipo", "PtoVta", "CbteNro", "CbteFch", "AmountArs", "Currency",
                    "PdfBlobUri", "ArcaResultCode", "Observations", "ArcaRequestXml", "ArcaResponseXml",
                    "Status", "IssuingMode", "CreatedAt", "UpdatedAt", "LegalHold", "FiscalYearEnd",
                    "RetainUntil", "CreditedAmountArs"
                ) ON TABLE public."PlatformSubscriptionInvoices" TO arggon_app;

                REVOKE UPDATE ON TABLE public."PlatformSubscriptionCreditNotes" FROM arggon_app;
                GRANT UPDATE (
                    "Id", "StoreId", "OriginalInvoiceId", "IssuerId", "Environment", "Reason", "ExternalRefundId",
                    "CbteTipo", "PtoVta", "CbteNro", "CbteFch", "AmountArs", "Currency",
                    "PdfBlobUri", "ArcaResultCode", "Observations", "ArcaRequestXml", "ArcaResponseXml",
                    "Status", "IssuingMode", "CreatedAt", "UpdatedAt", "LegalHold", "FiscalYearEnd", "RetainUntil"
                ) ON TABLE public."PlatformSubscriptionCreditNotes" TO arggon_app;
                """);

            migrationBuilder.DropColumn(
                name: "LastConsultResponseXml",
                table: "PlatformSubscriptionInvoices");

            migrationBuilder.DropColumn(
                name: "LastConsultedAt",
                table: "PlatformSubscriptionInvoices");

            migrationBuilder.DropColumn(
                name: "LastConsultResponseXml",
                table: "PlatformSubscriptionCreditNotes");

            migrationBuilder.DropColumn(
                name: "LastConsultedAt",
                table: "PlatformSubscriptionCreditNotes");
        }
    }
}
