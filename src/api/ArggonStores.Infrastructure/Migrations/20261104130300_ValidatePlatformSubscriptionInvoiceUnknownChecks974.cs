using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #974 M1 / #827: VALIDATE the ten NOT VALID CHECKs from AddPlatformSubscriptionInvoiceUnknown974
    /// (SHARE UPDATE EXCLUSIVE — online-safe).
    /// </summary>
    public partial class ValidatePlatformSubscriptionInvoiceUnknownChecks974 : Migration
    {
        private static readonly string[] InvoiceChecks =
        [
            "CK_PlatformSubInv_NumberedRequireCbteNro",
            "CK_PlatformSubInv_UnknownRequiresCbteNro",
            "CK_PlatformSubInv_LastConsultXmlMax",
            "CK_PlatformSubInv_ArcaRequestXmlMax",
            "CK_PlatformSubInv_ArcaResponseXmlMax",
        ];

        private static readonly string[] CreditNoteChecks =
        [
            "CK_PlatformSubCN_NumberedRequireCbteNro",
            "CK_PlatformSubCN_UnknownRequiresCbteNro",
            "CK_PlatformSubCN_LastConsultXmlMax",
            "CK_PlatformSubCN_ArcaRequestXmlMax",
            "CK_PlatformSubCN_ArcaResponseXmlMax",
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET lock_timeout = '5s';", suppressTransaction: true);
            foreach (var name in InvoiceChecks)
            {
                migrationBuilder.Sql(
                    $"""ALTER TABLE public."PlatformSubscriptionInvoices" VALIDATE CONSTRAINT "{name}";""",
                    suppressTransaction: true);
            }

            foreach (var name in CreditNoteChecks)
            {
                migrationBuilder.Sql(
                    $"""ALTER TABLE public."PlatformSubscriptionCreditNotes" VALIDATE CONSTRAINT "{name}";""",
                    suppressTransaction: true);
            }

            migrationBuilder.Sql("RESET lock_timeout;", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // PostgreSQL cannot un-VALIDATE; re-add as NOT VALID after drop (mirrors #1036 style).
            migrationBuilder.Sql("SET lock_timeout = '5s';", suppressTransaction: true);
            migrationBuilder.Sql(
                """
                ALTER TABLE public."PlatformSubscriptionInvoices" DROP CONSTRAINT IF EXISTS "CK_PlatformSubInv_NumberedRequireCbteNro";
                ALTER TABLE public."PlatformSubscriptionInvoices" DROP CONSTRAINT IF EXISTS "CK_PlatformSubInv_UnknownRequiresCbteNro";
                ALTER TABLE public."PlatformSubscriptionInvoices" DROP CONSTRAINT IF EXISTS "CK_PlatformSubInv_LastConsultXmlMax";
                ALTER TABLE public."PlatformSubscriptionInvoices" DROP CONSTRAINT IF EXISTS "CK_PlatformSubInv_ArcaRequestXmlMax";
                ALTER TABLE public."PlatformSubscriptionInvoices" DROP CONSTRAINT IF EXISTS "CK_PlatformSubInv_ArcaResponseXmlMax";
                ALTER TABLE public."PlatformSubscriptionCreditNotes" DROP CONSTRAINT IF EXISTS "CK_PlatformSubCN_NumberedRequireCbteNro";
                ALTER TABLE public."PlatformSubscriptionCreditNotes" DROP CONSTRAINT IF EXISTS "CK_PlatformSubCN_UnknownRequiresCbteNro";
                ALTER TABLE public."PlatformSubscriptionCreditNotes" DROP CONSTRAINT IF EXISTS "CK_PlatformSubCN_LastConsultXmlMax";
                ALTER TABLE public."PlatformSubscriptionCreditNotes" DROP CONSTRAINT IF EXISTS "CK_PlatformSubCN_ArcaRequestXmlMax";
                ALTER TABLE public."PlatformSubscriptionCreditNotes" DROP CONSTRAINT IF EXISTS "CK_PlatformSubCN_ArcaResponseXmlMax";

                ALTER TABLE public."PlatformSubscriptionInvoices"
                  ADD CONSTRAINT "CK_PlatformSubInv_NumberedRequireCbteNro"
                  CHECK ("Status" NOT IN (1, 2, 5) OR "CbteNro" IS NOT NULL) NOT VALID;
                ALTER TABLE public."PlatformSubscriptionInvoices"
                  ADD CONSTRAINT "CK_PlatformSubInv_UnknownRequiresCbteNro"
                  CHECK ("Status" <> 5 OR "CbteNro" IS NOT NULL) NOT VALID;
                ALTER TABLE public."PlatformSubscriptionInvoices"
                  ADD CONSTRAINT "CK_PlatformSubInv_LastConsultXmlMax"
                  CHECK (octet_length(COALESCE("LastConsultResponseXml", '')) <= 1048576) NOT VALID;
                ALTER TABLE public."PlatformSubscriptionInvoices"
                  ADD CONSTRAINT "CK_PlatformSubInv_ArcaRequestXmlMax"
                  CHECK (octet_length(COALESCE("ArcaRequestXml", '')) <= 1048576) NOT VALID;
                ALTER TABLE public."PlatformSubscriptionInvoices"
                  ADD CONSTRAINT "CK_PlatformSubInv_ArcaResponseXmlMax"
                  CHECK (octet_length(COALESCE("ArcaResponseXml", '')) <= 1048576) NOT VALID;
                ALTER TABLE public."PlatformSubscriptionCreditNotes"
                  ADD CONSTRAINT "CK_PlatformSubCN_NumberedRequireCbteNro"
                  CHECK ("Status" NOT IN (1, 2, 5) OR "CbteNro" IS NOT NULL) NOT VALID;
                ALTER TABLE public."PlatformSubscriptionCreditNotes"
                  ADD CONSTRAINT "CK_PlatformSubCN_UnknownRequiresCbteNro"
                  CHECK ("Status" <> 5 OR "CbteNro" IS NOT NULL) NOT VALID;
                ALTER TABLE public."PlatformSubscriptionCreditNotes"
                  ADD CONSTRAINT "CK_PlatformSubCN_LastConsultXmlMax"
                  CHECK (octet_length(COALESCE("LastConsultResponseXml", '')) <= 1048576) NOT VALID;
                ALTER TABLE public."PlatformSubscriptionCreditNotes"
                  ADD CONSTRAINT "CK_PlatformSubCN_ArcaRequestXmlMax"
                  CHECK (octet_length(COALESCE("ArcaRequestXml", '')) <= 1048576) NOT VALID;
                ALTER TABLE public."PlatformSubscriptionCreditNotes"
                  ADD CONSTRAINT "CK_PlatformSubCN_ArcaResponseXmlMax"
                  CHECK (octet_length(COALESCE("ArcaResponseXml", '')) <= 1048576) NOT VALID;
                """,
                suppressTransaction: true);
            migrationBuilder.Sql("RESET lock_timeout;", suppressTransaction: true);
        }
    }
}
