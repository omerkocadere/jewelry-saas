using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomBarcode : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Products_ShortCode",
                table: "Products");

            migrationBuilder.AddColumn<string>(
                name: "CustomBarcode",
                table: "Products",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Products_ShortCode",
                table: "Products",
                column: "ShortCode",
                unique: true,
                filter: "[ShortCode] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Products_TenantId_CustomBarcode",
                table: "Products",
                columns: new[] { "TenantId", "CustomBarcode" },
                unique: true,
                filter: "[CustomBarcode] IS NOT NULL AND [IsDeleted] = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Products_ShortCode",
                table: "Products");

            migrationBuilder.DropIndex(
                name: "IX_Products_TenantId_CustomBarcode",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "CustomBarcode",
                table: "Products");

            migrationBuilder.CreateIndex(
                name: "IX_Products_ShortCode",
                table: "Products",
                column: "ShortCode",
                unique: true,
                filter: "[ShortCode] IS NOT NULL AND [ShortCode] <> ''");
        }
    }
}
