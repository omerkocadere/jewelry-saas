using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class BarBuySellFineness : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "BuyFineness",
                table: "TenantBarRates",
                type: "decimal(6,4)",
                precision: 6,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "SellFineness",
                table: "TenantBarRates",
                type: "decimal(6,4)",
                precision: 6,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            // A bar row saved before this carried only the çarpan. Buying and selling at that same figure
            // is the one reading that invents no margin — the rule a shop that set nothing trades by —
            // and a zero would price every bar at nothing.
            migrationBuilder.Sql(
                "UPDATE [TenantBarRates] SET [BuyFineness] = [PureFineness], [SellFineness] = [PureFineness];"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BuyFineness",
                table: "TenantBarRates");

            migrationBuilder.DropColumn(
                name: "SellFineness",
                table: "TenantBarRates");
        }
    }
}
