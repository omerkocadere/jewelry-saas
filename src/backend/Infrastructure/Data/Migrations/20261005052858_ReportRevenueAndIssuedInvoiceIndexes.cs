using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ReportRevenueAndIssuedInvoiceIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Products_TenantId_SoldAt",
                table: "Products");

            migrationBuilder.CreateIndex(
                name: "IX_Products_TenantId_SoldAt",
                table: "Products",
                columns: new[] { "TenantId", "SoldAt" },
                filter: "[SoldAt] IS NOT NULL")
                .Annotation("SqlServer:Include", new[] { "IsDeleted", "PricingMode", "MetalType", "Purity", "NetWeight", "CategoryId", "StoreId", "SoldByUserId", "SoldByUserFullName", "SoldFineValue", "SoldPrice", "SoldCurrencyCode", "Created" });

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_TenantId_IssuedAt",
                table: "Invoices",
                columns: new[] { "TenantId", "IssuedAt" },
                filter: "[IssuedAt] IS NOT NULL")
                .Annotation("SqlServer:Include", new[] { "Status", "Mode", "Total", "SaleDocumentId", "Channel", "ExternalOrderId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Products_TenantId_SoldAt",
                table: "Products");

            migrationBuilder.DropIndex(
                name: "IX_Invoices_TenantId_IssuedAt",
                table: "Invoices");

            migrationBuilder.CreateIndex(
                name: "IX_Products_TenantId_SoldAt",
                table: "Products",
                columns: new[] { "TenantId", "SoldAt" },
                filter: "[SoldAt] IS NOT NULL")
                .Annotation("SqlServer:Include", new[] { "IsDeleted", "PricingMode", "MetalType", "Purity", "NetWeight", "CategoryId", "StoreId", "SoldByUserId", "SoldByUserFullName", "SoldFineValue", "Created" });
        }
    }
}
