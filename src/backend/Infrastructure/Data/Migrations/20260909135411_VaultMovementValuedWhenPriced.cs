using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class VaultMovementValuedWhenPriced : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "CK_VaultMovements_ValuedWhenPriced",
                table: "VaultMovements",
                sql: "[ValuationCurrency] IS NULL OR [PureGoldValue] IS NOT NULL OR [MovementType] IN (4, 5, 6, 10)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_VaultMovements_ValuedWhenPriced",
                table: "VaultMovements");
        }
    }
}
