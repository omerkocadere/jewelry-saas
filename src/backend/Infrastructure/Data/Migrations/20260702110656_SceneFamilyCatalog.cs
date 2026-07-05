using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class SceneFamilyCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // AI Studio has never shipped: existing dev/test job & asset rows reference the retired preset
            // catalog and cannot be mapped onto the new scene catalog (the renamed SceneFamilyId would point
            // at rows that no longer exist, so the new FK could not be created). Wipe them. The credit ledger
            // is untouched — it correlates to jobs by reference string, not FK.
            migrationBuilder.Sql("DELETE FROM [AiStudioAssets];");
            migrationBuilder.Sql("DELETE FROM [AiStudioJobs];");

            migrationBuilder.DropForeignKey(
                name: "FK_AiStudioJobs_AiStudioPresets_PresetId",
                table: "AiStudioJobs");

            migrationBuilder.DropTable(
                name: "AiStudioPresets");

            migrationBuilder.DropColumn(
                name: "SeasonalTheme",
                table: "AiStudioJobs");

            migrationBuilder.RenameColumn(
                name: "PresetId",
                table: "AiStudioJobs",
                newName: "SceneFamilyId");

            migrationBuilder.RenameIndex(
                name: "IX_AiStudioJobs_PresetId",
                table: "AiStudioJobs",
                newName: "IX_AiStudioJobs_SceneFamilyId");

            migrationBuilder.RenameColumn(
                name: "PresetKeySnapshot",
                table: "AiStudioAssets",
                newName: "SceneKeySnapshot");

            migrationBuilder.AddColumn<int>(
                name: "LightMode",
                table: "AiStudioJobs",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "SceneFamilies",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Key = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    DisplayName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    ThumbnailKey = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
                    SceneSentence = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    PropPool = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PalettePool = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Avoid = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    RecommendedChannels = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CompatibleLightModes = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SceneFamilies", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_SceneFamilies_Key",
                table: "SceneFamilies",
                column: "Key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SceneFamilies_SortOrder",
                table: "SceneFamilies",
                column: "SortOrder");

            migrationBuilder.AddForeignKey(
                name: "FK_AiStudioJobs_SceneFamilies_SceneFamilyId",
                table: "AiStudioJobs",
                column: "SceneFamilyId",
                principalTable: "SceneFamilies",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Mirror of Up: scene-based jobs cannot be mapped back onto the preset catalog.
            migrationBuilder.Sql("DELETE FROM [AiStudioAssets];");
            migrationBuilder.Sql("DELETE FROM [AiStudioJobs];");

            migrationBuilder.DropForeignKey(
                name: "FK_AiStudioJobs_SceneFamilies_SceneFamilyId",
                table: "AiStudioJobs");

            migrationBuilder.DropTable(
                name: "SceneFamilies");

            migrationBuilder.DropColumn(
                name: "LightMode",
                table: "AiStudioJobs");

            migrationBuilder.RenameColumn(
                name: "SceneFamilyId",
                table: "AiStudioJobs",
                newName: "PresetId");

            migrationBuilder.RenameIndex(
                name: "IX_AiStudioJobs_SceneFamilyId",
                table: "AiStudioJobs",
                newName: "IX_AiStudioJobs_PresetId");

            migrationBuilder.RenameColumn(
                name: "SceneKeySnapshot",
                table: "AiStudioAssets",
                newName: "PresetKeySnapshot");

            migrationBuilder.AddColumn<int>(
                name: "SeasonalTheme",
                table: "AiStudioJobs",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AiStudioPresets",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Avoid = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    DisplayName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Group = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    Key = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true),
                    Lighting = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Mood = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    RecommendedChannels = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    Surface = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    ThumbnailKey = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AiStudioPresets", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AiStudioPresets_Group_SortOrder",
                table: "AiStudioPresets",
                columns: new[] { "Group", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_AiStudioPresets_Key",
                table: "AiStudioPresets",
                column: "Key",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_AiStudioJobs_AiStudioPresets_PresetId",
                table: "AiStudioJobs",
                column: "PresetId",
                principalTable: "AiStudioPresets",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
