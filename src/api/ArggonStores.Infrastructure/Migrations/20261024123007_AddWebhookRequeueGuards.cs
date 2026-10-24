using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddWebhookRequeueGuards : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // #844 convention: WebhookEvents is written by every webhook; never queue behind
            // a long lock (ADD COLUMN with a constant default is metadata-only on PG 11+).
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<string>(
                name: "LastProviderState",
                table: "WebhookEvents",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RequeueCount",
                table: "WebhookEvents",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "RequeueRequested",
                table: "WebhookEvents",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LastProviderState",
                table: "WebhookEvents");

            migrationBuilder.DropColumn(
                name: "RequeueCount",
                table: "WebhookEvents");

            migrationBuilder.DropColumn(
                name: "RequeueRequested",
                table: "WebhookEvents");
        }
    }
}
