using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #973 Slice 1: subscription billing domain tables, B0–B4 seed, AccessMode CHECKs,
    /// append-only StoreSubscriptionEvents trigger, and arggon_app grants (plans SELECT-only).
    /// Add-only snapshot columns (nullable, no backfill). Reversible Down. lock_timeout 5s.
    /// Status int map: Trial=0, Active=1, AwaitingPaymentMethod=2, PastDue=3, ReadOnly=4,
    /// Suspended=5, Cancelled=6. AccessMode: EndOfTrialGrace=0, BillingOnly=1.
    /// </summary>
    public partial class AddSubscriptionBillingSlice1 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.CreateTable(
                name: "SubscriptionPlans",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    DisplayName = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Cadence = table.Column<int>(type: "integer", nullable: false),
                    AmountArs = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    LimitsJson = table.Column<string>(type: "jsonb", nullable: true),
                    VolumeMinArs = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    VolumeMaxArs = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    MpPreapprovalPlanId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    IsPublished = table.Column<bool>(type: "boolean", nullable: false),
                    IsSelfServe = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SubscriptionPlans", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "StoreSubscriptions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreId = table.Column<Guid>(type: "uuid", nullable: false),
                    PlanId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    AccessMode = table.Column<int>(type: "integer", nullable: true),
                    TrialStartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    TrialEndsAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CurrentPeriodStart = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CurrentPeriodEnd = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    MpPreapprovalId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    MpPayerId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    MpCardIdLast4 = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: true),
                    ExternalReference = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    GraceStartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ReadOnlySince = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SuspendedSince = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CancelledAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CancelReason = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    VolumeSnapshotArs = table.Column<decimal>(type: "numeric(18,2)", nullable: true),
                    VolumePeriodStart = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    VolumePeriodEnd = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SuggestedPlanId = table.Column<Guid>(type: "uuid", nullable: true),
                    PendingPlanId = table.Column<Guid>(type: "uuid", nullable: true),
                    BandNoticeSentAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    BandChangeEffectiveAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StoreSubscriptions", x => x.Id);
                    table.CheckConstraint("CK_StoreSubscriptions_AccessMode", "(\"Status\" <> 2 AND \"AccessMode\" IS NULL) OR (\"Status\" = 2 AND \"AccessMode\" IN (0, 1))");
                    table.CheckConstraint("CK_StoreSubscriptions_Status", "\"Status\" IN (0, 1, 2, 3, 4, 5, 6)");
                    table.ForeignKey(
                        name: "FK_StoreSubscriptions_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StoreSubscriptions_SubscriptionPlans_PendingPlanId",
                        column: x => x.PendingPlanId,
                        principalTable: "SubscriptionPlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StoreSubscriptions_SubscriptionPlans_PlanId",
                        column: x => x.PlanId,
                        principalTable: "SubscriptionPlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StoreSubscriptions_SubscriptionPlans_SuggestedPlanId",
                        column: x => x.SuggestedPlanId,
                        principalTable: "SubscriptionPlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "StoreSubscriptionEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreId = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreSubscriptionId = table.Column<Guid>(type: "uuid", nullable: false),
                    FromStatus = table.Column<int>(type: "integer", nullable: true),
                    ToStatus = table.Column<int>(type: "integer", nullable: false),
                    Reason = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ProviderReference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PayloadDigest = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StoreSubscriptionEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StoreSubscriptionEvents_StoreSubscriptions_StoreSubscriptio~",
                        column: x => x.StoreSubscriptionId,
                        principalTable: "StoreSubscriptions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StoreSubscriptionEvents_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SubscriptionCharges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreId = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreSubscriptionId = table.Column<Guid>(type: "uuid", nullable: false),
                    PlanId = table.Column<Guid>(type: "uuid", nullable: false),
                    AmountArs = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    ProviderPaymentId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SubscriptionCharges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SubscriptionCharges_StoreSubscriptions_StoreSubscriptionId",
                        column: x => x.StoreSubscriptionId,
                        principalTable: "StoreSubscriptions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SubscriptionCharges_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SubscriptionCharges_SubscriptionPlans_PlanId",
                        column: x => x.PlanId,
                        principalTable: "SubscriptionPlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SubscriptionInvoiceHooks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreId = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreSubscriptionId = table.Column<Guid>(type: "uuid", nullable: false),
                    AuthorizedPaymentId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    AmountArs = table.Column<decimal>(type: "numeric(18,2)", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    FiscalDocumentId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastErrorCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SubscriptionInvoiceHooks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SubscriptionInvoiceHooks_StoreSubscriptions_StoreSubscripti~",
                        column: x => x.StoreSubscriptionId,
                        principalTable: "StoreSubscriptions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SubscriptionInvoiceHooks_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StoreSubscriptionEvents_StoreId",
                table: "StoreSubscriptionEvents",
                column: "StoreId");

            migrationBuilder.CreateIndex(
                name: "IX_StoreSubscriptionEvents_StoreSubscriptionId_CreatedAt",
                table: "StoreSubscriptionEvents",
                columns: new[] { "StoreSubscriptionId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_StoreSubscriptions_MpPreapprovalId",
                table: "StoreSubscriptions",
                column: "MpPreapprovalId",
                unique: true,
                filter: "\"MpPreapprovalId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_StoreSubscriptions_PendingPlanId",
                table: "StoreSubscriptions",
                column: "PendingPlanId");

            migrationBuilder.CreateIndex(
                name: "IX_StoreSubscriptions_PlanId",
                table: "StoreSubscriptions",
                column: "PlanId");

            migrationBuilder.CreateIndex(
                name: "IX_StoreSubscriptions_SuggestedPlanId",
                table: "StoreSubscriptions",
                column: "SuggestedPlanId");

            migrationBuilder.CreateIndex(
                name: "UQ_StoreSubscriptions_ExternalReference",
                table: "StoreSubscriptions",
                column: "ExternalReference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UQ_StoreSubscriptions_StoreId",
                table: "StoreSubscriptions",
                column: "StoreId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionCharges_PlanId",
                table: "SubscriptionCharges",
                column: "PlanId");

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionCharges_StoreId",
                table: "SubscriptionCharges",
                column: "StoreId");

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionCharges_StoreSubscriptionId",
                table: "SubscriptionCharges",
                column: "StoreSubscriptionId");

            migrationBuilder.CreateIndex(
                name: "UQ_SubscriptionCharges_ProviderPaymentId",
                table: "SubscriptionCharges",
                column: "ProviderPaymentId",
                unique: true,
                filter: "\"ProviderPaymentId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionInvoiceHooks_Pending",
                table: "SubscriptionInvoiceHooks",
                column: "UpdatedAt",
                filter: "\"Status\" = 0");

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionInvoiceHooks_StoreId",
                table: "SubscriptionInvoiceHooks",
                column: "StoreId");

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionInvoiceHooks_StoreSubscriptionId",
                table: "SubscriptionInvoiceHooks",
                column: "StoreSubscriptionId");

            migrationBuilder.CreateIndex(
                name: "UQ_SubscriptionInvoiceHooks_AuthorizedPaymentId",
                table: "SubscriptionInvoiceHooks",
                column: "AuthorizedPaymentId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UQ_SubscriptionPlans_Code",
                table: "SubscriptionPlans",
                column: "Code",
                unique: true);

            // Idempotent B0–B4 seed (Data P3-B): ON CONFLICT (Code) updates amounts/edges/flags only.
            migrationBuilder.Sql(
                """
                INSERT INTO "SubscriptionPlans" (
                    "Id", "Code", "DisplayName", "Cadence", "AmountArs", "Currency",
                    "LimitsJson", "VolumeMinArs", "VolumeMaxArs", "MpPreapprovalPlanId",
                    "IsPublished", "IsSelfServe", "CreatedAt", "UpdatedAt")
                VALUES
                    ('a9730000-0000-4000-8000-0000000000b0', 'B0', 'Emprendedor', 0, 19999.00, 'ARS', NULL, 0, 1500001, NULL, TRUE, TRUE, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00'),
                    ('a9730000-0000-4000-8000-0000000000b1', 'B1', 'Comercio', 0, 44999.00, 'ARS', NULL, 1500001, 5000001, NULL, TRUE, TRUE, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00'),
                    ('a9730000-0000-4000-8000-0000000000b2', 'B2', 'Pro', 0, 99999.00, 'ARS', NULL, 5000001, 15000001, NULL, TRUE, TRUE, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00'),
                    ('a9730000-0000-4000-8000-0000000000b3', 'B3', 'Empresa', 0, 199999.00, 'ARS', NULL, 15000001, 40000001, NULL, TRUE, TRUE, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00'),
                    ('a9730000-0000-4000-8000-0000000000b4', 'B4', 'Empresa+', 0, 349999.00, 'ARS', NULL, 40000001, NULL, NULL, TRUE, FALSE, TIMESTAMPTZ '2026-01-01 00:00:00+00', TIMESTAMPTZ '2026-01-01 00:00:00+00')
                ON CONFLICT ("Code") DO UPDATE SET
                    "DisplayName" = EXCLUDED."DisplayName",
                    "AmountArs" = EXCLUDED."AmountArs",
                    "VolumeMinArs" = EXCLUDED."VolumeMinArs",
                    "VolumeMaxArs" = EXCLUDED."VolumeMaxArs",
                    "IsSelfServe" = EXCLUDED."IsSelfServe",
                    "IsPublished" = EXCLUDED."IsPublished",
                    "UpdatedAt" = EXCLUDED."UpdatedAt";
                """);

            // Append-only #783 pattern for StoreSubscriptionEvents.
            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public."StoreSubscriptionEvents_guard"() RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = public, pg_temp
                AS $$
                BEGIN
                    IF TG_OP = 'INSERT' THEN
                        IF NOT EXISTS (
                            SELECT 1 FROM public."StoreSubscriptions" s
                            WHERE s."Id" = NEW."StoreSubscriptionId" AND s."StoreId" = NEW."StoreId") THEN
                            RAISE EXCEPTION 'StoreSubscriptionEvents: StoreId % does not match subscription %',
                                NEW."StoreId", NEW."StoreSubscriptionId"
                                USING ERRCODE = '23514';
                        END IF;
                        RETURN NEW;
                    END IF;
                    RAISE EXCEPTION 'StoreSubscriptionEvents is append-only: % is not allowed', TG_OP
                        USING ERRCODE = '42501';
                END $$;
                """);
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS "trg_StoreSubscriptionEvents_append_only" ON "StoreSubscriptionEvents";
                CREATE TRIGGER "trg_StoreSubscriptionEvents_append_only"
                BEFORE INSERT OR UPDATE OR DELETE ON "StoreSubscriptionEvents"
                FOR EACH ROW EXECUTE FUNCTION public."StoreSubscriptionEvents_guard"();
                """);

            // arggon_app grants (ADR-0008): default privileges = SELECT,INSERT; tighten per table.
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        REVOKE INSERT, UPDATE, DELETE ON TABLE public."SubscriptionPlans" FROM arggon_app;
                        GRANT SELECT ON TABLE public."SubscriptionPlans" TO arggon_app;

                        GRANT SELECT, INSERT, UPDATE ON TABLE public."StoreSubscriptions" TO arggon_app;
                        REVOKE DELETE ON TABLE public."StoreSubscriptions" FROM arggon_app;

                        GRANT SELECT, INSERT ON TABLE public."StoreSubscriptionEvents" TO arggon_app;
                        REVOKE UPDATE, DELETE ON TABLE public."StoreSubscriptionEvents" FROM arggon_app;

                        GRANT SELECT, INSERT, UPDATE ON TABLE public."SubscriptionInvoiceHooks" TO arggon_app;
                        REVOKE DELETE ON TABLE public."SubscriptionInvoiceHooks" FROM arggon_app;

                        GRANT SELECT, INSERT, UPDATE ON TABLE public."SubscriptionCharges" TO arggon_app;
                        REVOKE DELETE ON TABLE public."SubscriptionCharges" FROM arggon_app;

                        REVOKE TRUNCATE, REFERENCES, TRIGGER ON TABLE
                            public."SubscriptionPlans",
                            public."StoreSubscriptions",
                            public."StoreSubscriptionEvents",
                            public."SubscriptionInvoiceHooks",
                            public."SubscriptionCharges"
                        FROM arggon_app;
                    END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""DROP TRIGGER IF EXISTS "trg_StoreSubscriptionEvents_append_only" ON "StoreSubscriptionEvents";""");
            migrationBuilder.Sql("""DROP FUNCTION IF EXISTS public."StoreSubscriptionEvents_guard"();""");

            migrationBuilder.DropTable(
                name: "StoreSubscriptionEvents");

            migrationBuilder.DropTable(
                name: "SubscriptionCharges");

            migrationBuilder.DropTable(
                name: "SubscriptionInvoiceHooks");

            migrationBuilder.DropTable(
                name: "StoreSubscriptions");

            migrationBuilder.DropTable(
                name: "SubscriptionPlans");
        }
    }
}
