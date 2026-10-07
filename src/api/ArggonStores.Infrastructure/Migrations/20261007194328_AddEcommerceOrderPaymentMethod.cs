using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddEcommerceOrderPaymentMethod : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // task-pickup-cash-payment: hand-tuned default — the scaffold picked up
            // the string conversion's CLR default ("") but the backfill contract is
            // Card: every legacy order was an online MercadoPago order. PostgreSQL
            // applies the DEFAULT to existing rows while adding the column, so
            // legacy orders read back as Card (the EF model deliberately carries no
            // HasDefaultValue — see the PosDbContext EcommerceOrder mapping).
            migrationBuilder.AddColumn<string>(
                name: "PaymentMethod",
                table: "EcommerceOrders",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Card");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PaymentMethod",
                table: "EcommerceOrders");
        }
    }
}
