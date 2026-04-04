using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class Product_ShortCode_Index_ExcludeDeleted : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Products_ShortCode",
                table: "Products");

            migrationBuilder.CreateIndex(
                name: "IX_Products_ShortCode",
                table: "Products",
                column: "ShortCode",
                unique: true,
                filter: "[ShortCode] IS NOT NULL AND [IsDeleted] = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Products_ShortCode",
                table: "Products");

            migrationBuilder.CreateIndex(
                name: "IX_Products_ShortCode",
                table: "Products",
                column: "ShortCode",
                unique: true,
                filter: "[ShortCode] IS NOT NULL");
        }
    }
}
