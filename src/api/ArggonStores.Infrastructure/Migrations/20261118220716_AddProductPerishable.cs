using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// Adds <c>Products.Perishable</c> (default false) for the buyer-facing
    /// arrepentimiento exemption notice (Disp. 954/2025 art. 3.d, CCyC art. 1.116).
    /// Non-destructive, server default false.
    /// </summary>
    public partial class AddProductPerishable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Perishable",
                table: "Products",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Perishable",
                table: "Products");
        }
    }
}
