using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPureGoldRateSource : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PureGoldRateSource",
                table: "VaultMovements",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PureGoldRateSource",
                table: "SaleDocuments",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PureGoldRateSource",
                table: "VaultMovements");

            migrationBuilder.DropColumn(
                name: "PureGoldRateSource",
                table: "SaleDocuments");
        }
    }
}
