using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AutoIssueSwitchedOnAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AutoIssueSwitchedOnAt",
                table: "InvoicingSettings",
                type: "datetimeoffset",
                nullable: true);

            // Until now the run always started at the switch, so where it is on, its start is when it was switched on.
            migrationBuilder.Sql(
                "UPDATE [InvoicingSettings] SET [AutoIssueSwitchedOnAt] = [AutoIssueSince] WHERE [AutoIssueEnabled] = 1;"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AutoIssueSwitchedOnAt",
                table: "InvoicingSettings");
        }
    }
}
