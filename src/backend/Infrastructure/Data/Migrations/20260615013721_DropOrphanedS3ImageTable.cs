using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class DropOrphanedS3ImageTable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OrphanedS3Images");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "OrphanedS3Images",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    ErrorCode = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ErrorMessage = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    ImageKey = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    IsProcessed = table.Column<bool>(type: "bit", nullable: false),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true),
                    LastRetryAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ProductId = table.Column<int>(type: "int", nullable: false),
                    RetryCount = table.Column<int>(type: "int", nullable: false)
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
                name: "IX_OrphanedS3Images_IsProcessed",
                table: "OrphanedS3Images",
                column: "IsProcessed",
                filter: "IsProcessed = 0");

            migrationBuilder.CreateIndex(
                name: "IX_OrphanedS3Images_IsProcessed_RetryCount",
                table: "OrphanedS3Images",
                columns: new[] { "IsProcessed", "RetryCount" },
                filter: "IsProcessed = 0 AND RetryCount < 5");

            migrationBuilder.CreateIndex(
                name: "IX_OrphanedS3Images_ProductId",
                table: "OrphanedS3Images",
                column: "ProductId");
        }
    }
}
