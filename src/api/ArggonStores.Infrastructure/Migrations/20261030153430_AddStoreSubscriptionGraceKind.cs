using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #973 Slice 4 / PD1: nullable <c>StoreSubscriptions.GraceKind</c> (EndOfTrial=0, PastDue=1).
    /// Expand-only, reversible Down. Backfill is the only historical inference — runtime clocks
    /// read the column, never re-derive from timestamps (Architect).
    /// EndOfTrial where GraceStartedAt = TrialEndsAt; PastDue for gap statuses where
    /// GraceStartedAt is set and differs from TrialEndsAt.
    /// </summary>
    public partial class AddStoreSubscriptionGraceKind : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<int>(
                name: "GraceKind",
                table: "StoreSubscriptions",
                type: "integer",
                nullable: true);

            // EndOfTrial = 0
            migrationBuilder.Sql(
                """
                UPDATE "StoreSubscriptions"
                SET "GraceKind" = 0
                WHERE "GraceStartedAt" IS NOT NULL
                  AND "GraceStartedAt" = "TrialEndsAt"
                  AND "GraceKind" IS NULL;
                """);

            // PastDue = 1 (gap statuses with a grace that is not end-of-trial)
            migrationBuilder.Sql(
                """
                UPDATE "StoreSubscriptions"
                SET "GraceKind" = 1
                WHERE "Status" IN (3, 4, 5)
                  AND "GraceStartedAt" IS NOT NULL
                  AND "GraceStartedAt" <> "TrialEndsAt"
                  AND "GraceKind" IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.DropColumn(
                name: "GraceKind",
                table: "StoreSubscriptions");
        }
    }
}
