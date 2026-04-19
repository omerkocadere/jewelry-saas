using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class UseEnumsInInventorySnapshot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Intentionally empty: enum values in InventoryStockProductSnapshots (MetalType, Purity)
            // already store as INT in SQL Server — no schema change is required.
            // This migration exists to advance the EF Core snapshot to the updated C# enum types.
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Intentionally empty: no schema was changed in Up, so nothing to reverse.
        }
    }
}
