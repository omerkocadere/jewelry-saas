using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddOrphanedS3ImageTable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "OrphanedS3Images",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ImageKey = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ProductId = table.Column<int>(type: "int", nullable: false),
                    ErrorCode = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ErrorMessage = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    RetryCount = table.Column<int>(type: "int", nullable: false),
                    LastRetryAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    IsProcessed = table.Column<bool>(type: "bit", nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrphanedS3Images", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OrphanedS3Images_ImageKey",
                table: "OrphanedS3Images",
                column: "ImageKey");

            migrationBuilder.CreateIndex(
                name: "IX_OrphanedS3Images_IsProcessed_Unprocessed",
                table: "OrphanedS3Images",
                column: "IsProcessed",
                filter: "IsProcessed = 0");

            migrationBuilder.CreateIndex(
                name: "IX_OrphanedS3Images_ProductId",
                table: "OrphanedS3Images",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_OrphanedS3Images_RetryQueue",
                table: "OrphanedS3Images",
                columns: new[] { "IsProcessed", "RetryCount" },
                filter: "IsProcessed = 0 AND RetryCount < 5");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OrphanedS3Images");
        }
    }
}
