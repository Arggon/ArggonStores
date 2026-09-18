using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MakeEcommerceOrderStoreIdRequired : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // EcommerceOrder.StoreId is required: orders are only created through
            // checkout (OrderService.CreateOrderAsync) against a subdomain-resolved
            // active store, and the StoreId is stamped from the cart's (also
            // required) StoreId. Every payment, receipt, sale and stock flow is
            // store-scoped — an order without a store could never be paid.
            //
            // Databases managed by migrations start at InitialCreate (2026-04-29),
            // which postdates store-scoped cart creation (31a19c78, 2026-04-28),
            // so no NULL-StoreId orders can exist in any live DB.
            //
            // Unlike MakeEcommerceCartStoreIdRequired (carts are disposable dead
            // data), orders are business records and are never deleted here: if the
            // impossible does happen, this migration fails with a distinctive
            // message so a human can decide what to do with the row. There is no
            // Guid.Empty backfill — a fabricated store id would corrupt every
            // store-scoped report and stock flow.
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM "EcommerceOrders" WHERE "StoreId" IS NULL) THEN
                        RAISE EXCEPTION 'MakeEcommerceOrderStoreIdRequired: found EcommerceOrders rows with NULL StoreId; orders are business records and were not deleted or backfilled — resolve them manually before migrating';
                    END IF;
                END $$;
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "StoreId",
                table: "EcommerceOrders",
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
                table: "EcommerceOrders",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");
        }
    }
}
