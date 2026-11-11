using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #974 review hardening (Legal M1 / Reviewer M1–M2 / Security P2–P3 on #1162):
    ///   - ArcaRequestXml / ArcaResponseXml on invoice + NC (fiscal keep-set)
    ///   - CreditedAmountArs + remaining-balance trigger (sum of non-Rejected NCs ≤ AmountArs)
    ///   - Issuer CHECK ManualPointOfSale &lt;&gt; AutomatedRecePointOfSale
    ///   - SECURITY DEFINER mark_authorized helpers (pinned search_path; EXECUTE not PUBLIC)
    ///   - Column UPDATE revoke on Cae / CaeFchVto / QrJson / QrUrl for arggon_app
    ///   - BEFORE UPDATE freeze when Status=Authorized (AmountArs, Cae, CbteNro, auth/QR/XML/receiver)
    ///   - REVOKE ALL … FROM PUBLIC on the three #974 tables
    /// Expand-only; lock_timeout 5s; reversible Down.
    /// </summary>
    public partial class HardenPlatformSubscriptionInvoice974Review : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<string>(
                name: "ArcaRequestXml",
                table: "PlatformSubscriptionInvoices",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ArcaResponseXml",
                table: "PlatformSubscriptionInvoices",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CreditedAmountArs",
                table: "PlatformSubscriptionInvoices",
                type: "numeric(18,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "ArcaRequestXml",
                table: "PlatformSubscriptionCreditNotes",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ArcaResponseXml",
                table: "PlatformSubscriptionCreditNotes",
                type: "text",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_PlatformFiscalIssuers_DistinctPointOfSale",
                table: "PlatformFiscalIssuers",
                sql: "\"ManualPointOfSale\" <> \"AutomatedRecePointOfSale\"");

            // Security P3: explicit nothing-to-PUBLIC on the three #974 tables.
            migrationBuilder.Sql(
                """
                REVOKE ALL ON TABLE public."PlatformFiscalIssuers" FROM PUBLIC;
                REVOKE ALL ON TABLE public."PlatformSubscriptionInvoices" FROM PUBLIC;
                REVOKE ALL ON TABLE public."PlatformSubscriptionCreditNotes" FROM PUBLIC;
                """);

            // Reviewer M1: table-wide UPDATE would keep CAE/QR writable (PG column REVOKE is a
            // no-op under table UPDATE). Re-grant column UPDATE excluding Cae/CaeFchVto/QrJson/QrUrl;
            // authorize those via DEFINER only.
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

            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public.platform_subscription_invoice_mark_authorized(
                    p_id uuid,
                    p_cae text,
                    p_cae_fch_vto date,
                    p_cbte_fch date,
                    p_qr_json text,
                    p_qr_url text,
                    p_pdf_blob_uri text,
                    p_arca_request_xml text,
                    p_arca_response_xml text,
                    p_arca_result_code text,
                    p_observations text
                )
                RETURNS void
                LANGUAGE plpgsql
                SECURITY DEFINER
                SET search_path = pg_catalog, public
                AS $fn$
                DECLARE
                    v_updated int;
                BEGIN
                    IF p_id IS NULL OR nullif(btrim(COALESCE(p_cae, '')), '') IS NULL OR p_cae_fch_vto IS NULL OR p_cbte_fch IS NULL THEN
                        RAISE EXCEPTION 'Invalid authorize request.'
                            USING ERRCODE = '22023';
                    END IF;

                    UPDATE public."PlatformSubscriptionInvoices" i
                       SET "Status" = 2, -- Authorized
                           "Cae" = btrim(p_cae),
                           "CaeFchVto" = p_cae_fch_vto,
                           "CbteFch" = p_cbte_fch,
                           "QrJson" = p_qr_json,
                           "QrUrl" = p_qr_url,
                           "PdfBlobUri" = COALESCE(p_pdf_blob_uri, i."PdfBlobUri"),
                           "ArcaRequestXml" = COALESCE(p_arca_request_xml, i."ArcaRequestXml"),
                           "ArcaResponseXml" = COALESCE(p_arca_response_xml, i."ArcaResponseXml"),
                           "ArcaResultCode" = COALESCE(p_arca_result_code, i."ArcaResultCode"),
                           "Observations" = COALESCE(p_observations, i."Observations"),
                           "UpdatedAt" = clock_timestamp()
                     WHERE i."Id" = p_id
                       AND i."Status" <> 2
                       AND i."CbteNro" IS NOT NULL;

                    GET DIAGNOSTICS v_updated = ROW_COUNT;
                    IF v_updated <> 1 THEN
                        RAISE EXCEPTION 'Invoice authorize refused (missing, already Authorized, or CbteNro null).'
                            USING ERRCODE = 'P0002';
                    END IF;
                END
                $fn$;

                CREATE OR REPLACE FUNCTION public.platform_subscription_credit_note_mark_authorized(
                    p_id uuid,
                    p_cae text,
                    p_cae_fch_vto date,
                    p_cbte_fch date,
                    p_qr_json text,
                    p_qr_url text,
                    p_pdf_blob_uri text,
                    p_arca_request_xml text,
                    p_arca_response_xml text,
                    p_arca_result_code text,
                    p_observations text
                )
                RETURNS void
                LANGUAGE plpgsql
                SECURITY DEFINER
                SET search_path = pg_catalog, public
                AS $fn$
                DECLARE
                    v_updated int;
                BEGIN
                    IF p_id IS NULL OR nullif(btrim(COALESCE(p_cae, '')), '') IS NULL OR p_cae_fch_vto IS NULL OR p_cbte_fch IS NULL THEN
                        RAISE EXCEPTION 'Invalid authorize request.'
                            USING ERRCODE = '22023';
                    END IF;

                    UPDATE public."PlatformSubscriptionCreditNotes" n
                       SET "Status" = 2, -- Authorized
                           "Cae" = btrim(p_cae),
                           "CaeFchVto" = p_cae_fch_vto,
                           "CbteFch" = p_cbte_fch,
                           "QrJson" = p_qr_json,
                           "QrUrl" = p_qr_url,
                           "PdfBlobUri" = COALESCE(p_pdf_blob_uri, n."PdfBlobUri"),
                           "ArcaRequestXml" = COALESCE(p_arca_request_xml, n."ArcaRequestXml"),
                           "ArcaResponseXml" = COALESCE(p_arca_response_xml, n."ArcaResponseXml"),
                           "ArcaResultCode" = COALESCE(p_arca_result_code, n."ArcaResultCode"),
                           "Observations" = COALESCE(p_observations, n."Observations"),
                           "UpdatedAt" = clock_timestamp()
                     WHERE n."Id" = p_id
                       AND n."Status" <> 2
                       AND n."CbteNro" IS NOT NULL;

                    GET DIAGNOSTICS v_updated = ROW_COUNT;
                    IF v_updated <> 1 THEN
                        RAISE EXCEPTION 'Credit note authorize refused (missing, already Authorized, or CbteNro null).'
                            USING ERRCODE = 'P0002';
                    END IF;
                END
                $fn$;

                REVOKE ALL ON FUNCTION public.platform_subscription_invoice_mark_authorized(
                    uuid, text, date, date, text, text, text, text, text, text, text) FROM PUBLIC;
                REVOKE ALL ON FUNCTION public.platform_subscription_credit_note_mark_authorized(
                    uuid, text, date, date, text, text, text, text, text, text, text) FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION public.platform_subscription_invoice_mark_authorized(
                    uuid, text, date, date, text, text, text, text, text, text, text) TO arggon_app;
                GRANT EXECUTE ON FUNCTION public.platform_subscription_credit_note_mark_authorized(
                    uuid, text, date, date, text, text, text, text, text, text, text) TO arggon_app;
                """);

            // Security P2 / Reviewer M1: freeze fiscal identity/money/CAE/QR/XML after Authorized.
            // Soft fields allowed: PdfBlobUri, UpdatedAt, LegalHold, FiscalYearEnd, RetainUntil,
            // Observations, ArcaResultCode, CreditedAmountArs (invoice remaining-balance).
            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public.platform_subscription_invoice_freeze_authorized()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = pg_catalog, public
                AS $fn$
                BEGIN
                    IF OLD."Status" = 2 THEN -- Authorized
                        IF NEW."Status" IS DISTINCT FROM OLD."Status"
                           OR NEW."AmountArs" IS DISTINCT FROM OLD."AmountArs"
                           OR NEW."Cae" IS DISTINCT FROM OLD."Cae"
                           OR NEW."CaeFchVto" IS DISTINCT FROM OLD."CaeFchVto"
                           OR NEW."CbteNro" IS DISTINCT FROM OLD."CbteNro"
                           OR NEW."CbteTipo" IS DISTINCT FROM OLD."CbteTipo"
                           OR NEW."PtoVta" IS DISTINCT FROM OLD."PtoVta"
                           OR NEW."CbteFch" IS DISTINCT FROM OLD."CbteFch"
                           OR NEW."Currency" IS DISTINCT FROM OLD."Currency"
                           OR NEW."QrJson" IS DISTINCT FROM OLD."QrJson"
                           OR NEW."QrUrl" IS DISTINCT FROM OLD."QrUrl"
                           OR NEW."ArcaRequestXml" IS DISTINCT FROM OLD."ArcaRequestXml"
                           OR NEW."ArcaResponseXml" IS DISTINCT FROM OLD."ArcaResponseXml"
                           OR NEW."ReceiverDocTipo" IS DISTINCT FROM OLD."ReceiverDocTipo"
                           OR NEW."ReceiverDocNro" IS DISTINCT FROM OLD."ReceiverDocNro"
                           OR NEW."ReceiverName" IS DISTINCT FROM OLD."ReceiverName"
                           OR NEW."ReceiverIvaCondition" IS DISTINCT FROM OLD."ReceiverIvaCondition"
                           OR NEW."AuthorizedPaymentId" IS DISTINCT FROM OLD."AuthorizedPaymentId"
                           OR NEW."SubscriptionChargeId" IS DISTINCT FROM OLD."SubscriptionChargeId"
                           OR NEW."SubscriptionInvoiceHookId" IS DISTINCT FROM OLD."SubscriptionInvoiceHookId"
                           OR NEW."StoreId" IS DISTINCT FROM OLD."StoreId"
                           OR NEW."StoreSubscriptionId" IS DISTINCT FROM OLD."StoreSubscriptionId"
                           OR NEW."IssuerId" IS DISTINCT FROM OLD."IssuerId"
                           OR NEW."Environment" IS DISTINCT FROM OLD."Environment"
                           OR NEW."IssuingMode" IS DISTINCT FROM OLD."IssuingMode"
                           OR NEW."Id" IS DISTINCT FROM OLD."Id"
                           OR NEW."CreatedAt" IS DISTINCT FROM OLD."CreatedAt"
                        THEN
                            RAISE EXCEPTION 'Authorized PlatformSubscriptionInvoice fiscal fields are immutable.'
                                USING ERRCODE = '27000';
                        END IF;
                    END IF;
                    RETURN NEW;
                END
                $fn$;

                DROP TRIGGER IF EXISTS trg_platform_subscription_invoice_freeze_authorized
                    ON public."PlatformSubscriptionInvoices";
                CREATE TRIGGER trg_platform_subscription_invoice_freeze_authorized
                    BEFORE UPDATE ON public."PlatformSubscriptionInvoices"
                    FOR EACH ROW
                    EXECUTE FUNCTION public.platform_subscription_invoice_freeze_authorized();

                CREATE OR REPLACE FUNCTION public.platform_subscription_credit_note_freeze_authorized()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = pg_catalog, public
                AS $fn$
                BEGIN
                    IF OLD."Status" = 2 THEN -- Authorized
                        IF NEW."Status" IS DISTINCT FROM OLD."Status"
                           OR NEW."AmountArs" IS DISTINCT FROM OLD."AmountArs"
                           OR NEW."Cae" IS DISTINCT FROM OLD."Cae"
                           OR NEW."CaeFchVto" IS DISTINCT FROM OLD."CaeFchVto"
                           OR NEW."CbteNro" IS DISTINCT FROM OLD."CbteNro"
                           OR NEW."CbteTipo" IS DISTINCT FROM OLD."CbteTipo"
                           OR NEW."PtoVta" IS DISTINCT FROM OLD."PtoVta"
                           OR NEW."CbteFch" IS DISTINCT FROM OLD."CbteFch"
                           OR NEW."Currency" IS DISTINCT FROM OLD."Currency"
                           OR NEW."QrJson" IS DISTINCT FROM OLD."QrJson"
                           OR NEW."QrUrl" IS DISTINCT FROM OLD."QrUrl"
                           OR NEW."ArcaRequestXml" IS DISTINCT FROM OLD."ArcaRequestXml"
                           OR NEW."ArcaResponseXml" IS DISTINCT FROM OLD."ArcaResponseXml"
                           OR NEW."OriginalInvoiceId" IS DISTINCT FROM OLD."OriginalInvoiceId"
                           OR NEW."ExternalRefundId" IS DISTINCT FROM OLD."ExternalRefundId"
                           OR NEW."Reason" IS DISTINCT FROM OLD."Reason"
                           OR NEW."StoreId" IS DISTINCT FROM OLD."StoreId"
                           OR NEW."IssuerId" IS DISTINCT FROM OLD."IssuerId"
                           OR NEW."Environment" IS DISTINCT FROM OLD."Environment"
                           OR NEW."IssuingMode" IS DISTINCT FROM OLD."IssuingMode"
                           OR NEW."Id" IS DISTINCT FROM OLD."Id"
                           OR NEW."CreatedAt" IS DISTINCT FROM OLD."CreatedAt"
                        THEN
                            RAISE EXCEPTION 'Authorized PlatformSubscriptionCreditNote fiscal fields are immutable.'
                                USING ERRCODE = '27000';
                        END IF;
                    END IF;
                    RETURN NEW;
                END
                $fn$;

                DROP TRIGGER IF EXISTS trg_platform_subscription_credit_note_freeze_authorized
                    ON public."PlatformSubscriptionCreditNotes";
                CREATE TRIGGER trg_platform_subscription_credit_note_freeze_authorized
                    BEFORE UPDATE ON public."PlatformSubscriptionCreditNotes"
                    FOR EACH ROW
                    EXECUTE FUNCTION public.platform_subscription_credit_note_freeze_authorized();
                """);

            // M2: durable remaining-balance — sum of non-Rejected NCs ≤ invoice AmountArs; sync CreditedAmountArs.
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
                        IF TG_OP = 'UPDATE'
                           AND OLD."OriginalInvoiceId" IS DISTINCT FROM NEW."OriginalInvoiceId" THEN
                            -- Recalc both invoices when OriginalInvoiceId moves (should be rare / frozen after auth).
                            PERFORM 1; -- fall through for NEW; handle OLD below
                        END IF;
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
                       AND n."Status" <> 3; -- Rejected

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

                DROP TRIGGER IF EXISTS trg_platform_subscription_credit_note_recalc_credited
                    ON public."PlatformSubscriptionCreditNotes";
                CREATE TRIGGER trg_platform_subscription_credit_note_recalc_credited
                    AFTER INSERT OR UPDATE OF "AmountArs", "Status", "OriginalInvoiceId" OR DELETE
                    ON public."PlatformSubscriptionCreditNotes"
                    FOR EACH ROW
                    EXECUTE FUNCTION public.platform_subscription_credit_note_recalc_credited();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS trg_platform_subscription_credit_note_recalc_credited
                    ON public."PlatformSubscriptionCreditNotes";
                DROP FUNCTION IF EXISTS public.platform_subscription_credit_note_recalc_credited();

                DROP TRIGGER IF EXISTS trg_platform_subscription_credit_note_freeze_authorized
                    ON public."PlatformSubscriptionCreditNotes";
                DROP FUNCTION IF EXISTS public.platform_subscription_credit_note_freeze_authorized();

                DROP TRIGGER IF EXISTS trg_platform_subscription_invoice_freeze_authorized
                    ON public."PlatformSubscriptionInvoices";
                DROP FUNCTION IF EXISTS public.platform_subscription_invoice_freeze_authorized();

                DROP FUNCTION IF EXISTS public.platform_subscription_credit_note_mark_authorized(
                    uuid, text, date, date, text, text, text, text, text, text, text);
                DROP FUNCTION IF EXISTS public.platform_subscription_invoice_mark_authorized(
                    uuid, text, date, date, text, text, text, text, text, text, text);
                """);

            // Restore table-level UPDATE as in AddPlatformSubscriptionInvoice974.
            migrationBuilder.Sql(
                """
                REVOKE UPDATE ON TABLE public."PlatformSubscriptionInvoices" FROM arggon_app;
                REVOKE UPDATE ON TABLE public."PlatformSubscriptionCreditNotes" FROM arggon_app;
                GRANT UPDATE ON TABLE public."PlatformSubscriptionInvoices" TO arggon_app;
                GRANT UPDATE ON TABLE public."PlatformSubscriptionCreditNotes" TO arggon_app;
                """);

            migrationBuilder.DropCheckConstraint(
                name: "CK_PlatformFiscalIssuers_DistinctPointOfSale",
                table: "PlatformFiscalIssuers");

            migrationBuilder.DropColumn(
                name: "ArcaRequestXml",
                table: "PlatformSubscriptionInvoices");

            migrationBuilder.DropColumn(
                name: "ArcaResponseXml",
                table: "PlatformSubscriptionInvoices");

            migrationBuilder.DropColumn(
                name: "CreditedAmountArs",
                table: "PlatformSubscriptionInvoices");

            migrationBuilder.DropColumn(
                name: "ArcaRequestXml",
                table: "PlatformSubscriptionCreditNotes");

            migrationBuilder.DropColumn(
                name: "ArcaResponseXml",
                table: "PlatformSubscriptionCreditNotes");
        }
    }
}
