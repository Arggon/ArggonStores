using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArggonStores.Infrastructure.Migrations
{





    public partial class ValidateOperationalPurgeAuthorizationChecks1003bAuth : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET lock_timeout = '5s';", suppressTransaction: true);
            migrationBuilder.Sql(
                """ALTER TABLE public."OperationalPurgeAuthorizations" VALIDATE CONSTRAINT "CK_OperationalPurgeAuthorizations_ExpiresAt_Exact24h";""",
                suppressTransaction: true);
            migrationBuilder.Sql(
                """ALTER TABLE public."OperationalPurgeAuthorizations" VALIDATE CONSTRAINT "CK_OperationalPurgeAuthorizations_Reason_MaxLen";""",
                suppressTransaction: true);
            migrationBuilder.Sql("RESET lock_timeout;", suppressTransaction: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
