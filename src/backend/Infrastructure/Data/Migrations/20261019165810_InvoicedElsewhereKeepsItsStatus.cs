using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class InvoicedElsewhereKeepsItsStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "StatusBeforeElsewhere",
                table: "Invoices",
                type: "int",
                nullable: true);

            // A row already marked kept no note of what it was, and the check below wants one. Its reason says: an
            // unissuable row carries one of the two codes the automatic run records it for (InvoiceAutoIssueRun's
            // AfterOrderFailure), a refused one PayFlex's own code, the never-arrived code or none.
            migrationBuilder.Sql(
                "UPDATE [Invoices] SET [StatusBeforeElsewhere] = CASE WHEN [ErrorCode] IN "
                    + "(N'Invoicing.Invoice.UnsupportedCurrency', N'Invoicing.Invoice.NothingToInvoice') THEN 5 ELSE 4 END "
                    + "WHERE [Status] = 6;");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Invoices_ElsewhereKeepsItsStatus",
                table: "Invoices",
                sql: "([Status] = 6 AND [StatusBeforeElsewhere] IN (4, 5)) OR ([Status] <> 6 AND [StatusBeforeElsewhere] IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Invoices_ElsewhereKeepsItsStatus",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "StatusBeforeElsewhere",
                table: "Invoices");
        }
    }
}
