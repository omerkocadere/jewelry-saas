using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class OrderResendIndexIgnoresCancelled : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TrackedOrders_SourceOrderId_Resend",
                table: "TrackedOrders");

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrders_SourceOrderId_Resend",
                table: "TrackedOrders",
                column: "SourceOrderId",
                unique: true,
                filter: "[Kind] = 2 AND [SourceOrderId] IS NOT NULL AND [Status] <> 4");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TrackedOrders_SourceOrderId_Resend",
                table: "TrackedOrders");

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrders_SourceOrderId_Resend",
                table: "TrackedOrders",
                column: "SourceOrderId",
                unique: true,
                filter: "[Kind] = 2 AND [SourceOrderId] IS NOT NULL");
        }
    }
}
