using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class OrderInvoiceHoldAndClosure : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Invoices_TenantId",
                table: "Invoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Invoices_ElsewhereKeepsItsStatus",
                table: "Invoices");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ClosuresCheckedUntil",
                table: "InvoicingSettings",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ChannelClosedAt",
                table: "Invoices",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ChannelClosure",
                table: "Invoices",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ClosureHandledAt",
                table: "Invoices",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ClosureNotifiedAt",
                table: "Invoices",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_TenantId_Mode_UnhandledClosures",
                table: "Invoices",
                columns: new[] { "TenantId", "Mode", "ChannelClosedAt" },
                filter: "[ChannelClosure] IS NOT NULL AND [ClosureHandledAt] IS NULL AND [Status] IN (2, 3)");

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_TenantId_SourceNumber",
                table: "Invoices",
                columns: new[] { "TenantId", "SourceNumber" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Invoices_ElsewhereKeepsItsStatus",
                table: "Invoices",
                sql: "([Status] = 6 AND [StatusBeforeElsewhere] IN (4, 5, 7)) OR ([Status] <> 6 AND [StatusBeforeElsewhere] IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Invoices_TenantId_Mode_UnhandledClosures",
                table: "Invoices");

            migrationBuilder.DropIndex(
                name: "IX_Invoices_TenantId_SourceNumber",
                table: "Invoices");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Invoices_ElsewhereKeepsItsStatus",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "ClosuresCheckedUntil",
                table: "InvoicingSettings");

            migrationBuilder.DropColumn(
                name: "ChannelClosedAt",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "ChannelClosure",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "ClosureHandledAt",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "ClosureNotifiedAt",
                table: "Invoices");

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_TenantId",
                table: "Invoices",
                column: "TenantId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Invoices_ElsewhereKeepsItsStatus",
                table: "Invoices",
                sql: "([Status] = 6 AND [StatusBeforeElsewhere] IN (4, 5)) OR ([Status] <> 6 AND [StatusBeforeElsewhere] IS NULL)");
        }
    }
}
