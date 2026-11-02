using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{
    /// <summary>
    /// #1003b-auth Security P2: VALIDATE the NOT VALID CHECKs from
    /// HardenOperationalPurgeAuthorizationMint1003bAuth. Outside a transaction (SHARE UPDATE
    /// EXCLUSIVE only). VALIDATE on an already-valid constraint is a no-op.
    /// </summary>
    public partial class ValidateOperationalPurgeAuthorizationChecks1003bAuth : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET lock_timeout = '5s';", suppressTransaction: true);
            migrationBuilder.Sql(
                """ALTER TABLE public."OperationalPurgeAuthorizations" VALIDATE CONSTRAINT "CK_OperationalPurgeAuthorizations_ExpiresAt_Within24h";""",
                suppressTransaction: true);
            migrationBuilder.Sql(
                """ALTER TABLE public."OperationalPurgeAuthorizations" VALIDATE CONSTRAINT "CK_OperationalPurgeAuthorizations_Reason_MaxLen";""",
                suppressTransaction: true);
            migrationBuilder.Sql("RESET lock_timeout;", suppressTransaction: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing to undo: validation does not change the schema.
        }
    }
}
