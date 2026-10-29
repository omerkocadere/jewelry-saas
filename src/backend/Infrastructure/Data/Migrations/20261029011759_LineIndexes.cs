using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <summary>
    /// One index on a shop's pieces by order. Every join to the pieces names the shop as well as the order (the key to the
    /// order is the pair), so the index on the order alone was never read; the pair's own index takes the product name the
    /// duplicate rule matches by, and the rule no longer looks up each piece's row for it.
    /// </summary>
    public partial class LineIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TrackedOrderLines_TenantId_TrackedOrderId",
                table: "TrackedOrderLines");

            migrationBuilder.DropIndex(
                name: "IX_TrackedOrderLines_TrackedOrderId",
                table: "TrackedOrderLines");

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrderLines_TenantId_TrackedOrderId",
                table: "TrackedOrderLines",
                columns: new[] { "TenantId", "TrackedOrderId" })
                .Annotation("SqlServer:Include", new[] { "ProductName" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TrackedOrderLines_TenantId_TrackedOrderId",
                table: "TrackedOrderLines");

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrderLines_TenantId_TrackedOrderId",
                table: "TrackedOrderLines",
                columns: new[] { "TenantId", "TrackedOrderId" });

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrderLines_TrackedOrderId",
                table: "TrackedOrderLines",
                column: "TrackedOrderId")
                .Annotation("SqlServer:Include", new[] { "ProductName" });
        }
    }
}
