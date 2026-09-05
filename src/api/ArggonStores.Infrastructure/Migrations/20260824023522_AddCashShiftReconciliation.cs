using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCashShiftReconciliation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "AdjustedAt",
                table: "CashShifts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AdjustedByUserId",
                table: "CashShifts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AdjustmentNote",
                table: "CashShifts",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ApprovedAt",
                table: "CashShifts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ApprovedByUserId",
                table: "CashShifts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReconciliationStatus",
                table: "CashShifts",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AdjustedAt",
                table: "CashShifts");

            migrationBuilder.DropColumn(
                name: "AdjustedByUserId",
                table: "CashShifts");

            migrationBuilder.DropColumn(
                name: "AdjustmentNote",
                table: "CashShifts");

            migrationBuilder.DropColumn(
                name: "ApprovedAt",
                table: "CashShifts");

            migrationBuilder.DropColumn(
                name: "ApprovedByUserId",
                table: "CashShifts");

            migrationBuilder.DropColumn(
                name: "ReconciliationStatus",
                table: "CashShifts");
        }
    }
}
