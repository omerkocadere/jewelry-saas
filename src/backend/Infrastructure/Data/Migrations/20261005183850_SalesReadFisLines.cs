using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class SalesReadFisLines : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SaleDocuments_TenantId_OccurredAt",
                table: "SaleDocuments");

            migrationBuilder.DropIndex(
                name: "IX_SaleDocumentItems_SaleDocumentId",
                table: "SaleDocumentItems");

            migrationBuilder.DropIndex(
                name: "IX_Products_TenantId_SoldAt",
                table: "Products");

            migrationBuilder.CreateIndex(
                name: "IX_SaleDocuments_TenantId_OccurredAt",
                table: "SaleDocuments",
                columns: new[] { "TenantId", "OccurredAt" })
                .Annotation("SqlServer:Include", new[] { "Status", "StoreId", "Kind", "Currency", "SellerId", "SellerFullName" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleDocumentItems_SaleDocumentId",
                table: "SaleDocumentItems",
                column: "SaleDocumentId")
                .Annotation("SqlServer:Include", new[] { "ProductId", "Kind", "GoldCoinId", "Purity", "Quantity", "LineTotal", "FineValue" });

            migrationBuilder.CreateIndex(
                name: "IX_Products_TenantId_SoldAt",
                table: "Products",
                columns: new[] { "TenantId", "SoldAt" },
                filter: "[SoldAt] IS NOT NULL")
                .Annotation("SqlServer:Include", new[] { "IsDeleted", "CategoryId", "StoreId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SaleDocuments_TenantId_OccurredAt",
                table: "SaleDocuments");

            migrationBuilder.DropIndex(
                name: "IX_SaleDocumentItems_SaleDocumentId",
                table: "SaleDocumentItems");

            migrationBuilder.DropIndex(
                name: "IX_Products_TenantId_SoldAt",
                table: "Products");

            migrationBuilder.CreateIndex(
                name: "IX_SaleDocuments_TenantId_OccurredAt",
                table: "SaleDocuments",
                columns: new[] { "TenantId", "OccurredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_SaleDocumentItems_SaleDocumentId",
                table: "SaleDocumentItems",
                column: "SaleDocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_Products_TenantId_SoldAt",
                table: "Products",
                columns: new[] { "TenantId", "SoldAt" },
                filter: "[SoldAt] IS NOT NULL")
                .Annotation("SqlServer:Include", new[] { "IsDeleted", "PricingMode", "MetalType", "Purity", "NetWeight", "CategoryId", "StoreId", "SoldByUserId", "SoldByUserFullName", "SoldFineValue", "SoldPrice", "SoldCurrencyCode", "Created" });
        }
    }
}
