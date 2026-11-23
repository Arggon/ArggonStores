using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{






















    public partial class AddOrderAttentionHistory : Migration
    {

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


        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");


            migrationBuilder.Sql("""DROP TABLE IF EXISTS "OrderAttentionHistory";""");

            migrationBuilder.Sql("""DROP FUNCTION IF EXISTS public."OrderAttentionHistory_guard"();""");
        }
    }
}
