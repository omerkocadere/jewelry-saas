using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class VaultMovementCostedWhenArriving : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "CK_VaultMovements_CostedWhenArriving",
                table: "VaultMovements",
                sql: "[Quantity] <= 0 OR [CostBasisPureGold] IS NOT NULL OR [MovementType] IN (4, 5, 10)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_VaultMovements_CostedWhenArriving",
                table: "VaultMovements");
        }
    }
}
