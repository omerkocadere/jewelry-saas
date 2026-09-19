using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class SealHasWhenAPieceIsMarkedSold : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Products_TenantId_SoldAt",
                table: "Products");

            migrationBuilder.AddColumn<decimal>(
                name: "SoldFineValue",
                table: "Products",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Products_TenantId_SoldAt",
                table: "Products",
                columns: new[] { "TenantId", "SoldAt" },
                filter: "[SoldAt] IS NOT NULL")
                .Annotation("SqlServer:Include", new[] { "IsDeleted", "PricingMode", "MetalType", "Purity", "NetWeight", "CategoryId", "StoreId", "SoldByUserId", "SoldByUserFullName", "SoldFineValue", "Created" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Products_TenantId_SoldAt",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "SoldFineValue",
                table: "Products");

            migrationBuilder.CreateIndex(
                name: "IX_Products_TenantId_SoldAt",
                table: "Products",
                columns: new[] { "TenantId", "SoldAt" },
                filter: "[SoldAt] IS NOT NULL")
                .Annotation("SqlServer:Include", new[] { "IsDeleted", "PricingMode", "MetalType", "Purity", "NetWeight", "CategoryId", "StoreId", "SoldByUserId", "SoldByUserFullName", "Created" });
        }
    }
}
