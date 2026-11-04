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
    ///   - XML octet_length caps on consult + Arca*Xml; column comments require sanitization before store
    ///   - Freeze: Authorized (incl. consult columns); Unknown allows only consult/LegalHold/UpdatedAt + resolve transition fields
    ///   - Recalc remaining-balance excludes Rejected only (Unknown NCs still count against the cap)
    ///   - Column UPDATE grants omit identity FKs/Ids; consult columns granted (asserted in check-app-role)
    /// Never-received number handling remains as implemented pending Gonzalo / A5 (open — not closed by this PR).
    /// Expand-only; lock_timeout 5s; reversible Down. FOR UPDATE on parent already on #1162; concurrency test covers it.
    /// </summary>
    public partial class AddPlatformSubscriptionInvoiceUnknown974 : Migration
    {
        private const int XmlMaxOctets = 1_048_576;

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

            // Security P2: DB size caps on retained ARCA / consult XML (1 MiB).
            migrationBuilder.AddCheckConstraint(
                name: "CK_PlatformSubInv_LastConsultXmlMax",
                table: "PlatformSubscriptionInvoices",
                sql: $"octet_length(COALESCE(\"LastConsultResponseXml\", '')) <= {XmlMaxOctets}");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PlatformSubInv_ArcaRequestXmlMax",
                table: "PlatformSubscriptionInvoices",
                sql: $"octet_length(COALESCE(\"ArcaRequestXml\", '')) <= {XmlMaxOctets}");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PlatformSubInv_ArcaResponseXmlMax",
                table: "PlatformSubscriptionInvoices",
                sql: $"octet_length(COALESCE(\"ArcaResponseXml\", '')) <= {XmlMaxOctets}");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PlatformSubCN_LastConsultXmlMax",
                table: "PlatformSubscriptionCreditNotes",
                sql: $"octet_length(COALESCE(\"LastConsultResponseXml\", '')) <= {XmlMaxOctets}");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PlatformSubCN_ArcaRequestXmlMax",
                table: "PlatformSubscriptionCreditNotes",
                sql: $"octet_length(COALESCE(\"ArcaRequestXml\", '')) <= {XmlMaxOctets}");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PlatformSubCN_ArcaResponseXmlMax",
                table: "PlatformSubscriptionCreditNotes",
                sql: $"octet_length(COALESCE(\"ArcaResponseXml\", '')) <= {XmlMaxOctets}");

            migrationBuilder.Sql(
                """
                COMMENT ON COLUMN public."PlatformSubscriptionInvoices"."LastConsultResponseXml" IS
                  'FECompConsultar body. MUST be sanitized before store: strip WSAA Token/Sign; parse with DTD off (XXE-safe); never log full XML; never expose to tenant APIs.';
                COMMENT ON COLUMN public."PlatformSubscriptionInvoices"."ArcaRequestXml" IS
                  'ARCA request body. MUST be sanitized before store: strip WSAA Token/Sign; parse with DTD off (XXE-safe); never log full XML; never expose to tenant APIs.';
                COMMENT ON COLUMN public."PlatformSubscriptionInvoices"."ArcaResponseXml" IS
                  'ARCA response body. MUST be sanitized before store: strip WSAA Token/Sign; parse with DTD off (XXE-safe); never log full XML; never expose to tenant APIs.';
                COMMENT ON COLUMN public."PlatformSubscriptionCreditNotes"."LastConsultResponseXml" IS
                  'FECompConsultar body. MUST be sanitized before store: strip WSAA Token/Sign; parse with DTD off (XXE-safe); never log full XML; never expose to tenant APIs.';
                COMMENT ON COLUMN public."PlatformSubscriptionCreditNotes"."ArcaRequestXml" IS
                  'ARCA request body. MUST be sanitized before store: strip WSAA Token/Sign; parse with DTD off (XXE-safe); never log full XML; never expose to tenant APIs.';
                COMMENT ON COLUMN public."PlatformSubscriptionCreditNotes"."ArcaResponseXml" IS
                  'ARCA response body. MUST be sanitized before store: strip WSAA Token/Sign; parse with DTD off (XXE-safe); never log full XML; never expose to tenant APIs.';
                """);

            // Security P2 / Reviewer L2: omit identity FKs/Ids/CreatedAt/Environment/IssuingMode from app UPDATE.
            // CAE/QR still omitted (DEFINER only). Consult columns granted (asserted positively in check-app-role).
            migrationBuilder.Sql(
                """
                REVOKE UPDATE ON TABLE public."PlatformSubscriptionInvoices" FROM arggon_app;
                GRANT UPDATE (
                    "ReceiverDocTipo", "ReceiverDocNro", "ReceiverName", "ReceiverIvaCondition",
                    "CbteTipo", "PtoVta", "CbteNro", "CbteFch", "AmountArs", "Currency",
                    "PdfBlobUri", "ArcaResultCode", "Observations", "ArcaRequestXml", "ArcaResponseXml",
                    "LastConsultedAt", "LastConsultResponseXml",
                    "Status", "UpdatedAt", "LegalHold", "FiscalYearEnd",
                    "RetainUntil", "CreditedAmountArs"
                ) ON TABLE public."PlatformSubscriptionInvoices" TO arggon_app;

                REVOKE UPDATE ON TABLE public."PlatformSubscriptionCreditNotes" FROM arggon_app;
                GRANT UPDATE (
                    "Reason", "ExternalRefundId",
                    "CbteTipo", "PtoVta", "CbteNro", "CbteFch", "AmountArs", "Currency",
                    "PdfBlobUri", "ArcaResultCode", "Observations", "ArcaRequestXml", "ArcaResponseXml",
                    "LastConsultedAt", "LastConsultResponseXml",
                    "Status", "UpdatedAt", "LegalHold", "FiscalYearEnd", "RetainUntil"
                ) ON TABLE public."PlatformSubscriptionCreditNotes" TO arggon_app;
                """);

            // Reviewer M2: Unknown NCs count against the remaining-balance cap (exclude Rejected only).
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
                       AND n."Status" <> 3; -- Rejected only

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

            // Reviewer L1 + Security P3: freeze Authorized (incl. consult cols) and Unknown (limited allow-list).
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
                           OR NEW."LastConsultedAt" IS DISTINCT FROM OLD."LastConsultedAt"
                           OR NEW."LastConsultResponseXml" IS DISTINCT FROM OLD."LastConsultResponseXml"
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
                    ELSIF OLD."Status" = 5 THEN -- Unknown
                        IF NEW."Status" IS DISTINCT FROM OLD."Status"
                           AND NEW."Status" NOT IN (2, 3) THEN
                            RAISE EXCEPTION 'Unknown PlatformSubscriptionInvoice may only transition to Authorized or Rejected.'
                                USING ERRCODE = '27000';
                        END IF;

                        -- Always frozen while Unknown (and across resolve): money, number, identity, receiver.
                        IF NEW."AmountArs" IS DISTINCT FROM OLD."AmountArs"
                           OR NEW."CbteNro" IS DISTINCT FROM OLD."CbteNro"
                           OR NEW."CbteTipo" IS DISTINCT FROM OLD."CbteTipo"
                           OR NEW."PtoVta" IS DISTINCT FROM OLD."PtoVta"
                           OR NEW."Currency" IS DISTINCT FROM OLD."Currency"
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
                           OR NEW."FiscalYearEnd" IS DISTINCT FROM OLD."FiscalYearEnd"
                           OR NEW."RetainUntil" IS DISTINCT FROM OLD."RetainUntil"
                        THEN
                            RAISE EXCEPTION 'Unknown PlatformSubscriptionInvoice fiscal/identity fields are immutable.'
                                USING ERRCODE = '27000';
                        END IF;

                        IF NEW."Status" = 5 THEN
                            -- Staying Unknown: only consult audit + LegalHold + UpdatedAt.
                            IF NEW."Cae" IS DISTINCT FROM OLD."Cae"
                               OR NEW."CaeFchVto" IS DISTINCT FROM OLD."CaeFchVto"
                               OR NEW."CbteFch" IS DISTINCT FROM OLD."CbteFch"
                               OR NEW."QrJson" IS DISTINCT FROM OLD."QrJson"
                               OR NEW."QrUrl" IS DISTINCT FROM OLD."QrUrl"
                               OR NEW."PdfBlobUri" IS DISTINCT FROM OLD."PdfBlobUri"
                               OR NEW."ArcaRequestXml" IS DISTINCT FROM OLD."ArcaRequestXml"
                               OR NEW."ArcaResponseXml" IS DISTINCT FROM OLD."ArcaResponseXml"
                               OR NEW."ArcaResultCode" IS DISTINCT FROM OLD."ArcaResultCode"
                               OR NEW."Observations" IS DISTINCT FROM OLD."Observations"
                            THEN
                                RAISE EXCEPTION 'Unknown PlatformSubscriptionInvoice may only update consult/LegalHold fields until resolved.'
                                    USING ERRCODE = '27000';
                            END IF;
                        ELSIF NEW."Status" = 2 THEN
                            -- Resolve → Authorized: CAE/QR/XML/observations/CbteFch allowed; consult cols may stay.
                            NULL;
                        ELSIF NEW."Status" = 3 THEN
                            -- Resolve → Rejected: result code / observations only (CbteNro already frozen above).
                            IF NEW."Cae" IS DISTINCT FROM OLD."Cae"
                               OR NEW."CaeFchVto" IS DISTINCT FROM OLD."CaeFchVto"
                               OR NEW."CbteFch" IS DISTINCT FROM OLD."CbteFch"
                               OR NEW."QrJson" IS DISTINCT FROM OLD."QrJson"
                               OR NEW."QrUrl" IS DISTINCT FROM OLD."QrUrl"
                               OR NEW."PdfBlobUri" IS DISTINCT FROM OLD."PdfBlobUri"
                               OR NEW."ArcaRequestXml" IS DISTINCT FROM OLD."ArcaRequestXml"
                               OR NEW."ArcaResponseXml" IS DISTINCT FROM OLD."ArcaResponseXml"
                            THEN
                                RAISE EXCEPTION 'Unknown→Rejected may not set CAE/QR/authorize XML fields.'
                                    USING ERRCODE = '27000';
                            END IF;
                        END IF;
                    END IF;
                    RETURN NEW;
                END
                $fn$;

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
                           OR NEW."LastConsultedAt" IS DISTINCT FROM OLD."LastConsultedAt"
                           OR NEW."LastConsultResponseXml" IS DISTINCT FROM OLD."LastConsultResponseXml"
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
                    ELSIF OLD."Status" = 5 THEN -- Unknown
                        IF NEW."Status" IS DISTINCT FROM OLD."Status"
                           AND NEW."Status" NOT IN (2, 3) THEN
                            RAISE EXCEPTION 'Unknown PlatformSubscriptionCreditNote may only transition to Authorized or Rejected.'
                                USING ERRCODE = '27000';
                        END IF;

                        IF NEW."AmountArs" IS DISTINCT FROM OLD."AmountArs"
                           OR NEW."CbteNro" IS DISTINCT FROM OLD."CbteNro"
                           OR NEW."CbteTipo" IS DISTINCT FROM OLD."CbteTipo"
                           OR NEW."PtoVta" IS DISTINCT FROM OLD."PtoVta"
                           OR NEW."Currency" IS DISTINCT FROM OLD."Currency"
                           OR NEW."OriginalInvoiceId" IS DISTINCT FROM OLD."OriginalInvoiceId"
                           OR NEW."ExternalRefundId" IS DISTINCT FROM OLD."ExternalRefundId"
                           OR NEW."Reason" IS DISTINCT FROM OLD."Reason"
                           OR NEW."StoreId" IS DISTINCT FROM OLD."StoreId"
                           OR NEW."IssuerId" IS DISTINCT FROM OLD."IssuerId"
                           OR NEW."Environment" IS DISTINCT FROM OLD."Environment"
                           OR NEW."IssuingMode" IS DISTINCT FROM OLD."IssuingMode"
                           OR NEW."Id" IS DISTINCT FROM OLD."Id"
                           OR NEW."CreatedAt" IS DISTINCT FROM OLD."CreatedAt"
                           OR NEW."FiscalYearEnd" IS DISTINCT FROM OLD."FiscalYearEnd"
                           OR NEW."RetainUntil" IS DISTINCT FROM OLD."RetainUntil"
                        THEN
                            RAISE EXCEPTION 'Unknown PlatformSubscriptionCreditNote fiscal/identity fields are immutable.'
                                USING ERRCODE = '27000';
                        END IF;

                        IF NEW."Status" = 5 THEN
                            IF NEW."Cae" IS DISTINCT FROM OLD."Cae"
                               OR NEW."CaeFchVto" IS DISTINCT FROM OLD."CaeFchVto"
                               OR NEW."CbteFch" IS DISTINCT FROM OLD."CbteFch"
                               OR NEW."QrJson" IS DISTINCT FROM OLD."QrJson"
                               OR NEW."QrUrl" IS DISTINCT FROM OLD."QrUrl"
                               OR NEW."PdfBlobUri" IS DISTINCT FROM OLD."PdfBlobUri"
                               OR NEW."ArcaRequestXml" IS DISTINCT FROM OLD."ArcaRequestXml"
                               OR NEW."ArcaResponseXml" IS DISTINCT FROM OLD."ArcaResponseXml"
                               OR NEW."ArcaResultCode" IS DISTINCT FROM OLD."ArcaResultCode"
                               OR NEW."Observations" IS DISTINCT FROM OLD."Observations"
                            THEN
                                RAISE EXCEPTION 'Unknown PlatformSubscriptionCreditNote may only update consult/LegalHold fields until resolved.'
                                    USING ERRCODE = '27000';
                            END IF;
                        ELSIF NEW."Status" = 3 THEN
                            IF NEW."Cae" IS DISTINCT FROM OLD."Cae"
                               OR NEW."CaeFchVto" IS DISTINCT FROM OLD."CaeFchVto"
                               OR NEW."CbteFch" IS DISTINCT FROM OLD."CbteFch"
                               OR NEW."QrJson" IS DISTINCT FROM OLD."QrJson"
                               OR NEW."QrUrl" IS DISTINCT FROM OLD."QrUrl"
                               OR NEW."PdfBlobUri" IS DISTINCT FROM OLD."PdfBlobUri"
                               OR NEW."ArcaRequestXml" IS DISTINCT FROM OLD."ArcaRequestXml"
                               OR NEW."ArcaResponseXml" IS DISTINCT FROM OLD."ArcaResponseXml"
                            THEN
                                RAISE EXCEPTION 'Unknown→Rejected credit note may not set CAE/QR/authorize XML fields.'
                                    USING ERRCODE = '27000';
                            END IF;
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

            // Restore Authorized-only freeze (pre-Unknown) without consult-column freeze.
            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public.platform_subscription_invoice_freeze_authorized()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = pg_catalog, public
                AS $fn$
                BEGIN
                    IF OLD."Status" = 2 THEN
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

                CREATE OR REPLACE FUNCTION public.platform_subscription_credit_note_freeze_authorized()
                RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = pg_catalog, public
                AS $fn$
                BEGIN
                    IF OLD."Status" = 2 THEN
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

            migrationBuilder.DropCheckConstraint(name: "CK_PlatformSubInv_ArcaResponseXmlMax", table: "PlatformSubscriptionInvoices");
            migrationBuilder.DropCheckConstraint(name: "CK_PlatformSubInv_ArcaRequestXmlMax", table: "PlatformSubscriptionInvoices");
            migrationBuilder.DropCheckConstraint(name: "CK_PlatformSubInv_LastConsultXmlMax", table: "PlatformSubscriptionInvoices");
            migrationBuilder.DropCheckConstraint(name: "CK_PlatformSubCN_ArcaResponseXmlMax", table: "PlatformSubscriptionCreditNotes");
            migrationBuilder.DropCheckConstraint(name: "CK_PlatformSubCN_ArcaRequestXmlMax", table: "PlatformSubscriptionCreditNotes");
            migrationBuilder.DropCheckConstraint(name: "CK_PlatformSubCN_LastConsultXmlMax", table: "PlatformSubscriptionCreditNotes");

            migrationBuilder.DropCheckConstraint(name: "CK_PlatformSubInv_NumberedRequireCbteNro", table: "PlatformSubscriptionInvoices");
            migrationBuilder.DropCheckConstraint(name: "CK_PlatformSubInv_UnknownRequiresCbteNro", table: "PlatformSubscriptionInvoices");
            migrationBuilder.DropCheckConstraint(name: "CK_PlatformSubCN_NumberedRequireCbteNro", table: "PlatformSubscriptionCreditNotes");
            migrationBuilder.DropCheckConstraint(name: "CK_PlatformSubCN_UnknownRequiresCbteNro", table: "PlatformSubscriptionCreditNotes");

            // Restore pre-Unknown column grants (incl. identity cols; without consult cols).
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

            migrationBuilder.DropColumn(name: "LastConsultResponseXml", table: "PlatformSubscriptionInvoices");
            migrationBuilder.DropColumn(name: "LastConsultedAt", table: "PlatformSubscriptionInvoices");
            migrationBuilder.DropColumn(name: "LastConsultResponseXml", table: "PlatformSubscriptionCreditNotes");
            migrationBuilder.DropColumn(name: "LastConsultedAt", table: "PlatformSubscriptionCreditNotes");
        }
    }
}
