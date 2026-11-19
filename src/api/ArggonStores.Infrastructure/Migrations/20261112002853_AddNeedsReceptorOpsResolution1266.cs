using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <inheritdoc />
    /// <summary>
    /// #1266 ops resolution (<c>task-1266-needsreceptor-out-of-window-ops</c>):
    /// <c>SubscriptionInvoiceHooks.InvoiceDateOverride date NULL</c> — the ART business date an
    /// audited PlatformAdmin re-date chose as the <c>CbteFch</c> basis (null for every worker-owned
    /// hook; the worker/processor fall back to the <c>CreatedAt</c>-derived ART date) plus the
    /// partial index on parked rows (<c>Status = 3</c>) used by the ops list/summary and the worker
    /// gauges. No fiscal-snapshot column is touched and nothing is backfilled.
    /// Down drops the index and the column. It is refused once a <c>NotInvoiceable</c> hook
    /// (<c>Status = 4</c>) or an audited override exists, because rolling back would erase the
    /// audited ops resolution history (55000; keep the migration and roll back only the app).
    /// lock_timeout 5s on Up and Down (expand/contract: additive, null-default metadata-only).
    /// Parent: 20261111233117_DropSubscriptionConstanciaInsertFill1195.
    /// </summary>
    public partial class AddNeedsReceptorOpsResolution1266 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<DateOnly>(
                name: "InvoiceDateOverride",
                table: "SubscriptionInvoiceHooks",
                type: "date",
                nullable: true);

            // Ops list/summary + worker parked gauges read only Status=3 rows, oldest CreatedAt first.
            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionInvoiceHooks_NeedsReceptor",
                table: "SubscriptionInvoiceHooks",
                column: "CreatedAt",
                filter: "\"Status\" = 3");
        }

        /// <inheritdoc />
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
