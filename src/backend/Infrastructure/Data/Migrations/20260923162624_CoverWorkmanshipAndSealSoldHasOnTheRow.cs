using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class CoverWorkmanshipAndSealSoldHasOnTheRow : Migration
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
                .Annotation("SqlServer:Include", new[] { "IsDeleted", "StoreId", "PricingMode", "MetalType", "Purity", "NetWeight", "Workmanship" });

            // The sales report now reads a sold piece's has off its own row alone. A piece sold on a fiş
            // between SaleDocumentItems.FineValue and Products.SoldFineValue carries its seal only on the
            // leg, so it is copied across here — the very figure the fiş sealed, not an estimate — from
            // the completed document that holds the piece. Legs written before FineValue existed carry
            // none, and a piece cancelled back to the shelf has no SoldAt: both are left as they are.
            migrationBuilder.Sql(
                """
                UPDATE p
                SET p.SoldFineValue = sealed.FineValue
                FROM Products AS p
                JOIN (
                    SELECT i.ProductId, MAX(i.FineValue) AS FineValue
                    FROM SaleDocumentItems AS i
                    JOIN SaleDocuments AS d ON d.Id = i.SaleDocumentId AND d.Status = 1
                    WHERE i.ProductId IS NOT NULL AND i.FineValue IS NOT NULL
                    GROUP BY i.ProductId
                ) AS sealed ON sealed.ProductId = p.Id
                WHERE p.SoldAt IS NOT NULL AND p.SoldFineValue IS NULL;
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The seals copied up are left in place: they are the figures the fişler sealed, and the
            // report before this migration read the same number off the leg.

            migrationBuilder.DropIndex(
                name: "IX_Products_TenantId_Created",
                table: "Products");

            migrationBuilder.CreateIndex(
                name: "IX_Products_TenantId_Created",
                table: "Products",
                columns: new[] { "TenantId", "Created" })
                .Annotation("SqlServer:Include", new[] { "IsDeleted", "StoreId", "PricingMode", "MetalType", "Purity", "NetWeight" });
        }
    }
}
