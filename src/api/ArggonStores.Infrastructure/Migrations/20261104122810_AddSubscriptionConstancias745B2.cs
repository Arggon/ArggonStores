using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <inheritdoc />
    /// <summary>
    /// #745 B2: append-only Ley 24.240 art. 10 ter constancia record (placeholder template seam).
    /// After AddSubscriptionCancellationRequests745 and PD5 AddStoreSubscriptionBandDowngrade973Pd5. arggon_app SELECT+INSERT only; channel stays
    /// Pendiente until #1005 + counsel wires delivery.
    /// Data M1: partial overdue index. Data M2: AK on cancellation requests + composite FK.
    /// </summary>
    public partial class AddSubscriptionConstancias745B2 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddUniqueConstraint(
                name: "AK_SubscriptionCancellationRequests_Id_StoreId",
                table: "SubscriptionCancellationRequests",
                columns: new[] { "Id", "StoreId" });

            migrationBuilder.CreateTable(
                name: "SubscriptionConstancias",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreId = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreSubscriptionId = table.Column<Guid>(type: "uuid", nullable: false),
                    CancellationRequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    TramiteId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    RequestedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    DueByAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Channel = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DeliveryStatus = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ContentBody = table.Column<string>(type: "character varying(8000)", maxLength: 8000, nullable: false),
                    TemplateKey = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SubscriptionConstancias", x => x.Id);
                    table.CheckConstraint("CK_SubscriptionConstancias_Channel", "\"Channel\" IN ('Pendiente')");
                    table.CheckConstraint("CK_SubscriptionConstancias_DeliveryStatus", "\"DeliveryStatus\" IN ('Pending')");
                    table.CheckConstraint("CK_SubscriptionConstancias_Kind", "\"Kind\" IN ('Baja','Arrepentimiento')");
                    table.ForeignKey(
                        name: "FK_SubscriptionConstancias_StoreSubscriptions_StoreSubscriptio~",
                        columns: x => new { x.StoreSubscriptionId, x.StoreId },
                        principalTable: "StoreSubscriptions",
                        principalColumns: new[] { "Id", "StoreId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SubscriptionConstancias_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SubscriptionConstancias_SubscriptionCancellationRequests_Ca~",
                        columns: x => new { x.CancellationRequestId, x.StoreId },
                        principalTable: "SubscriptionCancellationRequests",
                        principalColumns: new[] { "Id", "StoreId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionConstancias_CancellationRequestId_StoreId",
                table: "SubscriptionConstancias",
                columns: new[] { "CancellationRequestId", "StoreId" });

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionConstancias_OverdueSweep",
                table: "SubscriptionConstancias",
                columns: new[] { "DeliveryStatus", "DueByAt", "Id" },
                filter: "\"DeliveryStatus\" = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionConstancias_StoreId",
                table: "SubscriptionConstancias",
                column: "StoreId");

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionConstancias_StoreSubscriptionId_StoreId",
                table: "SubscriptionConstancias",
                columns: new[] { "StoreSubscriptionId", "StoreId" });

            migrationBuilder.CreateIndex(
                name: "UQ_SubscriptionConstancias_CancellationRequestId",
                table: "SubscriptionConstancias",
                column: "CancellationRequestId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UQ_SubscriptionConstancias_TramiteId",
                table: "SubscriptionConstancias",
                column: "TramiteId",
                unique: true);

            migrationBuilder.Sql(
                """
                REVOKE ALL ON TABLE public."SubscriptionConstancias" FROM PUBLIC;

                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        GRANT SELECT, INSERT ON TABLE public."SubscriptionConstancias" TO arggon_app;
                        REVOKE UPDATE, DELETE ON TABLE public."SubscriptionConstancias" FROM arggon_app;
                        REVOKE TRUNCATE, REFERENCES, TRIGGER ON TABLE public."SubscriptionConstancias" FROM arggon_app;
                    END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.DropTable(
                name: "SubscriptionConstancias");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_SubscriptionCancellationRequests_Id_StoreId",
                table: "SubscriptionCancellationRequests");
        }
    }
}
