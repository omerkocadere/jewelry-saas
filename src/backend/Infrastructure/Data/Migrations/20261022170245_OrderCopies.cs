using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class OrderCopies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "SourceOrderId",
                table: "TrackedOrders",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrders_SourceOrderId_Resend",
                table: "TrackedOrders",
                column: "SourceOrderId",
                unique: true,
                filter: "[Kind] = 2 AND [SourceOrderId] IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_TrackedOrders_TrackedOrders_SourceOrderId",
                table: "TrackedOrders",
                column: "SourceOrderId",
                principalTable: "TrackedOrders",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_TrackedOrders_TrackedOrders_SourceOrderId",
                table: "TrackedOrders");

            migrationBuilder.DropIndex(
                name: "IX_TrackedOrders_SourceOrderId_Resend",
                table: "TrackedOrders");

            migrationBuilder.DropColumn(
                name: "SourceOrderId",
                table: "TrackedOrders");
        }
    }
}
