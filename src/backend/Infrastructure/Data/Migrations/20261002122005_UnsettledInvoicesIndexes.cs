using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class UnsettledInvoicesIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OrderInvoices_Status",
                table: "OrderInvoices");

            migrationBuilder.CreateIndex(
                name: "IX_OrderInvoices_TenantId_LiveNotRecorded",
                table: "OrderInvoices",
                column: "TenantId",
                filter: "[Status] = 3 AND [Mode] = 3 AND [ChannelRecordedAt] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_OrderInvoices_TenantId_Status",
                table: "OrderInvoices",
                columns: new[] { "TenantId", "Status" },
                filter: "[Status] IN (1, 2)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OrderInvoices_TenantId_LiveNotRecorded",
                table: "OrderInvoices");

            migrationBuilder.DropIndex(
                name: "IX_OrderInvoices_TenantId_Status",
                table: "OrderInvoices");

            migrationBuilder.CreateIndex(
                name: "IX_OrderInvoices_Status",
                table: "OrderInvoices",
                column: "Status",
                filter: "[Status] IN (1, 2)");
        }
    }
}
