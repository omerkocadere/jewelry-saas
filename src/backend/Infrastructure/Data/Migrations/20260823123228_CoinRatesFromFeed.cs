using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Minted coins start being priced from the provider's quote instead of from their weight.
    /// </summary>
    /// <remarks>
    /// <para><b>TenantCoinPremiums is dropped, not renamed, and its rows are deliberately not
    /// carried over.</b> Those percentages meant "over the melt value of the gold in the coin"; the
    /// new column means "outside the market's quote for the coin". They are different quantities
    /// against different bases, so a copied row would hand a shop a margin it never chose — and some
    /// of the old values were negative, which the new model does not allow. Zero is the correct
    /// starting point: the shop then prices at exactly what the market quotes, and sets its own
    /// margin on the settings screen.</para>
    ///
    /// <para>ExchangeRates.CurrencyCode widens to 20 characters because the coin symbols are longer
    /// than any currency pair — BESIBIRLIK_YENI is fifteen. At 10 the insert fails rather than
    /// truncates, so the coin would simply never receive a price.</para>
    /// </remarks>
    public partial class CoinRatesFromFeed : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TenantCoinPremiums");

            migrationBuilder.AddColumn<string>(
                name: "RateSymbol",
                table: "GoldCoins",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "CurrencyCode",
                table: "ExchangeRates",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(10)",
                oldMaxLength: 10);

            migrationBuilder.CreateTable(
                name: "TenantCoinMargins",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    GoldCoinId = table.Column<int>(type: "int", nullable: false),
                    BuyMarginPercent = table.Column<decimal>(type: "decimal(6,2)", precision: 6, scale: 2, nullable: false),
                    SellMarginPercent = table.Column<decimal>(type: "decimal(6,2)", precision: 6, scale: 2, nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantCoinMargins", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TenantCoinMargins_GoldCoins_GoldCoinId",
                        column: x => x.GoldCoinId,
                        principalTable: "GoldCoins",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TenantCoinMargins_GoldCoinId",
                table: "TenantCoinMargins",
                column: "GoldCoinId");

            migrationBuilder.CreateIndex(
                name: "IX_TenantCoinMargins_TenantId_GoldCoinId",
                table: "TenantCoinMargins",
                columns: new[] { "TenantId", "GoldCoinId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TenantCoinMargins");

            migrationBuilder.DropColumn(
                name: "RateSymbol",
                table: "GoldCoins");

            migrationBuilder.AlterColumn<string>(
                name: "CurrencyCode",
                table: "ExchangeRates",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(20)",
                oldMaxLength: 20);

            migrationBuilder.CreateTable(
                name: "TenantCoinPremiums",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    GoldCoinId = table.Column<int>(type: "int", nullable: false),
                    BuyPremiumPercent = table.Column<decimal>(type: "decimal(6,2)", precision: 6, scale: 2, nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true),
                    SellPremiumPercent = table.Column<decimal>(type: "decimal(6,2)", precision: 6, scale: 2, nullable: false),
                    TenantId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantCoinPremiums", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TenantCoinPremiums_GoldCoins_GoldCoinId",
                        column: x => x.GoldCoinId,
                        principalTable: "GoldCoins",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TenantCoinPremiums_GoldCoinId",
                table: "TenantCoinPremiums",
                column: "GoldCoinId");

            migrationBuilder.CreateIndex(
                name: "IX_TenantCoinPremiums_TenantId_GoldCoinId",
                table: "TenantCoinPremiums",
                columns: new[] { "TenantId", "GoldCoinId" },
                unique: true);
        }
    }
}
