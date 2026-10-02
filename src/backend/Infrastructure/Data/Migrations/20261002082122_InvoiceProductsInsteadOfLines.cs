using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class InvoiceProductsInsteadOfLines : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "Lines",
                table: "OrderInvoices",
                newName: "Items");

            // The invoice's lines are now its gold and its workmanship, split from the figures on every read; the JSON keeps
            // only what the note names — each product and its quantity. The money each old line carried goes with it.
            migrationBuilder.Sql(
                """
                UPDATE [OrderInvoices]
                SET [Items] = COALESCE(
                    (SELECT j.[Name], j.[Quantity]
                     FROM OPENJSON([Items]) WITH ([Name] nvarchar(max) '$.Name', [Quantity] decimal(18, 4) '$.Quantity') AS j
                     FOR JSON PATH),
                    N'[]');
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Back to one line per invoice carrying all its figures: the per-product split is gone and is not made up.
            migrationBuilder.Sql(
                """
                UPDATE [OrderInvoices]
                SET [Items] = (
                    SELECT COALESCE(JSON_VALUE([Items], '$[0].Name'), CONCAT(N'Sipariş #', [OrderNumber])) AS [Name],
                           CAST(1 AS decimal(18, 4)) AS [Quantity],
                           [Total] AS [Gross],
                           [SpecialBase] + [VatAmount] AS [LaborGross],
                           [SpecialBase] AS [SpecialBase],
                           [VatAmount] AS [Vat]
                    FOR JSON PATH);
                """
            );

            migrationBuilder.RenameColumn(
                name: "Items",
                table: "OrderInvoices",
                newName: "Lines");
        }
    }
}
