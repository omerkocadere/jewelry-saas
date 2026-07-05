using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AiStudioBrainV2 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "ShotType",
                table: "AiStudioJobs",
                newName: "Mode");

            migrationBuilder.RenameColumn(
                name: "Framing",
                table: "AiStudioAssets",
                newName: "Role");

            migrationBuilder.AddColumn<int>(
                name: "JewelryType",
                table: "AiStudioJobs",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "PinnedRole",
                table: "AiStudioJobs",
                type: "int",
                nullable: true);

            // Value remap — EF's column rename reuses the old ints, but the enums changed meaning.
            // Jobs: the renamed ShotType→Mode column still holds shot-type values (Auto=0, Hero=1, FlatLay=2,
            // Macro=3, Floating=4). Carry a pinned shot over to the nearest CompositionRole on the new PinnedRole
            // column (Hero→Main=0, Macro→Detail=1, FlatLay/Floating→Styled=3; Auto→NULL = spread), then reset
            // Mode to its actual default (Explore=0) for every existing row.
            migrationBuilder.Sql(
                """
                UPDATE [AiStudioJobs] SET
                    [PinnedRole] = CASE [Mode] WHEN 1 THEN 0 WHEN 2 THEN 3 WHEN 3 THEN 1 WHEN 4 THEN 3 END,
                    [Mode] = 0;
                """
            );

            // Assets: the renamed Framing→Role column holds framing values (Hero=0, FlatLay=1, Macro=2,
            // Floating=3). Remap to roles: Hero→Main=0 (no-op), FlatLay→Styled=3, Macro→Detail=1, Floating→Styled=3.
            migrationBuilder.Sql(
                """
                UPDATE [AiStudioAssets]
                SET [Role] = CASE [Role] WHEN 1 THEN 3 WHEN 2 THEN 1 WHEN 3 THEN 3 ELSE [Role] END
                WHERE [Role] IS NOT NULL;
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Lossy best-effort reverse of the role remap: Main→Hero(1), Detail→Macro(3), Scale→Hero(1),
            // Styled→Floating(4) on jobs; on assets Detail→Macro(2), Styled→Floating(3), Scale→Hero(0).
            migrationBuilder.Sql(
                """
                UPDATE [AiStudioJobs] SET
                    [Mode] = CASE [PinnedRole] WHEN 0 THEN 1 WHEN 1 THEN 3 WHEN 2 THEN 1 WHEN 3 THEN 4 ELSE 0 END;
                """
            );
            migrationBuilder.Sql(
                """
                UPDATE [AiStudioAssets]
                SET [Role] = CASE [Role] WHEN 1 THEN 2 WHEN 2 THEN 0 WHEN 3 THEN 3 ELSE [Role] END
                WHERE [Role] IS NOT NULL;
                """
            );

            migrationBuilder.DropColumn(
                name: "JewelryType",
                table: "AiStudioJobs");

            migrationBuilder.DropColumn(
                name: "PinnedRole",
                table: "AiStudioJobs");

            migrationBuilder.RenameColumn(
                name: "Mode",
                table: "AiStudioJobs",
                newName: "ShotType");

            migrationBuilder.RenameColumn(
                name: "Role",
                table: "AiStudioAssets",
                newName: "Framing");
        }
    }
}
