using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class OrderSearchScopes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SearchKey",
                table: "TrackedOrders");

            migrationBuilder.AddColumn<string>(
                name: "CustomerSearchKey",
                table: "TrackedOrders",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "",
                collation: "Latin1_General_100_BIN2");

            migrationBuilder.AddColumn<string>(
                name: "NumberSearchKey",
                table: "TrackedOrders",
                type: "nvarchar(228)",
                maxLength: 228,
                nullable: false,
                defaultValue: "",
                collation: "Latin1_General_100_BIN2");

            migrationBuilder.AddColumn<string>(
                name: "PhoneSearchKey",
                table: "TrackedOrders",
                type: "nvarchar(61)",
                maxLength: 61,
                nullable: false,
                defaultValue: "",
                collation: "Latin1_General_100_BIN2");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CustomerSearchKey",
                table: "TrackedOrders");

            migrationBuilder.DropColumn(
                name: "NumberSearchKey",
                table: "TrackedOrders");

            migrationBuilder.DropColumn(
                name: "PhoneSearchKey",
                table: "TrackedOrders");

            migrationBuilder.AddColumn<string>(
                name: "SearchKey",
                table: "TrackedOrders",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "",
                collation: "Latin1_General_100_BIN2");
        }
    }
}
