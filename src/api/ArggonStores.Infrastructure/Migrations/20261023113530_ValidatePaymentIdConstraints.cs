using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #759, Security R2-P3-1: validates the NOT VALID constraints added by
    /// AddPaymentIdsAndOrderAttention in a migration of its own, outside a transaction (the
    /// validating scan holds only SHARE UPDATE EXCLUSIVE). VALIDATE on an already-valid
    /// constraint is a no-op, so a retry after a failure is safe.
    /// </summary>
    public partial class ValidatePaymentIdConstraints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET lock_timeout = '5s';", suppressTransaction: true);
            migrationBuilder.Sql(
                """ALTER TABLE "PaymentTransactions" VALIDATE CONSTRAINT "CK_PaymentTransactions_RefundedAmount";""",
                suppressTransaction: true);
            migrationBuilder.Sql(
                """ALTER TABLE "EcommerceOrders" VALIDATE CONSTRAINT "CK_EcommerceOrders_AttentionResolvedAfterRaised";""",
                suppressTransaction: true);
            migrationBuilder.Sql(
                """ALTER TABLE "EcommerceOrders" VALIDATE CONSTRAINT "FK_EcommerceOrders_Users_AttentionResolvedBy";""",
                suppressTransaction: true);
            migrationBuilder.Sql("RESET lock_timeout;", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing to undo: validation does not change the schema.
        }
    }
}
