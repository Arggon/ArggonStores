using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{








    public partial class AddPaymentIdsAndOrderAttention : Migration
    {

        protected override void Up(MigrationBuilder migrationBuilder)
        {



            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<Guid>(
                name: "EcommerceOrderId",
                table: "StockMovements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Reason",
                table: "StockMovements",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ProviderPaymentId",
                table: "PaymentTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProviderStatus",
                table: "PaymentTransactions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ProviderStatusAt",
                table: "PaymentTransactions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "RefundedAmount",
                table: "PaymentTransactions",
                type: "numeric(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "AttentionRaisedAt",
                table: "EcommerceOrders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AttentionReason",
                table: "EcommerceOrders",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "AttentionResolvedAt",
                table: "EcommerceOrders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AttentionResolvedBy",
                table: "EcommerceOrders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "StockRestoredAt",
                table: "EcommerceOrders",
                type: "timestamp with time zone",
                nullable: true);



            migrationBuilder.Sql(
                """ALTER TABLE "PaymentTransactions" ADD CONSTRAINT "CK_PaymentTransactions_RefundedAmount" CHECK ("RefundedAmount" IS NULL OR ("RefundedAmount" >= 0 AND "RefundedAmount" <= "Amount")) NOT VALID;""");
            migrationBuilder.Sql(
                """ALTER TABLE "EcommerceOrders" ADD CONSTRAINT "CK_EcommerceOrders_AttentionResolvedAfterRaised" CHECK ("AttentionResolvedAt" IS NULL OR "AttentionResolvedAt" >= "AttentionRaisedAt") NOT VALID;""");
            migrationBuilder.Sql(
                """ALTER TABLE "EcommerceOrders" ADD CONSTRAINT "FK_EcommerceOrders_Users_AttentionResolvedBy" FOREIGN KEY ("AttentionResolvedBy") REFERENCES "Users" ("Id") ON DELETE SET NULL NOT VALID;""");

        }







        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_EcommerceOrders_Users_AttentionResolvedBy",
                table: "EcommerceOrders");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PaymentTransactions_RefundedAmount",
                table: "PaymentTransactions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_EcommerceOrders_AttentionResolvedAfterRaised",
                table: "EcommerceOrders");

            migrationBuilder.DropColumn(
                name: "EcommerceOrderId",
                table: "StockMovements");

            migrationBuilder.DropColumn(
                name: "Reason",
                table: "StockMovements");

            migrationBuilder.DropColumn(
                name: "ProviderPaymentId",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "ProviderStatus",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "ProviderStatusAt",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "RefundedAmount",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "AttentionRaisedAt",
                table: "EcommerceOrders");

            migrationBuilder.DropColumn(
                name: "AttentionReason",
                table: "EcommerceOrders");

            migrationBuilder.DropColumn(
                name: "AttentionResolvedAt",
                table: "EcommerceOrders");

            migrationBuilder.DropColumn(
                name: "AttentionResolvedBy",
                table: "EcommerceOrders");

            migrationBuilder.DropColumn(
                name: "StockRestoredAt",
                table: "EcommerceOrders");
        }
    }
}
