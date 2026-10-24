using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class OrderChoices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "OrderNoteChoices",
                table: "OrderTrackingSettings",
                type: "nvarchar(max)",
                nullable: false,
                defaultValueSql: "N'[]'");

            migrationBuilder.AddColumn<string>(
                name: "PaymentNoteChoices",
                table: "OrderTrackingSettings",
                type: "nvarchar(max)",
                nullable: false,
                defaultValueSql: "N'[]'");

            migrationBuilder.AddColumn<string>(
                name: "PlatingChoices",
                table: "OrderTrackingSettings",
                type: "nvarchar(max)",
                nullable: false,
                defaultValueSql: "N'[]'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "OrderNoteChoices",
                table: "OrderTrackingSettings");

            migrationBuilder.DropColumn(
                name: "PaymentNoteChoices",
                table: "OrderTrackingSettings");

            migrationBuilder.DropColumn(
                name: "PlatingChoices",
                table: "OrderTrackingSettings");
        }
    }
}
