using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate2 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameIndex(
                name: "IX_OrphanedS3Images_RetryQueue",
                table: "OrphanedS3Images",
                newName: "IX_OrphanedS3Images_IsProcessed_RetryCount");

            migrationBuilder.RenameIndex(
                name: "IX_OrphanedS3Images_IsProcessed_Unprocessed",
                table: "OrphanedS3Images",
                newName: "IX_OrphanedS3Images_IsProcessed");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameIndex(
                name: "IX_OrphanedS3Images_IsProcessed_RetryCount",
                table: "OrphanedS3Images",
                newName: "IX_OrphanedS3Images_RetryQueue");

            migrationBuilder.RenameIndex(
                name: "IX_OrphanedS3Images_IsProcessed",
                table: "OrphanedS3Images",
                newName: "IX_OrphanedS3Images_IsProcessed_Unprocessed");
        }
    }
}
