using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AiStudioInspirationSortOrder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "SortOrder",
                table: "AiStudioInspirations",
                type: "int",
                nullable: false,
                defaultValue: 0);

            // Every existing row would otherwise sit at 0 together, and a curation screen ordered by SortOrder
            // would open as one undifferentiated tie. Seeded from Created DESC so the list keeps the order the
            // curator already knows (newest first, which is what this screen sorted by before this column) and
            // so position 1 is the most recent promotion -- exactly where promotion writes from now on.
            migrationBuilder.Sql(
                """
                WITH ordered AS (
                    SELECT Id, ROW_NUMBER() OVER (ORDER BY Created DESC, Id DESC) AS rn
                    FROM AiStudioInspirations
                    WHERE IsDeleted = 0
                )
                UPDATE i SET i.SortOrder = o.rn
                FROM AiStudioInspirations i
                INNER JOIN ordered o ON o.Id = i.Id;
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SortOrder",
                table: "AiStudioInspirations");
        }
    }
}
