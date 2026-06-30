using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class RebuildAiStudioCreativeLayer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Pre-production reset: AI Studio never ran in production, so the legacy 32-preset catalog and any dev
            // render rows are disposable. Clear render assets → jobs → presets (FK-safe order) so the new creative
            // layer + 12-preset seeder start from a clean slate. Credit wallet/ledger tables are untouched.
            // (The column rename/drop ops below would otherwise reinterpret old data — e.g. CropSafety→MetalAffinity
            // is an int pun — so wiping first guarantees no stale rows survive with garbage values.)
            migrationBuilder.Sql("DELETE FROM [AiStudioAssets];");
            migrationBuilder.Sql("DELETE FROM [AiStudioJobs];");
            migrationBuilder.Sql("DELETE FROM [AiStudioPresets];");

            migrationBuilder.DropColumn(
                name: "BasePrompt",
                table: "AiStudioPresets");

            migrationBuilder.DropColumn(
                name: "ComposedPrompt",
                table: "AiStudioJobs");

            migrationBuilder.RenameColumn(
                name: "SceneIntent",
                table: "AiStudioPresets",
                newName: "Surface");

            migrationBuilder.RenameColumn(
                name: "NegativePack",
                table: "AiStudioPresets",
                newName: "Avoid");

            migrationBuilder.RenameColumn(
                name: "CropSafety",
                table: "AiStudioPresets",
                newName: "MetalAffinity");

            migrationBuilder.AddColumn<string>(
                name: "Mood",
                table: "AiStudioPresets",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "RecommendedChannels",
                table: "AiStudioPresets",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "[]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Mood",
                table: "AiStudioPresets");

            migrationBuilder.DropColumn(
                name: "RecommendedChannels",
                table: "AiStudioPresets");

            migrationBuilder.RenameColumn(
                name: "Surface",
                table: "AiStudioPresets",
                newName: "SceneIntent");

            migrationBuilder.RenameColumn(
                name: "MetalAffinity",
                table: "AiStudioPresets",
                newName: "CropSafety");

            migrationBuilder.RenameColumn(
                name: "Avoid",
                table: "AiStudioPresets",
                newName: "NegativePack");

            migrationBuilder.AddColumn<string>(
                name: "BasePrompt",
                table: "AiStudioPresets",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "ComposedPrompt",
                table: "AiStudioJobs",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);
        }
    }
}
