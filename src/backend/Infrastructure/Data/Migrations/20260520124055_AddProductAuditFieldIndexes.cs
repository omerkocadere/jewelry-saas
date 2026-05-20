using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddProductAuditFieldIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Products_Created",
                table: "Products",
                column: "Created");

            migrationBuilder.CreateIndex(
                name: "IX_Products_LastModified",
                table: "Products",
                column: "LastModified");

            migrationBuilder.CreateIndex(
                name: "IX_Products_TenantId_Created",
                table: "Products",
                columns: new[] { "TenantId", "Created" });

            migrationBuilder.CreateIndex(
                name: "IX_Products_TenantId_CreatedBy",
                table: "Products",
                columns: new[] { "TenantId", "CreatedBy" });

            migrationBuilder.CreateIndex(
                name: "IX_Products_TenantId_LastModified",
                table: "Products",
                columns: new[] { "TenantId", "LastModified" });

            migrationBuilder.CreateIndex(
                name: "IX_Products_TenantId_LastModifiedBy",
                table: "Products",
                columns: new[] { "TenantId", "LastModifiedBy" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Products_Created",
                table: "Products");

            migrationBuilder.DropIndex(
                name: "IX_Products_LastModified",
                table: "Products");

            migrationBuilder.DropIndex(
                name: "IX_Products_TenantId_Created",
                table: "Products");

            migrationBuilder.DropIndex(
                name: "IX_Products_TenantId_CreatedBy",
                table: "Products");

            migrationBuilder.DropIndex(
                name: "IX_Products_TenantId_LastModified",
                table: "Products");

            migrationBuilder.DropIndex(
                name: "IX_Products_TenantId_LastModifiedBy",
                table: "Products");
        }
    }
}
