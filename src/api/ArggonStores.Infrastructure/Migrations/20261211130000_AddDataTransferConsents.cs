using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    public partial class AddDataTransferConsents : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.CreateTable(
                name: "DataTransferConsents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SubjectKind = table.Column<short>(type: "smallint", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uuid", nullable: true),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: true),
                    StoreId = table.Column<Guid>(type: "uuid", nullable: true),
                    Provider = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Country = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    TextVersion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    TextSha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    Locale = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ConsentedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    IpAddress = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    UserAgent = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DataTransferConsents", x => x.Id);
                    table.CheckConstraint("CK_DataTransferConsents_Subject", "(\"SubjectKind\" = 1 AND \"CustomerId\" IS NOT NULL AND \"OrderId\" IS NULL AND \"StoreId\" IS NULL) OR (\"SubjectKind\" = 2 AND \"OrderId\" IS NOT NULL AND \"StoreId\" IS NOT NULL) OR (\"SubjectKind\" = 3 AND \"StoreId\" IS NOT NULL AND \"CustomerId\" IS NULL AND \"OrderId\" IS NULL)");
                    table.CheckConstraint("CK_DataTransferConsents_SubjectKind", "\"SubjectKind\" IN (1, 2, 3)");
                    table.CheckConstraint("CK_DataTransferConsents_TextSha256", "\"TextSha256\" ~ '^[0-9a-f]{64}$'");
                    table.ForeignKey(
                        name: "FK_DataTransferConsents_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DataTransferConsents_EcommerceOrders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "EcommerceOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DataTransferConsents_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DataTransferConsents_CustomerId",
                table: "DataTransferConsents",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_DataTransferConsents_OrderId",
                table: "DataTransferConsents",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_DataTransferConsents_StoreId",
                table: "DataTransferConsents",
                column: "StoreId");

            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        GRANT SELECT, INSERT, DELETE ON TABLE public."DataTransferConsents" TO arggon_app;
                        REVOKE UPDATE, TRUNCATE, REFERENCES, TRIGGER ON TABLE public."DataTransferConsents" FROM arggon_app;
                    END IF;
                END $$;
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.DropTable(
                name: "DataTransferConsents");
        }
    }
}
