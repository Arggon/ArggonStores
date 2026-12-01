using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{

    public partial class AddFederatedStoresAndSettings : Migration
    {

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FederationApiKeyEncrypted",
                table: "StoreSettings",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "FederationInstanceId",
                table: "StoreSettings",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FederationLastError",
                table: "StoreSettings",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "FederationLastSyncedAtUtc",
                table: "StoreSettings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FederationPublicStorefrontUrl",
                table: "StoreSettings",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "FederatedStores",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    InstanceId = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Subdomain = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    PublicStorefrontUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Address = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Phone = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    Email = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    Hours = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    LogoUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Latitude = table.Column<double>(type: "double precision", nullable: true),
                    Longitude = table.Column<double>(type: "double precision", nullable: true),
                    ApiKeyHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    RegisteredAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastHeartbeatUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FederatedStores", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "FederatedCatalogItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FederatedStoreId = table.Column<Guid>(type: "uuid", nullable: false),
                    ExternalProductId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Barcode = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    UnitType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Stock = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FederatedCatalogItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FederatedCatalogItems_FederatedStores_FederatedStoreId",
                        column: x => x.FederatedStoreId,
                        principalTable: "FederatedStores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FederatedCatalogItems_Barcode",
                table: "FederatedCatalogItems",
                column: "Barcode",
                filter: "\"Barcode\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FederatedCatalogItems_FederatedStoreId_ExternalProductId",
                table: "FederatedCatalogItems",
                columns: new[] { "FederatedStoreId", "ExternalProductId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FederatedStores_InstanceId",
                table: "FederatedStores",
                column: "InstanceId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FederatedStores_Status_LastHeartbeatUtc",
                table: "FederatedStores",
                columns: new[] { "Status", "LastHeartbeatUtc" });
        }


        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FederatedCatalogItems");

            migrationBuilder.DropTable(
                name: "FederatedStores");

            migrationBuilder.DropColumn(
                name: "FederationApiKeyEncrypted",
                table: "StoreSettings");

            migrationBuilder.DropColumn(
                name: "FederationInstanceId",
                table: "StoreSettings");

            migrationBuilder.DropColumn(
                name: "FederationLastError",
                table: "StoreSettings");

            migrationBuilder.DropColumn(
                name: "FederationLastSyncedAtUtc",
                table: "StoreSettings");

            migrationBuilder.DropColumn(
                name: "FederationPublicStorefrontUrl",
                table: "StoreSettings");
        }
    }
}
