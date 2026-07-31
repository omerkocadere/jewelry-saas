using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AiStudioCreditRepricing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Pre-launch reprice (spec §13). The CreditPackageSeeder only inserts missing-by-name rows, so it
            // never updates the pre-existing dev packages — this data-only migration re-prices the three
            // canonical packages by name; any OTHER (SuperAdmin-added) package is untouched. Credits stored on
            // the package are DISPLAYED credits; the ×2 to billing units happens at lot minting. No live credit
            // lots exist in prod, so no billing-unit back-conversion is needed.
            migrationBuilder.Sql("UPDATE CreditPackages SET Credits = 50,  Price = 25.00  WHERE Name = N'Studio Starter';");
            migrationBuilder.Sql("UPDATE CreditPackages SET Credits = 200, Price = 80.00  WHERE Name = N'Studio Plus';");
            migrationBuilder.Sql("UPDATE CreditPackages SET Credits = 500, Price = 175.00 WHERE Name = N'Studio Pro';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE CreditPackages SET Credits = 100, Price = 25.00  WHERE Name = N'Studio Starter';");
            migrationBuilder.Sql("UPDATE CreditPackages SET Credits = 300, Price = 69.00  WHERE Name = N'Studio Plus';");
            migrationBuilder.Sql("UPDATE CreditPackages SET Credits = 800, Price = 159.00 WHERE Name = N'Studio Pro';");
        }
    }
}
