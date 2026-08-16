using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AiStudioInspirationGallery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "SourceInspirationId",
                table: "AiStudioJobs",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AiStudioInspirations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AssetKey = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: false),
                    SourceTenantId = table.Column<int>(type: "int", nullable: false),
                    SourceAssetId = table.Column<int>(type: "int", nullable: true),
                    CreativeDirectionKey = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    RecipeJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ComposedPrompt = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    ModelId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    Seed = table.Column<long>(type: "bigint", nullable: false),
                    Channel = table.Column<int>(type: "int", nullable: false),
                    Tier = table.Column<int>(type: "int", nullable: false),
                    JewelryType = table.Column<int>(type: "int", nullable: false),
                    Angle = table.Column<int>(type: "int", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    Note = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    UseCount = table.Column<int>(type: "int", nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    DeletedBy = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AiStudioInspirations", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AiStudioInspirationFavorites",
                columns: table => new
                {
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    InspirationId = table.Column<int>(type: "int", nullable: false),
                    FavoritedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AiStudioInspirationFavorites", x => new { x.TenantId, x.InspirationId });
                    table.ForeignKey(
                        name: "FK_AiStudioInspirationFavorites_AiStudioInspirations_InspirationId",
                        column: x => x.InspirationId,
                        principalTable: "AiStudioInspirations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AiStudioInspirationFavorites_InspirationId",
                table: "AiStudioInspirationFavorites",
                column: "InspirationId");

            migrationBuilder.CreateIndex(
                name: "IX_AiStudioInspirationFavorites_TenantId",
                table: "AiStudioInspirationFavorites",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_AiStudioInspirations_IsActive_CreativeDirectionKey_UseCount",
                table: "AiStudioInspirations",
                columns: new[] { "IsActive", "CreativeDirectionKey", "UseCount" },
                descending: new[] { false, false, true });

            migrationBuilder.CreateIndex(
                name: "IX_AiStudioInspirations_IsDeleted",
                table: "AiStudioInspirations",
                column: "IsDeleted");

            migrationBuilder.CreateIndex(
                name: "IX_AiStudioInspirations_SourceAssetId",
                table: "AiStudioInspirations",
                column: "SourceAssetId",
                unique: true,
                filter: "[SourceAssetId] IS NOT NULL AND [IsDeleted] = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AiStudioInspirationFavorites");

            migrationBuilder.DropTable(
                name: "AiStudioInspirations");

            migrationBuilder.DropColumn(
                name: "SourceInspirationId",
                table: "AiStudioJobs");
        }
    }
}
