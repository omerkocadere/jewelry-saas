using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class Product_ShortCode_NullableUniqueIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "IX_Products_ShortCode", table: "Products");

            migrationBuilder.AlterColumn<string>(
                name: "ShortCode",
                table: "Products",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(50)",
                oldMaxLength: 50
            );

            // Normalize legacy empty-string ShortCodes to NULL before creating the unique index.
            // Previous schema had ShortCode NOT NULL DEFAULT '' so existing rows with no assigned
            // code carry '' rather than NULL. The unique index creation would fail with a
            // duplicate-key error if more than one such row exists.
            // Also covers whitespace-only values that may have been loaded via direct data import.
            migrationBuilder.Sql(
                "UPDATE [Products] SET [ShortCode] = NULL WHERE [ShortCode] IS NOT NULL AND LTRIM(RTRIM([ShortCode])) = ''"
            );

            migrationBuilder.CreateIndex(
                name: "IX_Products_ShortCode",
                table: "Products",
                column: "ShortCode",
                unique: true,
                filter: "[ShortCode] IS NOT NULL AND [ShortCode] <> ''"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "IX_Products_ShortCode", table: "Products");

            // Restore NULL ShortCodes to empty string before making the column NOT NULL again.
            migrationBuilder.Sql("UPDATE [Products] SET [ShortCode] = '' WHERE [ShortCode] IS NULL");

            migrationBuilder.AlterColumn<string>(
                name: "ShortCode",
                table: "Products",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "nvarchar(50)",
                oldMaxLength: 50,
                oldNullable: true
            );

            migrationBuilder.CreateIndex(name: "IX_Products_ShortCode", table: "Products", column: "ShortCode");
        }
    }
}
