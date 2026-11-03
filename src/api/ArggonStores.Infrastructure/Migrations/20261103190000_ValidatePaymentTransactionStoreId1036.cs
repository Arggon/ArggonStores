using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #1036 / ADR-0008 S4 / #827 lock recipe: <c>VALIDATE CONSTRAINT</c> for the
    /// NOT VALID Stores FK, order-store composite FK, and StoreId NOT NULL CHECK
    /// from <c>AddPaymentTransactionStoreId1036</c> (SHARE UPDATE EXCLUSIVE), then
    /// <c>SET NOT NULL</c> and drop the CHECK. Reversible Down re-opens nullability
    /// and re-adds the CHECK as NOT VALID (FKs stay).
    /// </summary>
    public partial class ValidatePaymentTransactionStoreId1036 : Migration
    {
        private const string StoresFk = "FK_PaymentTransactions_Stores_StoreId";
        private const string OrderStoreFk = "FK_PaymentTransactions_EcommerceOrders_Id_StoreId";
        private const string StoreIdNotNullCheck = "CK_PaymentTransactions_StoreId_NotNull";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET lock_timeout = '5s';", suppressTransaction: true);
            migrationBuilder.Sql(
                $"""ALTER TABLE "PaymentTransactions" VALIDATE CONSTRAINT "{StoresFk}";""",
                suppressTransaction: true);
            migrationBuilder.Sql(
                $"""ALTER TABLE "PaymentTransactions" VALIDATE CONSTRAINT "{OrderStoreFk}";""",
                suppressTransaction: true);
            migrationBuilder.Sql(
                $"""ALTER TABLE "PaymentTransactions" VALIDATE CONSTRAINT "{StoreIdNotNullCheck}";""",
                suppressTransaction: true);

            // After VALIDATE, SET NOT NULL is a metadata change (no full rewrite).
            migrationBuilder.Sql(
                """ALTER TABLE "PaymentTransactions" ALTER COLUMN "StoreId" SET NOT NULL;""",
                suppressTransaction: true);
            migrationBuilder.Sql(
                $"""ALTER TABLE "PaymentTransactions" DROP CONSTRAINT "{StoreIdNotNullCheck}";""",
                suppressTransaction: true);
            migrationBuilder.Sql("RESET lock_timeout;", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET lock_timeout = '5s';", suppressTransaction: true);
            migrationBuilder.Sql(
                $"""
                ALTER TABLE "PaymentTransactions"
                  ADD CONSTRAINT "{StoreIdNotNullCheck}"
                  CHECK ("StoreId" IS NOT NULL) NOT VALID;
                """,
                suppressTransaction: true);
            migrationBuilder.Sql(
                """ALTER TABLE "PaymentTransactions" ALTER COLUMN "StoreId" DROP NOT NULL;""",
                suppressTransaction: true);
            migrationBuilder.Sql("RESET lock_timeout;", suppressTransaction: true);
        }
    }
}
