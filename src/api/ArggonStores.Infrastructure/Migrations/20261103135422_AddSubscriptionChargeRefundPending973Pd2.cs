using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #973 PD2 / Data: add-only <c>SubscriptionCharges.RefundPending</c>
    /// boolean NOT NULL DEFAULT false (late success on Cancelled). Reversible Down.
    /// Platform webhook partial unique is built CONCURRENTLY in the next migration.
    /// </summary>
    public partial class AddSubscriptionChargeRefundPending973Pd2 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "RefundPending",
                table: "SubscriptionCharges",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RefundPending",
                table: "SubscriptionCharges");
        }
    }
}
