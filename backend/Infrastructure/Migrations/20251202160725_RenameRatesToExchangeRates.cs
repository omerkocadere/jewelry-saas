using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RenameRatesToExchangeRates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Rates");

            migrationBuilder.CreateTable(
                name: "ExchangeRates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Provider = table.Column<int>(type: "int", nullable: false),
                    CurrencyCode = table.Column<int>(type: "int", nullable: false),
                    BuyingPrice = table.Column<decimal>(type: "decimal(18,6)", precision: 18, scale: 6, nullable: false),
                    SellingPrice = table.Column<decimal>(type: "decimal(18,6)", precision: 18, scale: 6, nullable: false),
                    RateDate = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    QueryDate = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExchangeRates", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ExchangeRates_CurrencyCode",
                table: "ExchangeRates",
                column: "CurrencyCode");

            migrationBuilder.CreateIndex(
                name: "IX_ExchangeRates_CurrencyCode_Provider_RateDate",
                table: "ExchangeRates",
                columns: new[] { "CurrencyCode", "Provider", "RateDate" });

            migrationBuilder.CreateIndex(
                name: "IX_ExchangeRates_Provider",
                table: "ExchangeRates",
                column: "Provider");

            migrationBuilder.CreateIndex(
                name: "IX_ExchangeRates_QueryDate",
                table: "ExchangeRates",
                column: "QueryDate");

            migrationBuilder.CreateIndex(
                name: "IX_ExchangeRates_RateDate",
                table: "ExchangeRates",
                column: "RateDate");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ExchangeRates");

            migrationBuilder.CreateTable(
                name: "Rates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BuyingPrice = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    CurrencyCode = table.Column<string>(type: "nchar(3)", fixedLength: true, maxLength: 3, nullable: false),
                    CurrencyName = table.Column<string>(type: "varchar(50)", unicode: false, maxLength: 50, nullable: false),
                    QueryDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RateDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                    SellingPrice = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Rates", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Rates_CurrencyCode",
                table: "Rates",
                column: "CurrencyCode");

            migrationBuilder.CreateIndex(
                name: "IX_Rates_QueryDate",
                table: "Rates",
                column: "QueryDate");

            migrationBuilder.CreateIndex(
                name: "IX_Rates_RateDate",
                table: "Rates",
                column: "RateDate");
        }
    }
}
