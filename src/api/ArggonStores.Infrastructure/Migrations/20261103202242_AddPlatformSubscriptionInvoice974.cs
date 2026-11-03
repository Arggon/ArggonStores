using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #974 schema: PlatformFiscalIssuers + PlatformSubscriptionInvoices + PlatformSubscriptionCreditNotes
    /// (design-974 §8–§9 / §9.5–§9.6). Expand-only; reversible Down; lock_timeout 5s.
    /// Grants: issuer SELECT-only; invoices/NCs SELECT/INSERT/UPDATE, no DELETE.
    /// </summary>
    public partial class AddPlatformSubscriptionInvoice974 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.CreateTable(
                name: "PlatformFiscalIssuers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Cuit = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: false),
                    LegalName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    IvaCondition = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DefaultInvoiceLetter = table.Column<string>(type: "character varying(1)", maxLength: 1, nullable: false),
                    DefaultCbteTipo = table.Column<int>(type: "integer", nullable: false),
                    DefaultCreditNoteCbteTipo = table.Column<int>(type: "integer", nullable: false),
                    ManualPointOfSale = table.Column<int>(type: "integer", nullable: false),
                    AutomatedRecePointOfSale = table.Column<int>(type: "integer", nullable: false),
                    Environment = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    IssuingMode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    KeyVaultCertName = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    KeyVaultCertVersion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformFiscalIssuers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PlatformSubscriptionInvoices",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreId = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreSubscriptionId = table.Column<Guid>(type: "uuid", nullable: false),
                    SubscriptionChargeId = table.Column<Guid>(type: "uuid", nullable: false),
                    SubscriptionInvoiceHookId = table.Column<Guid>(type: "uuid", nullable: false),
                    AuthorizedPaymentId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    IssuerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Environment = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ReceiverDocTipo = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    ReceiverDocNro = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ReceiverName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    ReceiverIvaCondition = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CbteTipo = table.Column<int>(type: "integer", nullable: true),
                    PtoVta = table.Column<int>(type: "integer", nullable: true),
                    CbteNro = table.Column<long>(type: "bigint", nullable: true),
                    CbteFch = table.Column<DateOnly>(type: "date", nullable: true),
                    AmountArs = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Cae = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    CaeFchVto = table.Column<DateOnly>(type: "date", nullable: true),
                    QrJson = table.Column<string>(type: "text", nullable: true),
                    QrUrl = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    PdfBlobUri = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    ArcaResultCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Observations = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    IssuingMode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LegalHold = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    FiscalYearEnd = table.Column<DateOnly>(type: "date", nullable: false),
                    RetainUntil = table.Column<DateOnly>(type: "date", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformSubscriptionInvoices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PlatformSubscriptionInvoices_PlatformFiscalIssuers_IssuerId",
                        column: x => x.IssuerId,
                        principalTable: "PlatformFiscalIssuers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PlatformSubscriptionInvoices_StoreSubscriptions_StoreSubscr~",
                        column: x => x.StoreSubscriptionId,
                        principalTable: "StoreSubscriptions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PlatformSubscriptionInvoices_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PlatformSubscriptionInvoices_SubscriptionCharges_Subscripti~",
                        column: x => x.SubscriptionChargeId,
                        principalTable: "SubscriptionCharges",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PlatformSubscriptionInvoices_SubscriptionInvoiceHooks_Subsc~",
                        column: x => x.SubscriptionInvoiceHookId,
                        principalTable: "SubscriptionInvoiceHooks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PlatformSubscriptionCreditNotes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreId = table.Column<Guid>(type: "uuid", nullable: false),
                    OriginalInvoiceId = table.Column<Guid>(type: "uuid", nullable: false),
                    IssuerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Environment = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Reason = table.Column<int>(type: "integer", nullable: false),
                    ExternalRefundId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    CbteTipo = table.Column<int>(type: "integer", nullable: true),
                    PtoVta = table.Column<int>(type: "integer", nullable: true),
                    CbteNro = table.Column<long>(type: "bigint", nullable: true),
                    CbteFch = table.Column<DateOnly>(type: "date", nullable: true),
                    AmountArs = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Cae = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    CaeFchVto = table.Column<DateOnly>(type: "date", nullable: true),
                    QrJson = table.Column<string>(type: "text", nullable: true),
                    QrUrl = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                    PdfBlobUri = table.Column<string>(type: "character varying(1024)", maxLength: 1024, nullable: true),
                    ArcaResultCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Observations = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    IssuingMode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LegalHold = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    FiscalYearEnd = table.Column<DateOnly>(type: "date", nullable: false),
                    RetainUntil = table.Column<DateOnly>(type: "date", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformSubscriptionCreditNotes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PlatformSubscriptionCreditNotes_PlatformFiscalIssuers_Issue~",
                        column: x => x.IssuerId,
                        principalTable: "PlatformFiscalIssuers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PlatformSubscriptionCreditNotes_PlatformSubscriptionInvoice~",
                        column: x => x.OriginalInvoiceId,
                        principalTable: "PlatformSubscriptionInvoices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PlatformSubscriptionCreditNotes_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "UQ_PlatformFiscalIssuers_ActivePerEnvironment",
                table: "PlatformFiscalIssuers",
                column: "Environment",
                unique: true,
                filter: "\"IsActive\" = TRUE");

            migrationBuilder.CreateIndex(
                name: "UQ_PlatformFiscalIssuers_Code",
                table: "PlatformFiscalIssuers",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PlatformSubscriptionCreditNotes_LegalHold",
                table: "PlatformSubscriptionCreditNotes",
                column: "LegalHold");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformSubscriptionCreditNotes_OriginalInvoiceId",
                table: "PlatformSubscriptionCreditNotes",
                column: "OriginalInvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformSubscriptionCreditNotes_StoreId",
                table: "PlatformSubscriptionCreditNotes",
                column: "StoreId");

            migrationBuilder.CreateIndex(
                name: "UQ_PlatformSubscriptionCreditNotes_ArcaNumber",
                table: "PlatformSubscriptionCreditNotes",
                columns: new[] { "IssuerId", "Environment", "PtoVta", "CbteTipo", "CbteNro" },
                unique: true,
                filter: "\"CbteNro\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UQ_PlatformSubscriptionCreditNotes_ExternalRefundId",
                table: "PlatformSubscriptionCreditNotes",
                column: "ExternalRefundId",
                unique: true,
                filter: "\"ExternalRefundId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformSubscriptionInvoices_LegalHold",
                table: "PlatformSubscriptionInvoices",
                column: "LegalHold");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformSubscriptionInvoices_StoreId",
                table: "PlatformSubscriptionInvoices",
                column: "StoreId");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformSubscriptionInvoices_StoreSubscriptionId",
                table: "PlatformSubscriptionInvoices",
                column: "StoreSubscriptionId");

            migrationBuilder.CreateIndex(
                name: "UQ_PlatformSubscriptionInvoices_ArcaNumber",
                table: "PlatformSubscriptionInvoices",
                columns: new[] { "IssuerId", "Environment", "PtoVta", "CbteTipo", "CbteNro" },
                unique: true,
                filter: "\"CbteNro\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UQ_PlatformSubscriptionInvoices_AuthorizedPaymentId",
                table: "PlatformSubscriptionInvoices",
                column: "AuthorizedPaymentId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UQ_PlatformSubscriptionInvoices_SubscriptionChargeId",
                table: "PlatformSubscriptionInvoices",
                column: "SubscriptionChargeId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UQ_PlatformSubscriptionInvoices_SubscriptionInvoiceHookId",
                table: "PlatformSubscriptionInvoices",
                column: "SubscriptionInvoiceHookId",
                unique: true);

            // design-974 §9.6: issuer SELECT-only; invoice/NC no DELETE (soft/archive only).
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        REVOKE INSERT, UPDATE, DELETE ON TABLE public."PlatformFiscalIssuers" FROM arggon_app;
                        GRANT SELECT ON TABLE public."PlatformFiscalIssuers" TO arggon_app;

                        GRANT SELECT, INSERT, UPDATE ON TABLE public."PlatformSubscriptionInvoices" TO arggon_app;
                        REVOKE DELETE ON TABLE public."PlatformSubscriptionInvoices" FROM arggon_app;

                        GRANT SELECT, INSERT, UPDATE ON TABLE public."PlatformSubscriptionCreditNotes" TO arggon_app;
                        REVOKE DELETE ON TABLE public."PlatformSubscriptionCreditNotes" FROM arggon_app;

                        REVOKE TRUNCATE, REFERENCES, TRIGGER ON TABLE
                            public."PlatformFiscalIssuers",
                            public."PlatformSubscriptionInvoices",
                            public."PlatformSubscriptionCreditNotes"
                        FROM arggon_app;
                    END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.DropTable(
                name: "PlatformSubscriptionCreditNotes");

            migrationBuilder.DropTable(
                name: "PlatformSubscriptionInvoices");

            migrationBuilder.DropTable(
                name: "PlatformFiscalIssuers");
        }
    }
}
