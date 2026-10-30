using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class OrderCallBackNote : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CallBackNote",
                table: "TrackedOrders",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_TrackedOrders_CallBackNote",
                table: "TrackedOrders",
                sql: "[CallBackNote] IS NULL OR ([CallBackOn] IS NOT NULL AND [CallBackNote] <> N'')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_TrackedOrders_CallBackNote",
                table: "TrackedOrders");

            migrationBuilder.DropColumn(
                name: "CallBackNote",
                table: "TrackedOrders");
        }
    }
}
