using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class UnresolvedOrderInvoicesByAttempt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Invoices_TenantId_Mode_Created",
                table: "Invoices");

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_TenantId_Mode_AttemptedAt",
                table: "Invoices",
                columns: new[] { "TenantId", "Mode", "AttemptedAt" },
                filter: "[Status] IN (4, 5) AND [ExternalOrderId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Invoices_TenantId_Mode_AttemptedAt",
                table: "Invoices");

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_TenantId_Mode_Created",
                table: "Invoices",
                columns: new[] { "TenantId", "Mode", "Created" },
                filter: "[Status] IN (4, 5) AND [ExternalOrderId] IS NOT NULL");
        }
    }
}
