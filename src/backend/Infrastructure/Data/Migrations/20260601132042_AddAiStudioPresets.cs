using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddAiStudioPresets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ComposedPrompt",
                table: "AiStudioJobs",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PresetId",
                table: "AiStudioJobs",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "AiStudioPresets",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Key = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    DisplayName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Group = table.Column<int>(type: "int", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    ThumbnailKey = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
                    SceneIntent = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Lighting = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    CropSafety = table.Column<int>(type: "int", nullable: false),
                    ConsistencyWeight = table.Column<decimal>(type: "decimal(3,2)", precision: 3, scale: 2, nullable: false),
                    NegativePack = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    BasePrompt = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AiStudioPresets", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AiStudioJobs_PresetId",
                table: "AiStudioJobs",
                column: "PresetId");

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

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AiStudioJobs_AiStudioPresets_PresetId",
                table: "AiStudioJobs");

            migrationBuilder.DropTable(
                name: "AiStudioPresets");

            migrationBuilder.DropIndex(
                name: "IX_AiStudioJobs_PresetId",
                table: "AiStudioJobs");

            migrationBuilder.DropColumn(
                name: "ComposedPrompt",
                table: "AiStudioJobs");

            migrationBuilder.DropColumn(
                name: "PresetId",
                table: "AiStudioJobs");
        }
    }
}
