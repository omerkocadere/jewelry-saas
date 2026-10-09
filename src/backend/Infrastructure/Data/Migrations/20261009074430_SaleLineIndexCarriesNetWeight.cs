using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class SaleLineIndexCarriesNetWeight : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SaleDocumentItems_SaleDocumentId",
                table: "SaleDocumentItems");

            migrationBuilder.CreateIndex(
                name: "IX_SaleDocumentItems_SaleDocumentId",
                table: "SaleDocumentItems",
                column: "SaleDocumentId")
                .Annotation("SqlServer:Include", new[] { "ProductId", "Kind", "GoldCoinId", "Purity", "Quantity", "LineTotal", "FineValue", "NetWeight" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SaleDocumentItems_SaleDocumentId",
                table: "SaleDocumentItems");

            migrationBuilder.CreateIndex(
                name: "IX_SaleDocumentItems_SaleDocumentId",
                table: "SaleDocumentItems",
                column: "SaleDocumentId")
                .Annotation("SqlServer:Include", new[] { "ProductId", "Kind", "GoldCoinId", "Purity", "Quantity", "LineTotal", "FineValue" });
        }
    }
}
