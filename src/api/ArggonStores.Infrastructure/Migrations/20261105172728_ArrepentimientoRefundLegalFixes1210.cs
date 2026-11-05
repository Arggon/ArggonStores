using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>#1218 Legal/Finance/Data follow-up: FailureCount, NcPending, Failed-in-overdue, pending-charges index.</summary>
    public partial class ArrepentimientoRefundLegalFixes1210 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.DropIndex(
                name: "IX_SubChargeRefundAtt_OverdueSweep",
                table: "SubscriptionChargeRefundAttempts");

            migrationBuilder.AddColumn<bool>(
                name: "NcPending",
                table: "SubscriptionCharges",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "FailureCount",
                table: "SubscriptionChargeRefundAttempts",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_SubChargeRefundAtt_OverdueSweep",
                table: "SubscriptionChargeRefundAttempts",
                columns: new[] { "Status", "CreatedAt", "Id" },
                filter: "\"Status\" IN (0, 1, 3, 4)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SubChargeRefundAtt_FailureCountNonNeg",
                table: "SubscriptionChargeRefundAttempts",
                sql: "\"FailureCount\" >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionCharges_RefundPendingApproved",
                table: "SubscriptionCharges",
                column: "Id",
                filter: "\"RefundPending\" = TRUE AND \"Status\" = 'Approved'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.DropIndex(
                name: "IX_SubscriptionCharges_RefundPendingApproved",
                table: "SubscriptionCharges");

            migrationBuilder.DropIndex(
                name: "IX_SubChargeRefundAtt_OverdueSweep",
                table: "SubscriptionChargeRefundAttempts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SubChargeRefundAtt_FailureCountNonNeg",
                table: "SubscriptionChargeRefundAttempts");

            migrationBuilder.DropColumn(
                name: "NcPending",
                table: "SubscriptionCharges");

            migrationBuilder.DropColumn(
                name: "FailureCount",
                table: "SubscriptionChargeRefundAttempts");

            migrationBuilder.CreateIndex(
                name: "IX_SubChargeRefundAtt_OverdueSweep",
                table: "SubscriptionChargeRefundAttempts",
                columns: new[] { "Status", "CreatedAt", "Id" },
                filter: "\"Status\" IN (0, 1, 4)");
        }
    }
}
