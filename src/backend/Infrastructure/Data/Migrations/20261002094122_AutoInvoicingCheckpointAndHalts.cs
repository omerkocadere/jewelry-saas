using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AutoInvoicingCheckpointAndHalts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "ErrorCode",
                table: "OrderInvoices",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(32)",
                oldMaxLength: 32,
                oldNullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AutoIssueCheckedUntil",
                table: "InvoicingSettings",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AutoIssueHalt",
                table: "InvoicingSettings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AutoIssueHaltedAt",
                table: "InvoicingSettings",
                type: "datetimeoffset",
                nullable: true);

            // A shop already invoicing automatically has looked at everything since it switched it on.
            migrationBuilder.Sql(
                "UPDATE [InvoicingSettings] SET [AutoIssueCheckedUntil] = [AutoIssueSince] WHERE [AutoIssueEnabled] = 1;"
            );

            migrationBuilder.CreateIndex(
                name: "IX_OrderInvoices_TenantId_Mode_Created",
                table: "OrderInvoices",
                columns: new[] { "TenantId", "Mode", "Created" },
                filter: "[Status] IN (4, 5)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OrderInvoices_TenantId_Mode_Created",
                table: "OrderInvoices");

            migrationBuilder.DropColumn(
                name: "AutoIssueCheckedUntil",
                table: "InvoicingSettings");

            migrationBuilder.DropColumn(
                name: "AutoIssueHalt",
                table: "InvoicingSettings");

            migrationBuilder.DropColumn(
                name: "AutoIssueHaltedAt",
                table: "InvoicingSettings");

            migrationBuilder.AlterColumn<string>(
                name: "ErrorCode",
                table: "OrderInvoices",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(64)",
                oldMaxLength: 64,
                oldNullable: true);
        }
    }
}
