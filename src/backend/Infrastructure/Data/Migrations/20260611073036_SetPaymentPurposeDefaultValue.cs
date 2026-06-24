using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class SetPaymentPurposeDefaultValue : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PurityBreakdownDto",
                columns: table => new
                {
                    MetalType = table.Column<int>(type: "int", nullable: false),
                    Purity = table.Column<int>(type: "int", nullable: false),
                    StockAtCount = table.Column<int>(type: "int", nullable: false),
                    StockGrossWeight = table.Column<decimal>(type: "decimal(9,3)", precision: 9, scale: 3, nullable: false),
                    FoundCount = table.Column<int>(type: "int", nullable: false),
                    FoundGrossWeight = table.Column<decimal>(type: "decimal(9,3)", precision: 9, scale: 3, nullable: false),
                    MissingCount = table.Column<int>(type: "int", nullable: false),
                    MissingGrossWeight = table.Column<decimal>(type: "decimal(9,3)", precision: 9, scale: 3, nullable: false),
                    SurplusCount = table.Column<int>(type: "int", nullable: false),
                    SurplusGrossWeight = table.Column<decimal>(type: "decimal(9,3)", precision: 9, scale: 3, nullable: false),
                    StateChangedCount = table.Column<int>(type: "int", nullable: false),
                    StateChangedGrossWeight = table.Column<decimal>(type: "decimal(9,3)", precision: 9, scale: 3, nullable: false),
                    TagsScannedCount = table.Column<int>(type: "int", nullable: false),
                    TagsScannedGrossWeight = table.Column<decimal>(type: "decimal(9,3)", precision: 9, scale: 3, nullable: false)
                },
                constraints: table =>
                {
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PurityBreakdownDto");
        }
    }
}
