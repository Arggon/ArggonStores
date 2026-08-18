using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPgTrgmExtension : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS pg_trgm;");
            // Quote the index name so PostgreSQL does not fold it to lowercase;
            // otherwise the matching DROP INDEX in Down() would leave an orphan.
            migrationBuilder.Sql("CREATE INDEX \"IX_Products_Name_Trgm\" ON \"Products\" USING GIN (\"Name\" gin_trgm_ops);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS \"IX_Products_Name_Trgm\";");
        }
    }
}
