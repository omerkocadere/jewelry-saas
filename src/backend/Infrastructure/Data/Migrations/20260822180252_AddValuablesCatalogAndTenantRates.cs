using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddValuablesCatalogAndTenantRates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "GoldCoins",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    GramWeight = table.Column<decimal>(type: "decimal(9,4)", precision: 9, scale: 4, nullable: false),
                    Fineness = table.Column<decimal>(type: "decimal(6,4)", precision: 6, scale: 4, nullable: false),
                    DisplayOrder = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    IsActive = table.Column<bool>(type: "bit", nullable: false, defaultValue: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GoldCoins", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "TenantScrapRates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    Purity = table.Column<int>(type: "int", nullable: false),
                    BuyFineness = table.Column<decimal>(type: "decimal(6,4)", precision: 6, scale: 4, nullable: false),
                    SellFineness = table.Column<decimal>(type: "decimal(6,4)", precision: 6, scale: 4, nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantScrapRates", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "TenantCoinPremiums",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    GoldCoinId = table.Column<int>(type: "int", nullable: false),
                    BuyPremiumPercent = table.Column<decimal>(type: "decimal(6,2)", precision: 6, scale: 2, nullable: false),
                    SellPremiumPercent = table.Column<decimal>(type: "decimal(6,2)", precision: 6, scale: 2, nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true)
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
                name: "IX_GoldCoins_Code",
                table: "GoldCoins",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TenantCoinPremiums_GoldCoinId",
                table: "TenantCoinPremiums",
                column: "GoldCoinId");

            migrationBuilder.CreateIndex(
                name: "IX_TenantCoinPremiums_TenantId_GoldCoinId",
                table: "TenantCoinPremiums",
                columns: new[] { "TenantId", "GoldCoinId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TenantScrapRates_TenantId_Purity",
                table: "TenantScrapRates",
                columns: new[] { "TenantId", "Purity" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TenantCoinPremiums");

            migrationBuilder.DropTable(
                name: "TenantScrapRates");

            migrationBuilder.DropTable(
                name: "GoldCoins");
        }
    }
}
