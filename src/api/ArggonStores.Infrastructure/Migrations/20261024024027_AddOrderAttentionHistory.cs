using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #783: append-only OrderAttentionHistory table (Gonzalo's decision on #783). Zero-downtime:
    /// it only creates a new, empty table, its indexes and trigger, in one transaction under
    /// SET LOCAL lock_timeout = '5s'. The only lock on an existing table is the brief SHARE ROW
    /// EXCLUSIVE on EcommerceOrders for the new FK (no scan, the table is empty); if it can't
    /// be had in 5s the migration fails fast and can simply be re-run. No backfill.
    /// Append-only is enforced in the database too: a BEFORE UPDATE OR DELETE row trigger
    /// raises for every role, including the table owner (REVOKE would not bind the owner, and
    /// FK cascades run as the owner; the order FK is RESTRICT so there is no cascade). The
    /// same trigger function checks on INSERT that StoreId equals the order's store.
    /// Known bypasses (Architect P3): the table owner can DISABLE or DROP the trigger; a session
    /// with session_replication_role = replica skips it; TRUNCATE (incl. TRUNCATE ... CASCADE from
    /// EcommerceOrders) fires no row trigger and is deliberately not blocked (test resets use it).
    /// All need owner/superuser rights, so the table is append-only against normal app writes,
    /// not against the owner, until the ADR-0008 role split gives the app a non-owner role.
    /// The function pins search_path = public, pg_temp and schema-qualifies its objects. The SQL
    /// is safe to re-run by hand: CREATE OR REPLACE FUNCTION, DROP TRIGGER IF EXISTS before
    /// CREATE TRIGGER, and IF EXISTS in Down.
    /// Down drops the table (and with it the trigger), then the function: it discards the
    /// history recorded since Up, which the app can live without (it falls back to the
    /// current flag on EcommerceOrders and the structured audit log).
    /// </summary>
    public partial class AddOrderAttentionHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.CreateTable(
                name: "OrderAttentionHistory",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreId = table.Column<Guid>(type: "uuid", nullable: false),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    Event = table.Column<short>(type: "smallint", nullable: false),
                    Reason = table.Column<int>(type: "integer", nullable: false),
                    ProviderPaymentId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ResolvedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderAttentionHistory", x => x.Id);
                    table.CheckConstraint("CK_OrderAttentionHistory_Event", "\"Event\" IN (1, 2)");
                    table.CheckConstraint("CK_OrderAttentionHistory_Reason", "\"Reason\" <> 0");
                    table.CheckConstraint("CK_OrderAttentionHistory_ResolvedBy", "(\"Event\" = 2) = (\"ResolvedBy\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_OrderAttentionHistory_EcommerceOrders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "EcommerceOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OrderAttentionHistory_OrderId_CreatedAt",
                table: "OrderAttentionHistory",
                columns: new[] { "OrderId", "CreatedAt" });

            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public."OrderAttentionHistory_guard"() RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = public, pg_temp
                AS $$
                BEGIN
                    IF TG_OP = 'INSERT' THEN
                        IF NOT EXISTS (SELECT 1 FROM public."EcommerceOrders" o
                                       WHERE o."Id" = NEW."OrderId" AND o."StoreId" = NEW."StoreId") THEN
                            RAISE EXCEPTION 'OrderAttentionHistory: StoreId % does not match the store of order %', NEW."StoreId", NEW."OrderId"
                                USING ERRCODE = '23514';
                        END IF;
                        RETURN NEW;
                    END IF;
                    RAISE EXCEPTION 'OrderAttentionHistory is append-only: % is not allowed', TG_OP
                        USING ERRCODE = '42501';
                END $$;
                """);
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS "trg_OrderAttentionHistory_append_only" ON "OrderAttentionHistory";
                CREATE TRIGGER "trg_OrderAttentionHistory_append_only"
                BEFORE INSERT OR UPDATE OR DELETE ON "OrderAttentionHistory"
                FOR EACH ROW EXECUTE FUNCTION public."OrderAttentionHistory_guard"();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            // Dropping the table drops its trigger; the function goes after it.
            migrationBuilder.Sql("""DROP TABLE IF EXISTS "OrderAttentionHistory";""");

            migrationBuilder.Sql("""DROP FUNCTION IF EXISTS public."OrderAttentionHistory_guard"();""");
        }
    }
}
