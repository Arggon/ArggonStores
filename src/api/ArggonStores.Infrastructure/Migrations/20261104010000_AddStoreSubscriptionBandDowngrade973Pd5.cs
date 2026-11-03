using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #973 Slice 5 / PD5: add-only downgrade hysteresis columns on StoreSubscriptions.
    /// <c>BandDowngradeStreak</c> NOT NULL DEFAULT 0; <c>BandDowngradeCountedPeriodStart</c> nullable.
    /// Flag for Data gate (expand-only, reversible Down).
    /// </summary>
    public partial class AddStoreSubscriptionBandDowngrade973Pd5 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<int>(
                name: "BandDowngradeStreak",
                table: "StoreSubscriptions",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "BandDowngradeCountedPeriodStart",
                table: "StoreSubscriptions",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.DropColumn(
                name: "BandDowngradeStreak",
                table: "StoreSubscriptions");

            migrationBuilder.DropColumn(
                name: "BandDowngradeCountedPeriodStart",
                table: "StoreSubscriptions");
        }
    }
}
