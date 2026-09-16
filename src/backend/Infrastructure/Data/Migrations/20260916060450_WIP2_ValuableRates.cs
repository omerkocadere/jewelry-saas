using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Moves sarrafiye and scrap onto has multipliers: a coin's has is a stored figure and a tenant's
    /// three multipliers a table, while the percentage margin over a provider's coin quote goes.
    /// </summary>
    /// <remarks>
    /// <para><b><c>GoldCoins.PureGoldGrams</c> is backfilled with the assay, then corrected by the
    /// seeder.</b> The column is the market's figure for the piece — 1,605 for a çeyrek, not the
    /// 1.606664 g its metal assays to — and <c>GoldCoinSeeder</c> writes exactly that on the next
    /// startup, because <c>MatchesSpec</c> now compares it. The backfill covers the two gaps a seeder
    /// cannot: the window between this migration and the sync, and any row whose code the catalog no
    /// longer lists, which the seeder deliberately leaves alone. Zero there would book a whole drawer of
    /// coins as no gold at all.</para>
    ///
    /// <para><b><c>TenantScrapRates.PureFineness</c> is backfilled with <c>BuyFineness</c>.</b> Not with
    /// the hallmark: a shop already buying 22K at 890 has been counting it at 890 too, because that is
    /// the only figure it had. Seeding the hallmark instead would hand every existing shop a margin on
    /// stock it already owns, which is a profit report nobody earned. The owner raises it on the
    /// settings screen when they mean to.</para>
    ///
    /// <para><b><c>TenantCoinMargins</c> is dropped outright.</b> A percentage over a provider's quote
    /// cannot be converted into a has multiplier — the two describe the trade in different units, and
    /// the quote it was a percentage <i>of</i> is no longer read by anything. A shop that had set
    /// margins starts at the catalog figures, which is what it would have had anyway.</para>
    ///
    /// <para><c>Down</c> restores the shapes but not the numbers: the margins are gone and the coin
    /// quote symbols come back null.</para>
    /// </remarks>
    public partial class WIP2_ValuableRates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TenantCoinMargins");

            migrationBuilder.DropColumn(
                name: "RateSymbol",
                table: "GoldCoins");

            migrationBuilder.AddColumn<decimal>(
                name: "PureFineness",
                table: "TenantScrapRates",
                type: "decimal(6,4)",
                precision: 6,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.Sql("UPDATE [TenantScrapRates] SET [PureFineness] = [BuyFineness];");

            migrationBuilder.AddColumn<decimal>(
                name: "PureGoldGrams",
                table: "GoldCoins",
                type: "decimal(9,3)",
                precision: 9,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.Sql("UPDATE [GoldCoins] SET [PureGoldGrams] = [GramWeight] * [Fineness];");

            migrationBuilder.CreateTable(
                name: "TenantCoinRates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    GoldCoinId = table.Column<int>(type: "int", nullable: false),
                    PureGoldGrams = table.Column<decimal>(type: "decimal(9,3)", precision: 9, scale: 3, nullable: false),
                    BuyPureGoldGrams = table.Column<decimal>(type: "decimal(9,3)", precision: 9, scale: 3, nullable: false),
                    SellPureGoldGrams = table.Column<decimal>(type: "decimal(9,3)", precision: 9, scale: 3, nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantCoinRates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TenantCoinRates_GoldCoins_GoldCoinId",
                        column: x => x.GoldCoinId,
                        principalTable: "GoldCoins",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TenantCoinRates_GoldCoinId",
                table: "TenantCoinRates",
                column: "GoldCoinId");

            migrationBuilder.CreateIndex(
                name: "IX_TenantCoinRates_TenantId_GoldCoinId",
                table: "TenantCoinRates",
                columns: new[] { "TenantId", "GoldCoinId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TenantCoinRates");

            migrationBuilder.DropColumn(
                name: "PureFineness",
                table: "TenantScrapRates");

            migrationBuilder.DropColumn(
                name: "PureGoldGrams",
                table: "GoldCoins");

            migrationBuilder.AddColumn<string>(
                name: "RateSymbol",
                table: "GoldCoins",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "TenantCoinMargins",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    GoldCoinId = table.Column<int>(type: "int", nullable: false),
                    BuyMarginPercent = table.Column<decimal>(type: "decimal(6,2)", precision: 6, scale: 2, nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true),
                    SellMarginPercent = table.Column<decimal>(type: "decimal(6,2)", precision: 6, scale: 2, nullable: false),
                    TenantId = table.Column<int>(type: "int", nullable: false)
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
    }
}
