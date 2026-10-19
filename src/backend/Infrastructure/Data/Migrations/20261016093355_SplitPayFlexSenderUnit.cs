using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class SplitPayFlexSenderUnit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "SenderAlias",
                table: "InvoicingSettings",
                newName: "EInvoiceSenderAlias");

            migrationBuilder.AddColumn<string>(
                name: "EArchiveSenderAlias",
                table: "InvoicingSettings",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            // A saved account must have both units: EF reads a null one as no account at all. Until now every e-Arşiv
            // invoice went out under "earchive", whatever the account — so that is what an account already saved has.
            migrationBuilder.Sql(
                "UPDATE [InvoicingSettings] SET [EArchiveSenderAlias] = N'earchive' "
                    + "WHERE [PayFlexEnvironment] IS NOT NULL AND [EArchiveSenderAlias] IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EArchiveSenderAlias",
                table: "InvoicingSettings");

            migrationBuilder.RenameColumn(
                name: "EInvoiceSenderAlias",
                table: "InvoicingSettings",
                newName: "SenderAlias");
        }
    }
}
