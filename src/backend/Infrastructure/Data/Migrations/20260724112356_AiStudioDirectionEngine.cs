using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AiStudioDirectionEngine : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Clean slate (not in prod, spec §17): pre-launch AI Studio renders now carry stale provenance
            // (old scene keys, out-of-range Role-as-Intent values). Wipe jobs/assets/events so the new engine
            // starts clean. The credit ledger (CreditLots/CreditTransactions) is deliberately NOT touched.
            migrationBuilder.Sql(
                "DELETE FROM AiStudioAssetEvents; DELETE FROM AiStudioAssets; DELETE FROM AiStudioJobs;");

            migrationBuilder.DropForeignKey(
                name: "FK_AiStudioJobs_SceneFamilies_SceneFamilyId",
                table: "AiStudioJobs");

            migrationBuilder.DropTable(
                name: "SceneFamilies");

            migrationBuilder.DropIndex(
                name: "IX_AiStudioJobs_SceneFamilyId",
                table: "AiStudioJobs");

            migrationBuilder.DropIndex(
                name: "IX_AiStudioAssetEvents_EventType_SceneKey",
                table: "AiStudioAssetEvents");

            migrationBuilder.DropColumn(
                name: "Mode",
                table: "AiStudioJobs");

            migrationBuilder.DropColumn(
                name: "PinnedRole",
                table: "AiStudioJobs");

            migrationBuilder.DropColumn(
                name: "SceneFamilyId",
                table: "AiStudioJobs");

            migrationBuilder.DropColumn(
                name: "SceneKeySnapshot",
                table: "AiStudioAssets");

            migrationBuilder.DropColumn(
                name: "Lighting",
                table: "AiStudioAssetEvents");

            migrationBuilder.DropColumn(
                name: "Palette",
                table: "AiStudioAssetEvents");

            migrationBuilder.DropColumn(
                name: "Placement",
                table: "AiStudioAssetEvents");

            migrationBuilder.DropColumn(
                name: "Props",
                table: "AiStudioAssetEvents");

            migrationBuilder.DropColumn(
                name: "SceneKey",
                table: "AiStudioAssetEvents");

            migrationBuilder.RenameColumn(
                name: "Role",
                table: "AiStudioAssets",
                newName: "Intent");

            migrationBuilder.RenameColumn(
                name: "Role",
                table: "AiStudioAssetEvents",
                newName: "Intent");

            migrationBuilder.AddColumn<string>(
                name: "CreativeDirectionKey",
                table: "AiStudioJobs",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "CreativeDirectionKey",
                table: "AiStudioAssets",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "CreativeDirectionKey",
                table: "AiStudioAssetEvents",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "CreativeDirections",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Key = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    DisplayName = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    ThumbnailKey = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
                    DirectionSentence = table.Column<string>(type: "nvarchar(1024)", maxLength: 1024, nullable: false),
                    Avoid = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CreativeDirections", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AiStudioAssetEvents_EventType_CreativeDirectionKey",
                table: "AiStudioAssetEvents",
                columns: new[] { "EventType", "CreativeDirectionKey" });

            migrationBuilder.CreateIndex(
                name: "IX_CreativeDirections_Key",
                table: "CreativeDirections",
                column: "Key",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CreativeDirections");

            migrationBuilder.DropIndex(
                name: "IX_AiStudioAssetEvents_EventType_CreativeDirectionKey",
                table: "AiStudioAssetEvents");

            migrationBuilder.DropColumn(
                name: "CreativeDirectionKey",
                table: "AiStudioJobs");

            migrationBuilder.DropColumn(
                name: "CreativeDirectionKey",
                table: "AiStudioAssets");

            migrationBuilder.DropColumn(
                name: "CreativeDirectionKey",
                table: "AiStudioAssetEvents");

            migrationBuilder.RenameColumn(
                name: "Intent",
                table: "AiStudioAssets",
                newName: "Role");

            migrationBuilder.RenameColumn(
                name: "Intent",
                table: "AiStudioAssetEvents",
                newName: "Role");

            migrationBuilder.AddColumn<int>(
                name: "Mode",
                table: "AiStudioJobs",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "PinnedRole",
                table: "AiStudioJobs",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SceneFamilyId",
                table: "AiStudioJobs",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "SceneKeySnapshot",
                table: "AiStudioAssets",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Lighting",
                table: "AiStudioAssetEvents",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Palette",
                table: "AiStudioAssetEvents",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Placement",
                table: "AiStudioAssetEvents",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Props",
                table: "AiStudioAssetEvents",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "SceneKey",
                table: "AiStudioAssetEvents",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "SceneFamilies",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Avoid = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Category = table.Column<int>(type: "int", nullable: false),
                    CompatibleLightModes = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    DisplayName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    Key = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true),
                    PalettePool = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PlacementPool = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PropPool = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    RecommendedChannels = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    SceneSentence = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    ThumbnailKey = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SceneFamilies", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AiStudioJobs_SceneFamilyId",
                table: "AiStudioJobs",
                column: "SceneFamilyId");

            migrationBuilder.CreateIndex(
                name: "IX_AiStudioAssetEvents_EventType_SceneKey",
                table: "AiStudioAssetEvents",
                columns: new[] { "EventType", "SceneKey" });

            migrationBuilder.CreateIndex(
                name: "IX_SceneFamilies_Key",
                table: "SceneFamilies",
                column: "Key",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_AiStudioJobs_SceneFamilies_SceneFamilyId",
                table: "AiStudioJobs",
                column: "SceneFamilyId",
                principalTable: "SceneFamilies",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
