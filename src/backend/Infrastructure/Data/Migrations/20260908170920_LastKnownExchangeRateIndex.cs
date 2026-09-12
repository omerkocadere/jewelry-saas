using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class LastKnownExchangeRateIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_ExchangeRates_CurrencyCode_QueryDate",
                table: "ExchangeRates",
                columns: new[] { "CurrencyCode", "QueryDate" })
                .Annotation("SqlServer:Include", new[] { "BuyingPrice" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ExchangeRates_CurrencyCode_QueryDate",
                table: "ExchangeRates");
        }
    }
}
