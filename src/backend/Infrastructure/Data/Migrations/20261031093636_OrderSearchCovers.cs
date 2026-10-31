using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <summary>
    /// The order list's search reads its keys from two indexes, not from every order's and piece's row:
    /// <c>IX_TrackedOrders_TenantId_OrderedAt</c> takes the order's customer, number and phone keys, and
    /// <c>IX_TrackedOrderLines_TenantId_TrackedOrderId</c> the piece's beside its product name. Index changes only; Down
    /// puts back the INCLUDEs they had.
    /// </summary>
    /// <remarks>
    /// With the page's ids read first (<c>GetTrackedOrdersQueryHandler</c>), a copy of KuyumSmartTest's 1,554 orders
    /// reads 3,176 pages for a term that matches nothing, where the two indexes as they were read 9,718; either alone,
    /// 6,532 and 6,362. The plain page, the duplicate rule and the customers page read at most 5 pages more.
    /// </remarks>
    public partial class OrderSearchCovers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TrackedOrders_TenantId_OrderedAt",
                table: "TrackedOrders");

            migrationBuilder.DropIndex(
                name: "IX_TrackedOrderLines_TenantId_TrackedOrderId",
                table: "TrackedOrderLines");

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrders_TenantId_OrderedAt",
                table: "TrackedOrders",
                columns: new[] { "TenantId", "OrderedAt" })
                .Annotation("SqlServer:Include", new[] { "CustomerSearchKey", "NumberSearchKey", "PhoneSearchKey" });

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrderLines_TenantId_TrackedOrderId",
                table: "TrackedOrderLines",
                columns: new[] { "TenantId", "TrackedOrderId" })
                .Annotation("SqlServer:Include", new[] { "ProductName", "SearchKey" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TrackedOrders_TenantId_OrderedAt",
                table: "TrackedOrders");

            migrationBuilder.DropIndex(
                name: "IX_TrackedOrderLines_TenantId_TrackedOrderId",
                table: "TrackedOrderLines");

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrders_TenantId_OrderedAt",
                table: "TrackedOrders",
                columns: new[] { "TenantId", "OrderedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrderLines_TenantId_TrackedOrderId",
                table: "TrackedOrderLines",
                columns: new[] { "TenantId", "TrackedOrderId" })
                .Annotation("SqlServer:Include", new[] { "ProductName" });
        }
    }
}
