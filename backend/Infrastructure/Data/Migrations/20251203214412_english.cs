using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class english : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ExchangeRates_CurrencyCode",
                table: "ExchangeRates");

            migrationBuilder.DropIndex(
                name: "IX_ExchangeRates_CurrencyCode_Provider_RateDate",
                table: "ExchangeRates");

            migrationBuilder.DropIndex(
                name: "IX_ExchangeRates_Provider",
                table: "ExchangeRates");

            migrationBuilder.DropIndex(
                name: "IX_ExchangeRates_QueryDate",
                table: "ExchangeRates");

            migrationBuilder.DropIndex(
                name: "IX_ExchangeRates_RateDate",
                table: "ExchangeRates");

            migrationBuilder.AlterColumn<string>(
                name: "Description",
                table: "Products",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(500)",
                oldMaxLength: 500);

            migrationBuilder.CreateIndex(
                name: "IX_ExchangeRates_CurrencyCode_QueryDate",
                table: "ExchangeRates",
                columns: new[] { "CurrencyCode", "QueryDate" });

            migrationBuilder.CreateIndex(
                name: "IX_ExchangeRates_Provider_CurrencyCode_QueryDate",
                table: "ExchangeRates",
                columns: new[] { "Provider", "CurrencyCode", "QueryDate" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ExchangeRates_CurrencyCode_QueryDate",
                table: "ExchangeRates");

            migrationBuilder.DropIndex(
                name: "IX_ExchangeRates_Provider_CurrencyCode_QueryDate",
                table: "ExchangeRates");

            migrationBuilder.AlterColumn<string>(
                name: "Description",
                table: "Products",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "nvarchar(500)",
                oldMaxLength: 500,
                oldNullable: true);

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
    }
}
