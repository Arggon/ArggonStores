using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    public partial class ConvergeAppRolePrivileges : Migration
    {
        internal static readonly string[] Statements =
        [
            "SET LOCAL lock_timeout = '5s';",
            """
            REVOKE EXECUTE ON FUNCTION public.platform_subscription_attempt_block_truncate() FROM PUBLIC;
            REVOKE EXECUTE ON FUNCTION public.platform_subscription_attempt_block_update() FROM PUBLIC;
            REVOKE EXECUTE ON FUNCTION public.platform_subscription_attempt_force_created_xact_id() FROM PUBLIC;
            REVOKE EXECUTE ON FUNCTION public.platform_subscription_charge_freeze_columns() FROM PUBLIC;
            REVOKE EXECUTE ON FUNCTION public.platform_subscription_charge_refund_attempt_freeze_columns() FROM PUBLIC;
            REVOKE EXECUTE ON FUNCTION public.platform_subscription_charge_refund_attempt_guard_insert() FROM PUBLIC;
            REVOKE EXECUTE ON FUNCTION public.platform_subscription_credit_note_attempts_purge_expired(
                p_store_id uuid, p_as_of date, p_limit integer) FROM PUBLIC;
            REVOKE EXECUTE ON FUNCTION public.platform_subscription_credit_note_mark_authorized(
                p_id uuid, p_cae text, p_cae_fch_vto date, p_cbte_fch date, p_qr_json text,
                p_qr_url text, p_pdf_blob_uri text, p_arca_request_xml text, p_arca_response_xml text,
                p_arca_result_code text, p_observations text)
                FROM PUBLIC;
            REVOKE EXECUTE ON FUNCTION public.platform_subscription_invoice_attempts_purge_expired(
                p_store_id uuid, p_as_of date, p_limit integer) FROM PUBLIC;
            REVOKE EXECUTE ON FUNCTION public.platform_subscription_invoice_mark_authorized(
                p_id uuid, p_cae text, p_cae_fch_vto date, p_cbte_fch date, p_qr_json text,
                p_qr_url text, p_pdf_blob_uri text, p_arca_request_xml text, p_arca_response_xml text,
                p_arca_result_code text, p_observations text)
                FROM PUBLIC;
            REVOKE EXECUTE ON FUNCTION public.purge_authorization_mint(
                p_store_id uuid, p_reason text, p_actor_oid text, p_actor_tid text, p_auth_time bigint,
                p_amr_summary text, p_acrs_summary text, p_correlation_id uuid)
                FROM PUBLIC;
            REVOKE EXECUTE ON FUNCTION public.purge_state_ensure_pending(
                p_store_id uuid, p_suspended_at timestamp with time zone,
                p_purge_eligible_at timestamp with time zone)
                FROM PUBLIC;
            REVOKE EXECUTE ON FUNCTION public.purge_state_mark_export_completed(
                p_store_id uuid, p_suspended_at timestamp with time zone,
                p_purge_eligible_at timestamp with time zone, p_actor_oid text, p_actor_tid text,
                p_correlation_id uuid)
                FROM PUBLIC;
            REVOKE EXECUTE ON FUNCTION public.purge_state_transition(
                p_store_id uuid, p_action text, p_last_step text, p_counts_json text,
                p_authorization_id uuid)
                FROM PUBLIC;
            REVOKE EXECUTE ON FUNCTION public.subscription_constancia_release_legal_hold(
                p_id uuid, p_reason text, p_actor uuid) FROM PUBLIC;
            REVOKE EXECUTE ON FUNCTION public.subscription_constancia_retention_audit() FROM PUBLIC;
            """,
            """
            REVOKE ALL ON SCHEMA public FROM arggon_app;
            REVOKE ALL ON ALL TABLES IN SCHEMA public FROM arggon_app;
            REVOKE ALL ON ALL SEQUENCES IN SCHEMA public FROM arggon_app;
            DO $$
            DECLARE
                r record;
            BEGIN
                FOR r IN
                    SELECT p.oid, p.proname, pg_catalog.pg_get_function_identity_arguments(p.oid) AS args
                    FROM pg_catalog.pg_proc p
                    WHERE p.pronamespace = 'public'::regnamespace
                      AND EXISTS (SELECT 1 FROM pg_catalog.aclexplode(p.proacl) a
                                  WHERE a.grantee = 'arggon_app'::regrole)
                    ORDER BY p.oid
                LOOP
                    EXECUTE pg_catalog.format('REVOKE ALL ON FUNCTION public.%I(%s) FROM arggon_app',
                        r.proname, r.args);
                END LOOP;
                IF EXISTS (SELECT 1 FROM pg_catalog.pg_proc p, pg_catalog.aclexplode(p.proacl) a
                           WHERE p.pronamespace = 'public'::regnamespace
                             AND a.grantee = 'arggon_app'::regrole) THEN
                    RAISE EXCEPTION '#140: arggon_app still holds privileges on a function of public; '
                                   'not revocable by the owner';
                END IF;
            END
            $$;
            REVOKE ALL ("ErrorCode", "ProviderMessageId", "Status", "UpdatedAt")
                ON TABLE public."EmailSendRecords" FROM arggon_app;
            REVOKE ALL ("ConsumedAt", "RunId") ON TABLE public."OperationalPurgeAuthorizations" FROM arggon_app;
            REVOKE ALL ("AmountArs", "ArcaRequestXml", "ArcaResponseXml", "ArcaResultCode", "CbteFch",
                "CbteNro", "CbteTipo", "Currency", "ExternalRefundId", "FiscalYearEnd",
                "LastConsultResponseXml", "LastConsultedAt", "LegalHold", "Observations", "PdfBlobUri",
                "PtoVta", "Reason", "RetainUntil", "Status", "UpdatedAt")
                ON TABLE public."PlatformSubscriptionCreditNotes" FROM arggon_app;
            REVOKE ALL ("AmountArs", "ArcaRequestXml", "ArcaResponseXml", "ArcaResultCode", "CbteFch",
                "CbteNro", "CbteTipo", "CreditedAmountArs", "Currency", "FiscalYearEnd",
                "LastConsultResponseXml", "LastConsultedAt", "LegalHold", "Observations", "PdfBlobUri",
                "PtoVta", "ReceiverDocNro", "ReceiverDocTipo", "ReceiverIvaCondition", "ReceiverName",
                "RetainUntil", "Status", "UpdatedAt")
                ON TABLE public."PlatformSubscriptionInvoices" FROM arggon_app;
            REVOKE ALL ("ErrorCode", "FailureCount", "MpRefundId", "RequestedAt", "SettledAt", "Status",
                "UpdatedAt")
                ON TABLE public."SubscriptionChargeRefundAttempts" FROM arggon_app;
            REVOKE ALL ("NcPending", "RefundPending", "UpdatedAt")
                ON TABLE public."SubscriptionCharges" FROM arggon_app;
            REVOKE ALL ("LegalHold", "RetainUntil") ON TABLE public."SubscriptionConstancias" FROM arggon_app;
            ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA public REVOKE ALL ON TABLES FROM arggon_app;
            ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER REVOKE ALL ON TABLES FROM arggon_app;
            ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA public REVOKE ALL ON SEQUENCES FROM arggon_app;
            ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER REVOKE ALL ON SEQUENCES FROM arggon_app;
            ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA public REVOKE ALL ON FUNCTIONS FROM arggon_app;
            ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER REVOKE ALL ON FUNCTIONS FROM arggon_app;
            """,
            """
            GRANT USAGE ON SCHEMA public TO arggon_app;
            GRANT SELECT ON TABLE public."OperationalPurgeAuthorizations",
                public."PlatformFiscalIssuers", public."StoreOperationalPurgeStates",
                public."SubscriptionConstanciaRetentionEvents", public."SubscriptionPlans",
                public."__EFMigrationsHistory"
                TO arggon_app;
            GRANT SELECT, INSERT ON TABLE public."EmailSendRecords", public."FederatedCatalogItems",
                public."FederatedStores", public."FiscalArchiveBillingCharges",
                public."FiscalArchiveBillingEvents", public."FiscalArchiveMpPayments",
                public."MerchantAgreementAcceptances", public."MerchantAgreementDocuments",
                public."MonotributoTripwireAudits", public."OperationalPurgeStepAudits",
                public."OrderAttentionHistory", public."OrderWithdrawalRequests",
                public."PlatformAudits", public."PlatformSubscriptionCreditNoteAttempts",
                public."PlatformSubscriptionCreditNotes", public."PlatformSubscriptionInvoiceAttempts",
                public."PlatformSubscriptionInvoices", public."ProductImages",
                public."StoreLegalHoldEvents", public."StoreSubscriptionEvents",
                public."SubscriptionCancellationRequests", public."SubscriptionChargeRefundAttempts",
                public."SubscriptionCharges", public."SubscriptionConstanciaDeliveries",
                public."SubscriptionConstancias"
                TO arggon_app;
            GRANT SELECT, INSERT, UPDATE ON TABLE public."StoreSubscriptions",
                public."SubscriptionInvoiceHooks"
                TO arggon_app;
            GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE public."CashShifts", public."CashTransactions",
                public."Categories", public."CustomerAddresses", public."Customers",
                public."EcommerceCartItems", public."EcommerceCarts", public."EcommerceOrderItems",
                public."EcommerceOrders", public."MercadoPagoOAuthStates", public."PaymentTransactions",
                public."ProductPriceHistories", public."Products", public."RefreshTokens",
                public."SaleItems", public."Sales", public."StockMovements", public."StoreCustomers",
                public."StoreInventories", public."StoreProductPrices", public."StoreProducts",
                public."StoreSettings", public."Stores", public."Users", public."WebhookEvents"
                TO arggon_app;
            """,
            """
            DO $$
            BEGIN
                IF to_regclass('public."MercadoPagoReconcileStates"') IS NOT NULL THEN
                    GRANT SELECT, INSERT, UPDATE ON TABLE public."MercadoPagoReconcileStates" TO arggon_app;
                END IF;
            END
            $$;
            """,
            """
            DO $$
            BEGIN
                IF to_regclass('public."DataTransferConsents"') IS NOT NULL THEN
                    GRANT SELECT, INSERT, DELETE ON TABLE public."DataTransferConsents" TO arggon_app;
                END IF;
            END
            $$;
            """,
            """
            DO $$
            BEGIN
                IF EXISTS (
                    SELECT 1 FROM information_schema.columns
                    WHERE table_schema = 'public'
                      AND table_name = 'FederatedStores'
                      AND column_name = 'Cuit'
                ) THEN
                    GRANT UPDATE ON TABLE public."FederatedStores" TO arggon_app;
                END IF;
            END
            $$;
            """,
            """
            GRANT UPDATE ("ErrorCode", "ProviderMessageId", "Status", "UpdatedAt")
                ON TABLE public."EmailSendRecords" TO arggon_app;
            GRANT UPDATE ("ConsumedAt", "RunId") ON TABLE public."OperationalPurgeAuthorizations" TO arggon_app;
            GRANT UPDATE ("AmountArs", "ArcaRequestXml", "ArcaResponseXml", "ArcaResultCode", "CbteFch",
                "CbteNro", "CbteTipo", "Currency", "ExternalRefundId", "FiscalYearEnd",
                "LastConsultResponseXml", "LastConsultedAt", "LegalHold", "Observations", "PdfBlobUri",
                "PtoVta", "Reason", "RetainUntil", "Status", "UpdatedAt")
                ON TABLE public."PlatformSubscriptionCreditNotes" TO arggon_app;
            GRANT UPDATE ("AmountArs", "ArcaRequestXml", "ArcaResponseXml", "ArcaResultCode", "CbteFch",
                "CbteNro", "CbteTipo", "CreditedAmountArs", "Currency", "FiscalYearEnd",
                "LastConsultResponseXml", "LastConsultedAt", "LegalHold", "Observations", "PdfBlobUri",
                "PtoVta", "ReceiverDocNro", "ReceiverDocTipo", "ReceiverIvaCondition", "ReceiverName",
                "RetainUntil", "Status", "UpdatedAt")
                ON TABLE public."PlatformSubscriptionInvoices" TO arggon_app;
            GRANT UPDATE ("ErrorCode", "FailureCount", "MpRefundId", "RequestedAt", "SettledAt",
                "Status", "UpdatedAt")
                ON TABLE public."SubscriptionChargeRefundAttempts" TO arggon_app;
            GRANT UPDATE ("NcPending", "RefundPending", "UpdatedAt")
                ON TABLE public."SubscriptionCharges" TO arggon_app;
            GRANT UPDATE ("LegalHold", "RetainUntil") ON TABLE public."SubscriptionConstancias" TO arggon_app;
            """,
            """
            GRANT EXECUTE ON FUNCTION public.platform_subscription_credit_note_mark_authorized(
                p_id uuid, p_cae text, p_cae_fch_vto date, p_cbte_fch date, p_qr_json text,
                p_qr_url text, p_pdf_blob_uri text, p_arca_request_xml text, p_arca_response_xml text,
                p_arca_result_code text, p_observations text)
                TO arggon_app;
            GRANT EXECUTE ON FUNCTION public.platform_subscription_invoice_mark_authorized(
                p_id uuid, p_cae text, p_cae_fch_vto date, p_cbte_fch date, p_qr_json text,
                p_qr_url text, p_pdf_blob_uri text, p_arca_request_xml text, p_arca_response_xml text,
                p_arca_result_code text, p_observations text)
                TO arggon_app;
            GRANT EXECUTE ON FUNCTION public.purge_authorization_mint(
                p_store_id uuid, p_reason text, p_actor_oid text, p_actor_tid text, p_auth_time bigint,
                p_amr_summary text, p_acrs_summary text, p_correlation_id uuid)
                TO arggon_app;
            GRANT EXECUTE ON FUNCTION public.purge_state_ensure_pending(
                p_store_id uuid, p_suspended_at timestamp with time zone,
                p_purge_eligible_at timestamp with time zone)
                TO arggon_app;
            GRANT EXECUTE ON FUNCTION public.purge_state_mark_export_completed(
                p_store_id uuid, p_suspended_at timestamp with time zone,
                p_purge_eligible_at timestamp with time zone, p_actor_oid text, p_actor_tid text,
                p_correlation_id uuid)
                TO arggon_app;
            GRANT EXECUTE ON FUNCTION public.purge_state_transition(
                p_store_id uuid, p_action text, p_last_step text, p_counts_json text,
                p_authorization_id uuid)
                TO arggon_app;
            """,
            """
            ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA public GRANT SELECT, INSERT ON TABLES TO arggon_app;
            ALTER DEFAULT PRIVILEGES FOR ROLE CURRENT_USER IN SCHEMA public GRANT SELECT, USAGE ON SEQUENCES TO arggon_app;
            """,
        ];

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var statement in Statements)
            {
                migrationBuilder.Sql(statement);
            }
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("SELECT 1;");
        }
    }
}
