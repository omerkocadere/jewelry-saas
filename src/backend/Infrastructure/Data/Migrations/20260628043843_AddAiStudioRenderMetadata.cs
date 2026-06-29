using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddAiStudioRenderMetadata : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Channel",
                table: "AiStudioJobs",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "SeasonalTheme",
                table: "AiStudioJobs",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ShotType",
                table: "AiStudioJobs",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "SourceRecipeAssetId",
                table: "AiStudioJobs",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UserDirection",
                table: "AiStudioJobs",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Channel",
                table: "AiStudioAssets",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ComposedPrompt",
                table: "AiStudioAssets",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "IsFavorite",
                table: "AiStudioAssets",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ModelId",
                table: "AiStudioAssets",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "PresetKeySnapshot",
                table: "AiStudioAssets",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "RecipeJson",
                table: "AiStudioAssets",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<long>(
                name: "Seed",
                table: "AiStudioAssets",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<int>(
                name: "SourceRecipeAssetId",
                table: "AiStudioAssets",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Tier",
                table: "AiStudioAssets",
                type: "int",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Channel",
                table: "AiStudioJobs");

            migrationBuilder.DropColumn(
                name: "SeasonalTheme",
                table: "AiStudioJobs");

            migrationBuilder.DropColumn(
                name: "ShotType",
                table: "AiStudioJobs");

            migrationBuilder.DropColumn(
                name: "SourceRecipeAssetId",
                table: "AiStudioJobs");

            migrationBuilder.DropColumn(
                name: "UserDirection",
                table: "AiStudioJobs");

            migrationBuilder.DropColumn(
                name: "Channel",
                table: "AiStudioAssets");

            migrationBuilder.DropColumn(
                name: "ComposedPrompt",
                table: "AiStudioAssets");

            migrationBuilder.DropColumn(
                name: "IsFavorite",
                table: "AiStudioAssets");

            migrationBuilder.DropColumn(
                name: "ModelId",
                table: "AiStudioAssets");

            migrationBuilder.DropColumn(
                name: "PresetKeySnapshot",
                table: "AiStudioAssets");

            migrationBuilder.DropColumn(
                name: "RecipeJson",
                table: "AiStudioAssets");

            migrationBuilder.DropColumn(
                name: "Seed",
                table: "AiStudioAssets");

            migrationBuilder.DropColumn(
                name: "SourceRecipeAssetId",
                table: "AiStudioAssets");

            migrationBuilder.DropColumn(
                name: "Tier",
                table: "AiStudioAssets");
        }
    }
}
