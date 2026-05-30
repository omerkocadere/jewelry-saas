using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddParticipantUserNavigation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_InventoryStockParticipants_UserId",
                table: "InventoryStockParticipants",
                column: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_InventoryStockParticipants_AspNetUsers_UserId",
                table: "InventoryStockParticipants",
                column: "UserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_InventoryStockParticipants_AspNetUsers_UserId",
                table: "InventoryStockParticipants");

            migrationBuilder.DropIndex(
                name: "IX_InventoryStockParticipants_UserId",
                table: "InventoryStockParticipants");
        }
    }
}
