using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class DropPhantomBreakdownTables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PurityBreakdownDto");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PurityBreakdownDto",
                columns: table => new
                {
                    FoundCount = table.Column<int>(type: "int", nullable: false),
                    FoundGrossWeight = table.Column<decimal>(type: "decimal(9,3)", precision: 9, scale: 3, nullable: false),
                    MetalType = table.Column<int>(type: "int", nullable: false),
                    MissingCount = table.Column<int>(type: "int", nullable: false),
                    MissingGrossWeight = table.Column<decimal>(type: "decimal(9,3)", precision: 9, scale: 3, nullable: false),
                    Purity = table.Column<int>(type: "int", nullable: false),
                    StateChangedCount = table.Column<int>(type: "int", nullable: false),
                    StateChangedGrossWeight = table.Column<decimal>(type: "decimal(9,3)", precision: 9, scale: 3, nullable: false),
                    StockAtCount = table.Column<int>(type: "int", nullable: false),
                    StockGrossWeight = table.Column<decimal>(type: "decimal(9,3)", precision: 9, scale: 3, nullable: false),
                    SurplusCount = table.Column<int>(type: "int", nullable: false),
                    SurplusGrossWeight = table.Column<decimal>(type: "decimal(9,3)", precision: 9, scale: 3, nullable: false),
                    TagsScannedCount = table.Column<int>(type: "int", nullable: false),
                    TagsScannedGrossWeight = table.Column<decimal>(type: "decimal(9,3)", precision: 9, scale: 3, nullable: false)
                },
                constraints: table =>
                {
                });
        }
    }
}
