using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPerStoreMercadoPagoCredentials : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_WebhookEvents_NextRetryAt",
                table: "WebhookEvents");

            migrationBuilder.DropIndex(
                name: "IX_WebhookEvents_Provider_ProviderReference",
                table: "WebhookEvents");

            migrationBuilder.AddColumn<Guid>(
                name: "StoreId",
                table: "WebhookEvents",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MercadoPagoAccessTokenEncrypted",
                table: "StoreSettings",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "MercadoPagoAuthorizedAt",
                table: "StoreSettings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MercadoPagoCollectorId",
                table: "StoreSettings",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "MercadoPagoEnabled",
                table: "StoreSettings",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MercadoPagoMode",
                table: "StoreSettings",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MercadoPagoPublicKey",
                table: "StoreSettings",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MercadoPagoRefreshTokenEncrypted",
                table: "StoreSettings",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "MercadoPagoUpdatedAt",
                table: "StoreSettings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MercadoPagoUserId",
                table: "StoreSettings",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MercadoPagoWebhookSecretEncrypted",
                table: "StoreSettings",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebhookEvents_Provider_StoreId_ProviderReference",
                table: "WebhookEvents",
                columns: new[] { "Provider", "StoreId", "ProviderReference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebhookEvents_StoreId_NextRetryAt",
                table: "WebhookEvents",
                columns: new[] { "StoreId", "NextRetryAt" },
                filter: "\"Status\" = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_WebhookEvents_Provider_StoreId_ProviderReference",
                table: "WebhookEvents");

            migrationBuilder.DropIndex(
                name: "IX_WebhookEvents_StoreId_NextRetryAt",
                table: "WebhookEvents");

            migrationBuilder.DropColumn(
                name: "StoreId",
                table: "WebhookEvents");

            migrationBuilder.DropColumn(
                name: "MercadoPagoAccessTokenEncrypted",
                table: "StoreSettings");

            migrationBuilder.DropColumn(
                name: "MercadoPagoAuthorizedAt",
                table: "StoreSettings");

            migrationBuilder.DropColumn(
                name: "MercadoPagoCollectorId",
                table: "StoreSettings");

            migrationBuilder.DropColumn(
                name: "MercadoPagoEnabled",
                table: "StoreSettings");

            migrationBuilder.DropColumn(
                name: "MercadoPagoMode",
                table: "StoreSettings");

            migrationBuilder.DropColumn(
                name: "MercadoPagoPublicKey",
                table: "StoreSettings");

            migrationBuilder.DropColumn(
                name: "MercadoPagoRefreshTokenEncrypted",
                table: "StoreSettings");

            migrationBuilder.DropColumn(
                name: "MercadoPagoUpdatedAt",
                table: "StoreSettings");

            migrationBuilder.DropColumn(
                name: "MercadoPagoUserId",
                table: "StoreSettings");

            migrationBuilder.DropColumn(
                name: "MercadoPagoWebhookSecretEncrypted",
                table: "StoreSettings");

            migrationBuilder.CreateIndex(
                name: "IX_WebhookEvents_NextRetryAt",
                table: "WebhookEvents",
                column: "NextRetryAt",
                filter: "\"Status\" = 0");

            migrationBuilder.CreateIndex(
                name: "IX_WebhookEvents_Provider_ProviderReference",
                table: "WebhookEvents",
                columns: new[] { "Provider", "ProviderReference" },
                unique: true);
        }
    }
}
