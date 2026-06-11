using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class SyncTransferRequestItemRelationships : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_TransferRequestItems_Products_ProductId",
                table: "TransferRequestItems");

            migrationBuilder.AddForeignKey(
                name: "FK_TransferRequestItems_Products_ProductId",
                table: "TransferRequestItems",
                column: "ProductId",
                principalTable: "Products",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_TransferRequestItems_Products_ProductId",
                table: "TransferRequestItems");

            migrationBuilder.AddForeignKey(
                name: "FK_TransferRequestItems_Products_ProductId",
                table: "TransferRequestItems",
                column: "ProductId",
                principalTable: "Products",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
