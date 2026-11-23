using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{






    public partial class ValidatePaymentIdConstraints : Migration
    {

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


        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
