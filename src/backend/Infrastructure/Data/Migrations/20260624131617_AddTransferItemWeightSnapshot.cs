using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTransferItemWeightSnapshot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "GrossWeight",
                table: "TransferRequestItems",
                type: "decimal(9,2)",
                precision: 9,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "NetWeight",
                table: "TransferRequestItems",
                type: "decimal(9,2)",
                precision: 9,
                scale: 2,
                nullable: true);

            // Backfill existing items with the current product weights — the best available value
            // since we have no historical weight to recover. Joins Products directly (raw SQL bypasses
            // the soft-delete filter), so items pointing at trashed products are still populated.
            migrationBuilder.Sql(
                """
                UPDATE i
                SET i.GrossWeight = p.GrossWeight,
                    i.NetWeight = p.NetWeight
                FROM TransferRequestItems i
                INNER JOIN Products p ON p.Id = i.ProductId;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GrossWeight",
                table: "TransferRequestItems");

            migrationBuilder.DropColumn(
                name: "NetWeight",
                table: "TransferRequestItems");
        }
    }
}
