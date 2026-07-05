using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class SceneFamilyCategory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Category",
                table: "SceneFamilies",
                type: "int",
                nullable: false,
                defaultValue: 0);

            // Backfill the 26 seeded tiles by their stable keys (SceneCategory: 1 Studio · 2 Premium ·
            // 3 Natural · 4 Context · 5 Seasonal). The insert-only seeder never touches existing rows,
            // so the data fix belongs here. Any tile created outside the seeder after this migration
            // gets its category from the create command; 0 never survives (domain guard).
            migrationBuilder.Sql(
                """
                UPDATE SceneFamilies SET Category = 1 WHERE [Key] IN ('studio-white', 'studio-gradient', 'studio-black', 'color-block', 'pastel');
                UPDATE SceneFamilies SET Category = 2 WHERE [Key] IN ('marble', 'podium', 'velvet', 'silk', 'travertine', 'mirror-black');
                UPDATE SceneFamilies SET Category = 3 WHERE [Key] IN ('wood', 'stone', 'sand', 'greenery', 'flowers', 'botanical', 'water');
                UPDATE SceneFamilies SET Category = 4 WHERE [Key] IN ('gift-box', 'vanity', 'boutique', 'levitation');
                UPDATE SceneFamilies SET Category = 5 WHERE [Key] IN ('valentines', 'winter', 'mothers-day', 'bridal');
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Category",
                table: "SceneFamilies");
        }
    }
}
