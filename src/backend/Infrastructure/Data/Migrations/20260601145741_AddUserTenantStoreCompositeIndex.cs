using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddUserTenantStoreCompositeIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AspNetUsers_StoreId",
                table: "AspNetUsers");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUsers_TenantId_StoreId",
                table: "AspNetUsers",
                columns: new[] { "TenantId", "StoreId" },
                filter: "[StoreId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AspNetUsers_TenantId_StoreId",
                table: "AspNetUsers");

            migrationBuilder.CreateIndex(
                name: "IX_AspNetUsers_StoreId",
                table: "AspNetUsers",
                column: "StoreId",
                filter: "[StoreId] IS NOT NULL");
        }
    }
}
