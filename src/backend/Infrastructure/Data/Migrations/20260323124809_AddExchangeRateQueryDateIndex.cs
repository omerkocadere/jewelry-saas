using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddExchangeRateQueryDateIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_ExchangeRates_QueryDate",
                table: "ExchangeRates",
                column: "QueryDate")
                .Annotation("SqlServer:Include", new[] { "Provider", "CurrencyCode", "BuyingPrice", "SellingPrice" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ExchangeRates_QueryDate",
                table: "ExchangeRates");
        }
    }
}
