using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #1004: append-only MerchantAgreementAcceptances (Terms + DPA click-wrap).
    /// arggon_app gets SELECT + INSERT only (ADR-0008 / billing slice-1 pattern).
    /// lock_timeout 5s. Reversible Down.
    /// DocumentType: Terms=1, Dpa=2.
    /// </summary>
    public partial class AddMerchantAgreementAcceptance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.CreateTable(
                name: "MerchantAgreementAcceptances",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    DocumentType = table.Column<short>(type: "smallint", nullable: false),
                    DocumentVersion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AcceptedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    IpAddress = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    UserAgent = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MerchantAgreementAcceptances", x => x.Id);
                    table.CheckConstraint("CK_MerchantAgreementAcceptances_DocumentType", "\"DocumentType\" IN (1, 2)");
                    table.ForeignKey(
                        name: "FK_MerchantAgreementAcceptances_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MerchantAgreementAcceptances_StoreId_DocumentType",
                table: "MerchantAgreementAcceptances",
                columns: new[] { "StoreId", "DocumentType" });

            migrationBuilder.CreateIndex(
                name: "IX_MerchantAgreementAcceptances_StoreId_DocumentType_AcceptedAtUtc",
                table: "MerchantAgreementAcceptances",
                columns: new[] { "StoreId", "DocumentType", "AcceptedAtUtc" });

            // Append-only #783 / #973 pattern.
            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION public."MerchantAgreementAcceptances_guard"() RETURNS trigger
                LANGUAGE plpgsql
                SET search_path = public, pg_temp
                AS $$
                BEGIN
                    IF TG_OP = 'INSERT' THEN
                        IF NOT EXISTS (
                            SELECT 1 FROM public."Stores" s WHERE s."Id" = NEW."StoreId") THEN
                            RAISE EXCEPTION 'MerchantAgreementAcceptances: StoreId % does not exist',
                                NEW."StoreId"
                                USING ERRCODE = '23503';
                        END IF;
                        RETURN NEW;
                    END IF;
                    RAISE EXCEPTION 'MerchantAgreementAcceptances is append-only: % is not allowed', TG_OP
                        USING ERRCODE = '42501';
                END $$;
                """);
            migrationBuilder.Sql(
                """
                DROP TRIGGER IF EXISTS "trg_MerchantAgreementAcceptances_append_only" ON "MerchantAgreementAcceptances";
                CREATE TRIGGER "trg_MerchantAgreementAcceptances_append_only"
                BEFORE INSERT OR UPDATE OR DELETE ON "MerchantAgreementAcceptances"
                FOR EACH ROW EXECUTE FUNCTION public."MerchantAgreementAcceptances_guard"();
                """);

            // arggon_app: SELECT + INSERT only (default privileges already SELECT,INSERT; tighten UPDATE/DELETE).
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'arggon_app') THEN
                        GRANT SELECT, INSERT ON TABLE public."MerchantAgreementAcceptances" TO arggon_app;
                        REVOKE UPDATE, DELETE ON TABLE public."MerchantAgreementAcceptances" FROM arggon_app;
                        REVOKE TRUNCATE, REFERENCES, TRIGGER ON TABLE public."MerchantAgreementAcceptances" FROM arggon_app;
                    END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""DROP TRIGGER IF EXISTS "trg_MerchantAgreementAcceptances_append_only" ON "MerchantAgreementAcceptances";""");
            migrationBuilder.Sql("""DROP FUNCTION IF EXISTS public."MerchantAgreementAcceptances_guard"();""");

            migrationBuilder.DropTable(
                name: "MerchantAgreementAcceptances");
        }
    }
}
