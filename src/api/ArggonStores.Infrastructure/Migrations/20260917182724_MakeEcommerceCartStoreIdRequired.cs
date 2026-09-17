using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MakeEcommerceCartStoreIdRequired : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // EcommerceCart.StoreId is required since the storefront became
            // store-scoped: the only creation path (CartService.UpsertCartAsync)
            // always receives a subdomain-resolved store id, and every read path
            // filters carts by an exact StoreId match — a cart with a NULL StoreId
            // is unreachable by any API surface. The column was still created
            // nullable in InitialCreate, so any dead row from the brief
            // pre-store-scoping window (dev-era, 2026-04-27..28) is deleted here
            // before enforcing NOT NULL; cart items cascade via FK.
            migrationBuilder.Sql(
                """
                DELETE FROM "EcommerceCarts"
                WHERE "StoreId" IS NULL;
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "StoreId",
                table: "EcommerceCarts",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "StoreId",
                table: "EcommerceCarts",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");
        }
    }
}
