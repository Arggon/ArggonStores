using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{














    public partial class AddNeedsReceptorOpsResolution1266 : Migration
    {

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<DateOnly>(
                name: "InvoiceDateOverride",
                table: "SubscriptionInvoiceHooks",
                type: "date",
                nullable: true);


            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionInvoiceHooks_NeedsReceptor",
                table: "SubscriptionInvoiceHooks",
                column: "CreatedAt",
                filter: "\"Status\" = 3");
        }


        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (
                        SELECT 1
                        FROM "SubscriptionInvoiceHooks"
                        WHERE "Status" = 4 OR "InvoiceDateOverride" IS NOT NULL) THEN
                        RAISE EXCEPTION
                          '#1266 Down refused: NotInvoiceable hooks (Status=4) or audited invoice-date overrides exist. Down would erase the audited ops resolution history; keep the migration and roll back only the app. See docs/runbooks/platform-invoice-parked-hooks.md'
                          USING ERRCODE = '55000';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropIndex(
                name: "IX_SubscriptionInvoiceHooks_NeedsReceptor",
                table: "SubscriptionInvoiceHooks");

            migrationBuilder.DropColumn(
                name: "InvoiceDateOverride",
                table: "SubscriptionInvoiceHooks");
        }
    }
}
