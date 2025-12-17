using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ModelSync_20251216 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Products_TenantId_CategoryId_State",
                table: "Products");

            migrationBuilder.CreateIndex(
                name: "IX_Products_State",
                table: "Products",
                column: "State");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Products_State",
                table: "Products");

            migrationBuilder.CreateIndex(
                name: "IX_Products_TenantId_CategoryId_State",
                table: "Products",
                columns: new[] { "TenantId", "CategoryId", "State" });
        }
    }
}
