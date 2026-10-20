using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class InvoiceNumberSearch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "InvoiceNumberReversed",
                table: "Invoices",
                type: "nvarchar(32)",
                maxLength: 32,
                nullable: true,
                computedColumnSql: "REVERSE([InvoiceNumber])",
                stored: true);

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_TenantId_InvoiceNumberReversed",
                table: "Invoices",
                columns: new[] { "TenantId", "InvoiceNumberReversed" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Invoices_TenantId_InvoiceNumberReversed",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "InvoiceNumberReversed",
                table: "Invoices");
        }
    }
}
