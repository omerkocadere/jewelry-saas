using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class TransferRequestDtoSimplification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_TransferRequestItems_ProductId",
                table: "TransferRequestItems",
                column: "ProductId");

            migrationBuilder.AddForeignKey(
                name: "FK_TransferRequestItems_Products_ProductId",
                table: "TransferRequestItems",
                column: "ProductId",
                principalTable: "Products",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_TransferRequestItems_Products_ProductId",
                table: "TransferRequestItems");

            migrationBuilder.DropIndex(
                name: "IX_TransferRequestItems_ProductId",
                table: "TransferRequestItems");
        }
    }
}
