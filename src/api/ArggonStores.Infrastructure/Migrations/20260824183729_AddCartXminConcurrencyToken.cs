using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCartXminConcurrencyToken : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "EcommerceCarts");

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "EcommerceCarts",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "xmin",
                table: "EcommerceCarts");

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "EcommerceCarts",
                type: "bytea",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);
        }
    }
}
