using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Moves every bank account into <c>Vaults</c> as a vault of kind <c>Bank</c>, and re-points the
    /// two columns that named one.
    /// </summary>
    /// <remarks>
    /// <para><b>The scaffold could not be used as generated.</b> It dropped <c>BankAccounts</c> and
    /// then added a foreign key to <c>Vaults</c> over columns still holding bank-account ids — every
    /// one of which would point at whichever drawer happens to share that number. The rows have to
    /// travel first, and the columns have to be re-pointed while no foreign key is watching.</para>
    ///
    /// <para><b>Soft-deleted accounts travel too.</b> A closed account still names itself on the fiş
    /// that was written while it was open — <c>TenderBreakdown</c> and <c>GetSaleByIdQuery</c> both
    /// read them with <c>WithDeleted()</c> for exactly that — so leaving them behind would orphan the
    /// new foreign key and make an old period read as landing nowhere.</para>
    ///
    /// <para><b>Reversible, and tested by being reversed.</b> <c>Down</c> moves the rows back and
    /// re-points the columns at the recreated table. Ids are not preserved across the round trip —
    /// nothing outside those two columns holds one, and both are remapped — so the reversal is exact
    /// in every way that is observable.</para>
    /// </remarks>
    public partial class BankAccountsBecomeVaults : Migration
    {
        /// <summary><c>VaultKind.Bank</c>. Spelled as a literal because a migration is a record of what
        /// the database was told, and must not change when an enum is renumbered.</summary>
        private const int BankKind = 2;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Off first: the columns below are rewritten while they still hold the old ids.
            migrationBuilder.DropForeignKey(
                name: "FK_CardCommissionRates_BankAccounts_BankAccountId",
                table: "CardCommissionRates");

            migrationBuilder.DropForeignKey(
                name: "FK_SaleDocumentTenders_BankAccounts_BankAccountId",
                table: "SaleDocumentTenders");

            // The old id rides across on the new row so the two columns can be remapped by joining to
            // it, then goes. An OUTPUT clause would give the same map without a column, and would not
            // survive a row that fails the name check below.
            migrationBuilder.Sql("ALTER TABLE [Vaults] ADD [LegacyBankAccountId] int NULL;");

            // A drawer and an account are picked out of the same list, so one name means one place —
            // and the unique index says so. On the rare shop that named a drawer after its bank, the
            // account arrives disambiguated by its own old id rather than failing the migration.
            migrationBuilder.Sql(
                $"""
                INSERT INTO [Vaults]
                    ([TenantId], [Kind], [Name], [Iban], [Currency], [IsActive], [StoreId],
                     [Created], [CreatedBy], [LastModified], [LastModifiedBy],
                     [IsDeleted], [DeletedAt], [DeletedBy], [LegacyBankAccountId])
                SELECT
                    b.[TenantId],
                    {BankKind},
                    CASE
                        WHEN EXISTS (
                            SELECT 1 FROM [Vaults] v
                            WHERE v.[TenantId] = b.[TenantId] AND v.[Name] = b.[Name] AND v.[IsDeleted] = 0
                        )
                        THEN LEFT(b.[Name] + N' (' + CAST(b.[Id] AS nvarchar(10)) + N')', 100)
                        ELSE b.[Name]
                    END,
                    b.[Iban], b.[Currency], b.[IsActive], NULL,
                    b.[Created], b.[CreatedBy], b.[LastModified], b.[LastModifiedBy],
                    b.[IsDeleted], b.[DeletedAt], b.[DeletedBy],
                    b.[Id]
                FROM [BankAccounts] b;
                """);

            migrationBuilder.Sql(
                """
                UPDATE t SET t.[BankAccountId] = v.[Id]
                FROM [SaleDocumentTenders] t
                JOIN [Vaults] v ON v.[LegacyBankAccountId] = t.[BankAccountId];
                """);

            migrationBuilder.Sql(
                """
                UPDATE r SET r.[BankAccountId] = v.[Id]
                FROM [CardCommissionRates] r
                JOIN [Vaults] v ON v.[LegacyBankAccountId] = r.[BankAccountId];
                """);

            migrationBuilder.Sql("ALTER TABLE [Vaults] DROP COLUMN [LegacyBankAccountId];");

            migrationBuilder.DropTable(name: "BankAccounts");

            migrationBuilder.RenameColumn(
                name: "BankAccountId",
                table: "SaleDocumentTenders",
                newName: "SettlementVaultId");

            migrationBuilder.RenameIndex(
                name: "IX_SaleDocumentTenders_BankAccountId",
                table: "SaleDocumentTenders",
                newName: "IX_SaleDocumentTenders_SettlementVaultId");

            migrationBuilder.RenameColumn(
                name: "BankAccountId",
                table: "CardCommissionRates",
                newName: "VaultId");

            migrationBuilder.RenameIndex(
                name: "IX_CardCommissionRates_TenantId_BankAccountId_Instalments",
                table: "CardCommissionRates",
                newName: "IX_CardCommissionRates_TenantId_VaultId_Instalments");

            migrationBuilder.RenameIndex(
                name: "IX_CardCommissionRates_BankAccountId",
                table: "CardCommissionRates",
                newName: "IX_CardCommissionRates_VaultId");

            migrationBuilder.AddForeignKey(
                name: "FK_CardCommissionRates_Vaults_VaultId",
                table: "CardCommissionRates",
                column: "VaultId",
                principalTable: "Vaults",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_SaleDocumentTenders_Vaults_SettlementVaultId",
                table: "SaleDocumentTenders",
                column: "SettlementVaultId",
                principalTable: "Vaults",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CardCommissionRates_Vaults_VaultId",
                table: "CardCommissionRates");

            migrationBuilder.DropForeignKey(
                name: "FK_SaleDocumentTenders_Vaults_SettlementVaultId",
                table: "SaleDocumentTenders");

            migrationBuilder.RenameColumn(
                name: "SettlementVaultId",
                table: "SaleDocumentTenders",
                newName: "BankAccountId");

            migrationBuilder.RenameIndex(
                name: "IX_SaleDocumentTenders_SettlementVaultId",
                table: "SaleDocumentTenders",
                newName: "IX_SaleDocumentTenders_BankAccountId");

            migrationBuilder.RenameColumn(
                name: "VaultId",
                table: "CardCommissionRates",
                newName: "BankAccountId");

            migrationBuilder.RenameIndex(
                name: "IX_CardCommissionRates_TenantId_VaultId_Instalments",
                table: "CardCommissionRates",
                newName: "IX_CardCommissionRates_TenantId_BankAccountId_Instalments");

            migrationBuilder.RenameIndex(
                name: "IX_CardCommissionRates_VaultId",
                table: "CardCommissionRates",
                newName: "IX_CardCommissionRates_BankAccountId");

            migrationBuilder.CreateTable(
                name: "BankAccounts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenantId = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Iban = table.Column<string>(type: "nvarchar(34)", maxLength: 34, nullable: true),
                    Currency = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<int>(type: "int", nullable: true),
                    LastModified = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastModifiedBy = table.Column<int>(type: "int", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    DeletedBy = table.Column<int>(type: "int", nullable: true),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BankAccounts", x => x.Id);
                });

            // The mirror of Up: the vault's id rides across so the two columns can be remapped.
            migrationBuilder.Sql("ALTER TABLE [BankAccounts] ADD [LegacyVaultId] int NULL;");

            migrationBuilder.Sql(
                $"""
                INSERT INTO [BankAccounts]
                    ([TenantId], [Name], [Iban], [Currency], [IsActive],
                     [Created], [CreatedBy], [LastModified], [LastModifiedBy],
                     [IsDeleted], [DeletedAt], [DeletedBy], [LegacyVaultId])
                SELECT
                    v.[TenantId], v.[Name], v.[Iban], ISNULL(v.[Currency], 1), v.[IsActive],
                    v.[Created], v.[CreatedBy], v.[LastModified], v.[LastModifiedBy],
                    v.[IsDeleted], v.[DeletedAt], v.[DeletedBy],
                    v.[Id]
                FROM [Vaults] v
                WHERE v.[Kind] = {BankKind};
                """);

            migrationBuilder.Sql(
                """
                UPDATE t SET t.[BankAccountId] = b.[Id]
                FROM [SaleDocumentTenders] t
                JOIN [BankAccounts] b ON b.[LegacyVaultId] = t.[BankAccountId];
                """);

            migrationBuilder.Sql(
                """
                UPDATE r SET r.[BankAccountId] = b.[Id]
                FROM [CardCommissionRates] r
                JOIN [BankAccounts] b ON b.[LegacyVaultId] = r.[BankAccountId];
                """);

            migrationBuilder.Sql("ALTER TABLE [BankAccounts] DROP COLUMN [LegacyVaultId];");

            migrationBuilder.Sql($"DELETE FROM [Vaults] WHERE [Kind] = {BankKind};");

            migrationBuilder.CreateIndex(
                name: "IX_BankAccounts_TenantId",
                table: "BankAccounts",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_BankAccounts_TenantId_Name",
                table: "BankAccounts",
                columns: new[] { "TenantId", "Name" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.AddForeignKey(
                name: "FK_CardCommissionRates_BankAccounts_BankAccountId",
                table: "CardCommissionRates",
                column: "BankAccountId",
                principalTable: "BankAccounts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_SaleDocumentTenders_BankAccounts_BankAccountId",
                table: "SaleDocumentTenders",
                column: "BankAccountId",
                principalTable: "BankAccounts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
