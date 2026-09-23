using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Leaves <c>ExchangeRates</c> one index, covering both of its reads, and drops the two that only
    /// ever gave the optimizer a wrong plan to choose.
    /// </summary>
    /// <remarks>
    /// The snapshot index is widened first, with <c>DROP_EXISTING</c> so the old one serves reads until
    /// the new one is built; only then are the others dropped. Down reverses that order.
    /// </remarks>
    public partial class SlimExchangeRateIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                CREATE NONCLUSTERED INDEX [IX_ExchangeRates_Provider_CurrencyCode_QueryDate]
                    ON [ExchangeRates] ([Provider], [CurrencyCode], [QueryDate])
                    INCLUDE ([BuyingPrice], [SellingPrice], [RateDate], [SourceSymbol])
                    WITH (DROP_EXISTING = ON);
                """
            );

            migrationBuilder.DropIndex(name: "IX_ExchangeRates_CurrencyCode_QueryDate", table: "ExchangeRates");

            migrationBuilder.DropIndex(name: "IX_ExchangeRates_QueryDate", table: "ExchangeRates");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder
                .CreateIndex(
                    name: "IX_ExchangeRates_QueryDate",
                    table: "ExchangeRates",
                    column: "QueryDate"
                )
                .Annotation("SqlServer:Include", new[] { "Provider", "CurrencyCode", "BuyingPrice", "SellingPrice" });

            migrationBuilder
                .CreateIndex(
                    name: "IX_ExchangeRates_CurrencyCode_QueryDate",
                    table: "ExchangeRates",
                    columns: new[] { "CurrencyCode", "QueryDate" }
                )
                .Annotation("SqlServer:Include", new[] { "BuyingPrice" });

            migrationBuilder.Sql(
                """
                CREATE NONCLUSTERED INDEX [IX_ExchangeRates_Provider_CurrencyCode_QueryDate]
                    ON [ExchangeRates] ([Provider], [CurrencyCode], [QueryDate])
                    INCLUDE ([BuyingPrice], [SellingPrice])
                    WITH (DROP_EXISTING = ON);
                """
            );
        }
    }
}
