using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class RefactorPriceCalculation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ExchangeRates_CurrencyCode_QueryDate",
                table: "ExchangeRates");

            migrationBuilder.DropIndex(
                name: "IX_ExchangeRates_Provider_CurrencyCode_QueryDate",
                table: "ExchangeRates");

            migrationBuilder.CreateIndex(
                name: "IX_ExchangeRates_Provider_CurrencyCode_QueryDate",
                table: "ExchangeRates",
                columns: new[] { "Provider", "CurrencyCode", "QueryDate" })
                .Annotation("SqlServer:Include", new[] { "BuyingPrice" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ExchangeRates_Provider_CurrencyCode_QueryDate",
                table: "ExchangeRates");

            migrationBuilder.CreateIndex(
                name: "IX_ExchangeRates_CurrencyCode_QueryDate",
                table: "ExchangeRates",
                columns: new[] { "CurrencyCode", "QueryDate" });

            migrationBuilder.CreateIndex(
                name: "IX_ExchangeRates_Provider_CurrencyCode_QueryDate",
                table: "ExchangeRates",
                columns: new[] { "Provider", "CurrencyCode", "QueryDate" });
        }
    }
}
