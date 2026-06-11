using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTransferRequestUserNavigations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_TransferRequests_CreatedBy",
                table: "TransferRequests",
                column: "CreatedBy");

            migrationBuilder.CreateIndex(
                name: "IX_TransferRequests_ReviewedByUserId",
                table: "TransferRequests",
                column: "ReviewedByUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_TransferRequests_AspNetUsers_CreatedBy",
                table: "TransferRequests",
                column: "CreatedBy",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_TransferRequests_AspNetUsers_ReviewedByUserId",
                table: "TransferRequests",
                column: "ReviewedByUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_TransferRequests_AspNetUsers_CreatedBy",
                table: "TransferRequests");

            migrationBuilder.DropForeignKey(
                name: "FK_TransferRequests_AspNetUsers_ReviewedByUserId",
                table: "TransferRequests");

            migrationBuilder.DropIndex(
                name: "IX_TransferRequests_CreatedBy",
                table: "TransferRequests");

            migrationBuilder.DropIndex(
                name: "IX_TransferRequests_ReviewedByUserId",
                table: "TransferRequests");
        }
    }
}
