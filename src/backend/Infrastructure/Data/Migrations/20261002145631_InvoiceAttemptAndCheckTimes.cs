using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class InvoiceAttemptAndCheckTimes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AttemptedAt",
                table: "OrderInvoices",
                type: "datetimeoffset",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            // An attempt already made began when its row last changed — what the run read as its start until now.
            migrationBuilder.Sql("UPDATE [OrderInvoices] SET [AttemptedAt] = COALESCE([LastModified], [Created]);");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CheckedAt",
                table: "OrderInvoices",
                type: "datetimeoffset",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AttemptedAt",
                table: "OrderInvoices");

            migrationBuilder.DropColumn(
                name: "CheckedAt",
                table: "OrderInvoices");
        }
    }
}
