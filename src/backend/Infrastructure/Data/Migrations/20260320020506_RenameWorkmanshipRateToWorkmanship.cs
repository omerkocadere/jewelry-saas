using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RenameWorkmanshipRateToWorkmanship : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "WorkmanshipRate",
                table: "Products",
                newName: "Workmanship");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "Workmanship",
                table: "Products",
                newName: "WorkmanshipRate");
        }
    }
}
