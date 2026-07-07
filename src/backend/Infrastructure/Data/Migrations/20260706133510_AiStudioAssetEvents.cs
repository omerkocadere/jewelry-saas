using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AiStudioAssetEvents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AiStudioAssetEvents",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    AssetId = table.Column<int>(type: "int", nullable: false),
                    JobId = table.Column<int>(type: "int", nullable: false),
                    EventType = table.Column<int>(type: "int", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    SceneKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Role = table.Column<int>(type: "int", nullable: false),
                    Channel = table.Column<int>(type: "int", nullable: false),
                    JewelryType = table.Column<int>(type: "int", nullable: false),
                    Placement = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Palette = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Props = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Lighting = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AiStudioAssetEvents", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AiStudioAssetEvents_EventType_SceneKey",
                table: "AiStudioAssetEvents",
                columns: new[] { "EventType", "SceneKey" });

            migrationBuilder.CreateIndex(
                name: "IX_AiStudioAssetEvents_OccurredAt",
                table: "AiStudioAssetEvents",
                column: "OccurredAt");

            migrationBuilder.CreateIndex(
                name: "IX_AiStudioAssetEvents_TenantId",
                table: "AiStudioAssetEvents",
                column: "TenantId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AiStudioAssetEvents");
        }
    }
}
