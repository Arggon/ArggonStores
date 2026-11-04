using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #973 Slice 5 / PD5: downgrade hysteresis on StoreSubscriptions + GMV_90 window columns on SubscriptionCharges.
    /// Expand-only; reversible Down. Flag for Data gate.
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

            migrationBuilder.AddColumn<decimal>(
                name: "Gmv90Ars",
                table: "StoreSubscriptions",
                type: "numeric(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "VolumeWindowStart",
                table: "StoreSubscriptions",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "VolumeWindowEnd",
                table: "StoreSubscriptions",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Gmv90Ars",
                table: "SubscriptionCharges",
                type: "numeric(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "WindowStart",
                table: "SubscriptionCharges",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "WindowEnd",
                table: "SubscriptionCharges",
                type: "date",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.DropColumn(
                name: "VolumeWindowEnd",
                table: "StoreSubscriptions");

            migrationBuilder.DropColumn(
                name: "VolumeWindowStart",
                table: "StoreSubscriptions");

            migrationBuilder.DropColumn(
                name: "Gmv90Ars",
                table: "StoreSubscriptions");

            migrationBuilder.DropColumn(
                name: "WindowEnd",
                table: "SubscriptionCharges");

            migrationBuilder.DropColumn(
                name: "WindowStart",
                table: "SubscriptionCharges");

            migrationBuilder.DropColumn(
                name: "Gmv90Ars",
                table: "SubscriptionCharges");

            migrationBuilder.DropColumn(
                name: "BandDowngradeStreak",
                table: "StoreSubscriptions");

            migrationBuilder.DropColumn(
                name: "BandDowngradeCountedPeriodStart",
                table: "StoreSubscriptions");
        }
    }
}
