using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class OrderCustomerKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CustomerKey",
                table: "TrackedOrders",
                type: "nvarchar(231)",
                maxLength: 231,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_TrackedOrders_TenantId_CustomerKey",
                table: "TrackedOrders",
                columns: new[] { "TenantId", "CustomerKey" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TrackedOrders_TenantId_CustomerKey",
                table: "TrackedOrders");

            migrationBuilder.DropColumn(
                name: "CustomerKey",
                table: "TrackedOrders");
        }
    }
}
