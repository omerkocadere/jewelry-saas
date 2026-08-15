using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddProductCreatedCoveringIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Products_TenantId_Created",
                table: "Products");

            migrationBuilder.CreateIndex(
                name: "IX_Products_TenantId_Created",
                table: "Products",
                columns: new[] { "TenantId", "Created" })
                .Annotation("SqlServer:Include", new[] { "IsDeleted", "StoreId", "PricingMode", "MetalType", "Purity", "NetWeight" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Products_TenantId_Created",
                table: "Products");

            migrationBuilder.CreateIndex(
                name: "IX_Products_TenantId_Created",
                table: "Products",
                columns: new[] { "TenantId", "Created" });
        }
    }
}
