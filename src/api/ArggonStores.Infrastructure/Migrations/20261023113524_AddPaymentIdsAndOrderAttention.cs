using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #759 schema (agreed with ArggonStores Data). Additive only: every new column is
    /// nullable or NOT NULL DEFAULT 0 (no table rewrite on PostgreSQL 11+); no existing
    /// column is changed or dropped. EcommerceOrderStatus.Refunded (= 6) needs no DDL: the
    /// Status column is an int. The indexes are created CONCURRENTLY by the next
    /// migration (AddAttentionAndRestoreIndexes); the global unique payment-id index and
    /// the backfill are the backfill-payment-ids DbScripts job, never a migration.
    /// </summary>
    public partial class AddPaymentIdsAndOrderAttention : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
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

            // Security P3-2 / Data L2: constraints are added NOT VALID (brief lock only,
            // bounded by lock_timeout) and validated afterwards outside the migration
            // transaction, so the validating scan holds only SHARE UPDATE EXCLUSIVE.
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(
                """ALTER TABLE "PaymentTransactions" ADD CONSTRAINT "CK_PaymentTransactions_RefundedAmount" CHECK ("RefundedAmount" IS NULL OR ("RefundedAmount" >= 0 AND "RefundedAmount" <= "Amount")) NOT VALID;""");
            migrationBuilder.Sql(
                """ALTER TABLE "EcommerceOrders" ADD CONSTRAINT "CK_EcommerceOrders_AttentionResolvedAfterRaised" CHECK ("AttentionResolvedAt" IS NULL OR "AttentionResolvedAt" >= "AttentionRaisedAt") NOT VALID;""");
            migrationBuilder.Sql(
                """ALTER TABLE "EcommerceOrders" ADD CONSTRAINT "FK_EcommerceOrders_Users_AttentionResolvedBy" FOREIGN KEY ("AttentionResolvedBy") REFERENCES "Users" ("Id") ON DELETE SET NULL NOT VALID;""");

            migrationBuilder.Sql(
                """ALTER TABLE "PaymentTransactions" VALIDATE CONSTRAINT "CK_PaymentTransactions_RefundedAmount";""",
                suppressTransaction: true);
            migrationBuilder.Sql(
                """ALTER TABLE "EcommerceOrders" VALIDATE CONSTRAINT "CK_EcommerceOrders_AttentionResolvedAfterRaised";""",
                suppressTransaction: true);
            migrationBuilder.Sql(
                """ALTER TABLE "EcommerceOrders" VALIDATE CONSTRAINT "FK_EcommerceOrders_Users_AttentionResolvedBy";""",
                suppressTransaction: true);
        }

        /// <summary>
        /// Data L3: lossy. Dropping ProviderPaymentId/ProviderStatus/RefundedAmount and the
        /// attention columns discards every payment id and flag written after deploy
        /// (ProviderReference keeps only the preference id). Only for dev/test or an
        /// immediate rollback before any webhook was processed; in prod restore from backup.
        /// </summary>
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
