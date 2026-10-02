using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class InvoiceSentThroughInstitution : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "PayFlexInstitutionId",
                table: "OrderInvoices",
                type: "bigint",
                nullable: true);

            // An attempt already sent went out through the shop's account for its environment (PayFlexTest = 2 sends to
            // the Test environment = 1, PayFlexLive = 3 to Live = 2); one never sent — the demo, an unissuable order — has none.
            migrationBuilder.Sql(
                """
                UPDATE i SET i.[PayFlexInstitutionId] = s.[PayFlexInstitutionId]
                FROM [OrderInvoices] i
                JOIN [InvoicingSettings] s ON s.[TenantId] = i.[TenantId]
                WHERE i.[Mode] IN (2, 3) AND i.[Status] <> 5 AND s.[PayFlexEnvironment] = i.[Mode] - 1;
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PayFlexInstitutionId",
                table: "OrderInvoices");
        }
    }
}
