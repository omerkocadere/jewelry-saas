using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class WIP4_DropCarryingCost : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // A count no longer writes to the drawer, and its movement type (6, CountAdjustment) is gone
            // from the enum, so the rows it wrote are deleted rather than left unreadable. Written as a
            // literal: a migration must not lean on an enum member that no longer exists. Test data only.
            migrationBuilder.Sql("DELETE FROM [VaultMovements] WHERE [MovementType] = 6;");

            migrationBuilder.DropTable(
                name: "VaultAssetPositions");

            migrationBuilder.DropTable(
                name: "VaultCostBases");

            migrationBuilder.DropCheckConstraint(
                name: "CK_VaultMovements_CostedWhenArriving",
                table: "VaultMovements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_VaultMovements_ValuedWhenPriced",
                table: "VaultMovements");

            migrationBuilder.DropColumn(
                name: "Amount",
                table: "VaultMovements");

            migrationBuilder.DropColumn(
                name: "CostBasisPureGold",
                table: "VaultMovements");

            migrationBuilder.DropColumn(
                name: "PureGoldRate",
                table: "VaultMovements");

            migrationBuilder.DropColumn(
                name: "PureGoldRateSource",
                table: "VaultMovements");

            migrationBuilder.DropColumn(
                name: "PureGoldValue",
                table: "VaultMovements");

            migrationBuilder.DropColumn(
                name: "RealizedProfitPureGold",
                table: "VaultMovements");

            migrationBuilder.DropColumn(
                name: "UnitPrice",
                table: "VaultMovements");

            migrationBuilder.DropColumn(
                name: "ValuationCurrency",
                table: "VaultMovements");

            migrationBuilder.RenameColumn(
                name: "AppliedDifference",
                table: "VaultCountLines",
                newName: "Difference");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "Difference",
                table: "VaultCountLines",
                newName: "AppliedDifference");

            migrationBuilder.AddColumn<decimal>(
                name: "Amount",
                table: "VaultMovements",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CostBasisPureGold",
                table: "VaultMovements",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PureGoldRate",
                table: "VaultMovements",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PureGoldRateSource",
                table: "VaultMovements",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PureGoldValue",
                table: "VaultMovements",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "RealizedProfitPureGold",
                table: "VaultMovements",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "UnitPrice",
                table: "VaultMovements",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ValuationCurrency",
                table: "VaultMovements",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "VaultAssetPositions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    Currency = table.Column<int>(type: "int", nullable: true),
                    GoldCoinId = table.Column<int>(type: "int", nullable: true),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true),
                    PureGoldCost = table.Column<decimal>(type: "decimal(18,6)", precision: 18, scale: 6, nullable: false),
                    Purity = table.Column<int>(type: "int", nullable: true),
                    Quantity = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    UnsealedMovementCount = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VaultAssetPositions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "VaultCostBases",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    Currency = table.Column<int>(type: "int", nullable: true),
                    EffectiveAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    GoldCoinId = table.Column<int>(type: "int", nullable: true),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true),
                    PureGoldCost = table.Column<decimal>(type: "decimal(18,6)", precision: 18, scale: 6, nullable: false),
                    Purity = table.Column<int>(type: "int", nullable: true),
                    Quantity = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    RealizedPureGold = table.Column<decimal>(type: "decimal(18,6)", precision: 18, scale: 6, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    SettledThroughMovementId = table.Column<int>(type: "int", nullable: false),
                    TenantId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VaultCostBases", x => x.Id);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_VaultMovements_CostedWhenArriving",
                table: "VaultMovements",
                sql: "[Quantity] <= 0 OR [CostBasisPureGold] IS NOT NULL OR ([SourceKind] = 2 OR [MovementType] = 10) OR [MovementType] = 6");

            migrationBuilder.AddCheckConstraint(
                name: "CK_VaultMovements_ValuedWhenPriced",
                table: "VaultMovements",
                sql: "[ValuationCurrency] IS NULL OR [PureGoldValue] IS NOT NULL OR ([SourceKind] = 2 OR [MovementType] = 10)");

            migrationBuilder.CreateIndex(
                name: "IX_VaultAssetPositions_TenantId_Kind_Currency_Purity_GoldCoinId",
                table: "VaultAssetPositions",
                columns: new[] { "TenantId", "Kind", "Currency", "Purity", "GoldCoinId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_VaultCostBases_TenantId_Kind_Currency_Purity_GoldCoinId_SettledThroughMovementId",
                table: "VaultCostBases",
                columns: new[] { "TenantId", "Kind", "Currency", "Purity", "GoldCoinId", "SettledThroughMovementId" });
        }
    }
}
