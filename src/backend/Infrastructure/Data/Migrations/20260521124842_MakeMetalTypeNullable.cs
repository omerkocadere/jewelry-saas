using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class MakeMetalTypeNullable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Make the column nullable first, then null out FixedCost rows.
            // SQL Server cannot SET NULL on a NOT NULL column — AlterColumn must come first.
            migrationBuilder.AlterColumn<int>(
                name: "MetalType",
                table: "Products",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int",
                oldDefaultValue: 0
            );

            // PricingMode = 1 is FixedCost; MetalType was storing the meaningless default 0 (Gold) for these rows.
            migrationBuilder.Sql("UPDATE Products SET MetalType = NULL WHERE PricingMode = 1;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "MetalType",
                table: "Products",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true
            );
        }
    }
}
