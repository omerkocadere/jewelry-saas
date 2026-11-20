using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class RetiredStageName : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsActive",
                table: "ProductionStages");

            migrationBuilder.AddColumn<string>(
                name: "RetiredStageName",
                table: "TrackedOrderLines",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RetiredStageName",
                table: "TrackedOrderLines");

            // Up dropped the record of which stages were off, so every stage comes back turned on (the generated
            // defaultValue: false would turn them all off, and the tenant's stages would vanish from every picker).
            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                table: "ProductionStages",
                type: "bit",
                nullable: false,
                defaultValue: true);
        }
    }
}
