using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class SceneCatalogV2 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LightMode",
                table: "AiStudioJobs");

            // CompositionRole.Scale (2) retired — remap persisted dev data to Main (0). The value 2 is never
            // reused (see CompositionRole doc), so no other rows can be misread. Not reversed in Down: which
            // rows were Scale cannot be reconstructed (deliberate, spec §8).
            migrationBuilder.Sql("UPDATE AiStudioAssets SET Role = 0 WHERE Role = 2;");
            migrationBuilder.Sql("UPDATE AiStudioJobs SET PinnedRole = 0 WHERE PinnedRole = 2;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "LightMode",
                table: "AiStudioJobs",
                type: "int",
                nullable: false,
                defaultValue: 0);
        }
    }
}
