using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class SoftDeleteAiStudioAssets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DeletedAt",
                table: "AiStudioAssets",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DeletedBy",
                table: "AiStudioAssets",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsDeleted",
                table: "AiStudioAssets",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_AiStudioAssets_IsDeleted",
                table: "AiStudioAssets",
                column: "IsDeleted");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AiStudioAssets_IsDeleted",
                table: "AiStudioAssets");

            migrationBuilder.DropColumn(
                name: "DeletedAt",
                table: "AiStudioAssets");

            migrationBuilder.DropColumn(
                name: "DeletedBy",
                table: "AiStudioAssets");

            migrationBuilder.DropColumn(
                name: "IsDeleted",
                table: "AiStudioAssets");
        }
    }
}
