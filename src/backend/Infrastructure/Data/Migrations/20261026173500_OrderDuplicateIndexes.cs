using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class OrderDuplicateIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TrackedOrders_TenantId_CustomerKey",
                table: "TrackedOrders");

            migrationBuilder.DropIndex(
                name: "IX_TrackedOrderLines_TrackedOrderId",
                table: "TrackedOrderLines");

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrders_TenantId_CustomerKey",
                table: "TrackedOrders",
                columns: new[] { "TenantId", "CustomerKey" })
                .Annotation("SqlServer:Include", new[] { "Kind", "Status", "DuplicateDismissedAt", "OrderedAt", "Channel", "CustomerId" });

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrderLines_TrackedOrderId",
                table: "TrackedOrderLines",
                column: "TrackedOrderId")
                .Annotation("SqlServer:Include", new[] { "ProductName" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TrackedOrders_TenantId_CustomerKey",
                table: "TrackedOrders");

            migrationBuilder.DropIndex(
                name: "IX_TrackedOrderLines_TrackedOrderId",
                table: "TrackedOrderLines");

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrders_TenantId_CustomerKey",
                table: "TrackedOrders",
                columns: new[] { "TenantId", "CustomerKey" });

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrderLines_TrackedOrderId",
                table: "TrackedOrderLines",
                column: "TrackedOrderId");
        }
    }
}
