using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #974 H1 / Architect: build OneUnknownPerPos unique indexes CONCURRENTLY (suppressTransaction).
    /// Indexes are DB-only (not in EF model); pair with Unknown974 triggers that rely on them.
    /// </summary>
    public partial class BuildUnknownPerPosIndexesConcurrently974 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET lock_timeout = 0;", suppressTransaction: true);
            migrationBuilder.Sql(
                """
                CREATE UNIQUE INDEX CONCURRENTLY IF NOT EXISTS "UQ_PlatformSubInv_OneUnknownPerPos"
                    ON public."PlatformSubscriptionInvoices" ("IssuerId", "Environment", "PtoVta", "CbteTipo")
                    WHERE "Status" = 5;
                """,
                suppressTransaction: true);
            migrationBuilder.Sql(
                """
                CREATE UNIQUE INDEX CONCURRENTLY IF NOT EXISTS "UQ_PlatformSubCN_OneUnknownPerPos"
                    ON public."PlatformSubscriptionCreditNotes" ("IssuerId", "Environment", "PtoVta", "CbteTipo")
                    WHERE "Status" = 5;
                """,
                suppressTransaction: true);
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF NOT EXISTS (
                        SELECT 1 FROM pg_index i
                        JOIN pg_class c ON c.oid = i.indexrelid
                        WHERE c.relname = 'UQ_PlatformSubInv_OneUnknownPerPos' AND i.indisvalid
                    ) OR NOT EXISTS (
                        SELECT 1 FROM pg_index i
                        JOIN pg_class c ON c.oid = i.indexrelid
                        WHERE c.relname = 'UQ_PlatformSubCN_OneUnknownPerPos' AND i.indisvalid
                    ) THEN
                        RAISE EXCEPTION '#974 OneUnknownPerPos indexes missing or INVALID after CREATE UNIQUE INDEX CONCURRENTLY';
                    END IF;
                END $$;
                """,
                suppressTransaction: true);
            migrationBuilder.Sql("RESET lock_timeout;", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """DROP INDEX CONCURRENTLY IF EXISTS public."UQ_PlatformSubInv_OneUnknownPerPos";""",
                suppressTransaction: true);
            migrationBuilder.Sql(
                """DROP INDEX CONCURRENTLY IF EXISTS public."UQ_PlatformSubCN_OneUnknownPerPos";""",
                suppressTransaction: true);
        }
    }
}
