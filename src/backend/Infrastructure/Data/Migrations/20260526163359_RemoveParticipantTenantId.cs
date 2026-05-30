using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class RemoveParticipantTenantId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_InventoryStockParticipants_TenantId",
                table: "InventoryStockParticipants");

            migrationBuilder.DropIndex(
                name: "IX_InventoryStockParticipants_TenantId_UserId",
                table: "InventoryStockParticipants");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "InventoryStockParticipants");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "TenantId",
                table: "InventoryStockParticipants",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_InventoryStockParticipants_TenantId",
                table: "InventoryStockParticipants",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryStockParticipants_TenantId_UserId",
                table: "InventoryStockParticipants",
                columns: new[] { "TenantId", "UserId" });
        }
    }
}
