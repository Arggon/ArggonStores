using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddStoreReceptorProfile974 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ReceptorRequeuedAt",
                table: "SubscriptionInvoiceHooks",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReceptorCondicionIvaId",
                table: "Stores",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReceptorConditionKey",
                table: "Stores",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReceptorDocNro",
                table: "Stores",
                type: "character varying(11)",
                maxLength: 11,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReceptorDocTipo",
                table: "Stores",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReceptorName",
                table: "Stores",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReceptorProfileVersion",
                table: "Stores",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReceptorUpdatedAt",
                table: "Stores",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ReceptorRequeuedAt",
                table: "SubscriptionInvoiceHooks");

            migrationBuilder.DropColumn(
                name: "ReceptorCondicionIvaId",
                table: "Stores");

            migrationBuilder.DropColumn(
                name: "ReceptorConditionKey",
                table: "Stores");

            migrationBuilder.DropColumn(
                name: "ReceptorDocNro",
                table: "Stores");

            migrationBuilder.DropColumn(
                name: "ReceptorDocTipo",
                table: "Stores");

            migrationBuilder.DropColumn(
                name: "ReceptorName",
                table: "Stores");

            migrationBuilder.DropColumn(
                name: "ReceptorProfileVersion",
                table: "Stores");

            migrationBuilder.DropColumn(
                name: "ReceptorUpdatedAt",
                table: "Stores");
        }
    }
}
