using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddStoreFiscalData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "ActivityStartDate",
                table: "Stores",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Cuit",
                table: "Stores",
                type: "character varying(11)",
                maxLength: 11,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GrossIncomeNumber",
                table: "Stores",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IvaCondition",
                table: "Stores",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LegalName",
                table: "Stores",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ActivityStartDate",
                table: "Stores");

            migrationBuilder.DropColumn(
                name: "Cuit",
                table: "Stores");

            migrationBuilder.DropColumn(
                name: "GrossIncomeNumber",
                table: "Stores");

            migrationBuilder.DropColumn(
                name: "IvaCondition",
                table: "Stores");

            migrationBuilder.DropColumn(
                name: "LegalName",
                table: "Stores");
        }
    }
}
