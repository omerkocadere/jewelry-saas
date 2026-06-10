using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTransferRequestStoreNavigations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_TransferRequests_SourceStoreId",
                table: "TransferRequests",
                column: "SourceStoreId");

            migrationBuilder.CreateIndex(
                name: "IX_TransferRequests_TargetStoreId",
                table: "TransferRequests",
                column: "TargetStoreId");

            migrationBuilder.AddForeignKey(
                name: "FK_TransferRequests_Stores_SourceStoreId",
                table: "TransferRequests",
                column: "SourceStoreId",
                principalTable: "Stores",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_TransferRequests_Stores_TargetStoreId",
                table: "TransferRequests",
                column: "TargetStoreId",
                principalTable: "Stores",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_TransferRequests_Stores_SourceStoreId",
                table: "TransferRequests");

            migrationBuilder.DropForeignKey(
                name: "FK_TransferRequests_Stores_TargetStoreId",
                table: "TransferRequests");

            migrationBuilder.DropIndex(
                name: "IX_TransferRequests_SourceStoreId",
                table: "TransferRequests");

            migrationBuilder.DropIndex(
                name: "IX_TransferRequests_TargetStoreId",
                table: "TransferRequests");
        }
    }
}
