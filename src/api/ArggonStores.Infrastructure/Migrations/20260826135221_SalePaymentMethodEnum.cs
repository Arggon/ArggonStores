using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SalePaymentMethodEnum : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE "Sales"
                SET "PaymentMethod" = CASE
                    WHEN lower("PaymentMethod") = 'card' THEN 'Card'
                    ELSE 'Cash'
                END
                WHERE "PaymentMethod" IS NOT NULL AND lower("PaymentMethod") IN ('cash', 'card');

                UPDATE "Sales"
                SET "PaymentMethod" = 'Cash'
                WHERE "PaymentMethod" IS NULL OR lower("PaymentMethod") NOT IN ('cash', 'card');
                """);

            migrationBuilder.AlterColumn<string>(
                name: "PaymentMethod",
                table: "Sales",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Cash",
                oldClrType: typeof(string),
                oldType: "character varying(50)",
                oldMaxLength: 50,
                oldNullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "PaymentMethod",
                table: "Sales",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20);
        }
    }
}
