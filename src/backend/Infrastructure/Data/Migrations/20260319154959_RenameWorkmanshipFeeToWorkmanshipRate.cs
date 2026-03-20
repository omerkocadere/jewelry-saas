using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class RenameWorkmanshipFeeToWorkmanshipRate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "WorkmanshipFee",
                table: "Products",
                newName: "WorkmanshipRate");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "WorkmanshipRate",
                table: "Products",
                newName: "WorkmanshipFee");
        }
    }
}
