using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class StageColor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // A stage's tag was green when it was marked ready to ship and orange otherwise (StageColor.Green = 2,
            // Orange = 1): the colour each one wears now is the one it wore, and the flag goes once nothing is lost.
            migrationBuilder.AddColumn<int>(
                name: "Color",
                table: "ProductionStages",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.Sql("UPDATE [ProductionStages] SET [Color] = 2 WHERE [IsReadyToShip] = 1");

            migrationBuilder.DropColumn(
                name: "IsReadyToShip",
                table: "ProductionStages");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsReadyToShip",
                table: "ProductionStages",
                type: "bit",
                nullable: false,
                defaultValue: false);

            // Only green was ever "ready to ship"; the other colours go back to the plain stage they were.
            migrationBuilder.Sql("UPDATE [ProductionStages] SET [IsReadyToShip] = 1 WHERE [Color] = 2");

            migrationBuilder.DropColumn(
                name: "Color",
                table: "ProductionStages");
        }
    }
}
