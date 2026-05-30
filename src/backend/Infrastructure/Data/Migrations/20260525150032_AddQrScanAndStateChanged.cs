using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddQrScanAndStateChanged : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AutoCanceled",
                table: "InventoryStocks",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "CanceledReason",
                table: "InventoryStocks",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ClosedAt",
                table: "InventoryStocks",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ScanType",
                table: "InventoryStocks",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<int>(
                name: "StateChangedCount",
                table: "InventoryStocks",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "StateChangedGrossWeightTotal",
                table: "InventoryStocks",
                type: "decimal(9,3)",
                precision: 9,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "Status",
                table: "InventoryStocks",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "StateAtClose",
                table: "InventoryStockProductSnapshots",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "InventoryStockParticipants",
                columns: table => new
                {
                    InventoryStockId = table.Column<int>(type: "int", nullable: false),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    JoinedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastScanAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ScansCount = table.Column<int>(type: "int", nullable: false, defaultValue: 0)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InventoryStockParticipants", x => new { x.InventoryStockId, x.UserId });
                    table.ForeignKey(
                        name: "FK_InventoryStockParticipants_InventoryStocks_InventoryStockId",
                        column: x => x.InventoryStockId,
                        principalTable: "InventoryStocks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_InventoryStocks_TenantId_StoreId",
                table: "InventoryStocks",
                columns: new[] { "TenantId", "StoreId" },
                unique: true,
                filter: "[Status] = 1 AND [ScanType] = 2");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryStockParticipants_TenantId",
                table: "InventoryStockParticipants",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryStockParticipants_TenantId_UserId",
                table: "InventoryStockParticipants",
                columns: new[] { "TenantId", "UserId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InventoryStockParticipants");

            migrationBuilder.DropIndex(
                name: "IX_InventoryStocks_TenantId_StoreId",
                table: "InventoryStocks");

            migrationBuilder.DropColumn(
                name: "AutoCanceled",
                table: "InventoryStocks");

            migrationBuilder.DropColumn(
                name: "CanceledReason",
                table: "InventoryStocks");

            migrationBuilder.DropColumn(
                name: "ClosedAt",
                table: "InventoryStocks");

            migrationBuilder.DropColumn(
                name: "ScanType",
                table: "InventoryStocks");

            migrationBuilder.DropColumn(
                name: "StateChangedCount",
                table: "InventoryStocks");

            migrationBuilder.DropColumn(
                name: "StateChangedGrossWeightTotal",
                table: "InventoryStocks");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "InventoryStocks");

            migrationBuilder.DropColumn(
                name: "StateAtClose",
                table: "InventoryStockProductSnapshots");
        }
    }
}
