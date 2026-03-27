using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class DropOrphanedQueryDateIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // IX_ExchangeRates_QueryDate was created for the old snapshot query pattern:
            //   WHERE QueryDate >= @cutoff  (no leading equality filter)
            // The snapshot query no longer uses a QueryDate range filter; the composite
            // IX_ExchangeRates_Provider_CurrencyCode_QueryDate index now covers all access
            // patterns. This single-column index incurred write overhead on every rate INSERT
            // with zero read benefit.
            migrationBuilder.DropIndex(name: "IX_ExchangeRates_QueryDate", table: "ExchangeRates");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder
                .CreateIndex(name: "IX_ExchangeRates_QueryDate", table: "ExchangeRates", column: "QueryDate")
                .Annotation("SqlServer:Include", new[] { "Provider", "CurrencyCode", "BuyingPrice", "SellingPrice" });
        }
    }
}
