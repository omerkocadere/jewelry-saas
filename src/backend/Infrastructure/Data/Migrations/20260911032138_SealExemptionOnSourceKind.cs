using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class SealExemptionOnSourceKind : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_VaultMovements_CostedWhenArriving",
                table: "VaultMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_VaultMovements_ValuedWhenPriced",
                table: "VaultMovements");

            migrationBuilder.AddCheckConstraint(
                name: "CK_VaultMovements_CostedWhenArriving",
                table: "VaultMovements",
                sql: "[Quantity] <= 0 OR [CostBasisPureGold] IS NOT NULL OR ([SourceKind] = 2 OR [MovementType] = 10)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_VaultMovements_ValuedWhenPriced",
                table: "VaultMovements",
                sql: "[ValuationCurrency] IS NULL OR [PureGoldValue] IS NOT NULL OR ([SourceKind] = 2 OR [MovementType] = 10)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_VaultMovements_CostedWhenArriving",
                table: "VaultMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_VaultMovements_ValuedWhenPriced",
                table: "VaultMovements");

            migrationBuilder.AddCheckConstraint(
                name: "CK_VaultMovements_CostedWhenArriving",
                table: "VaultMovements",
                sql: "[Quantity] <= 0 OR [CostBasisPureGold] IS NOT NULL OR [MovementType] IN (4, 5, 10)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_VaultMovements_ValuedWhenPriced",
                table: "VaultMovements",
                sql: "[ValuationCurrency] IS NULL OR [PureGoldValue] IS NOT NULL OR [MovementType] IN (4, 5, 10)");
        }
    }
}
