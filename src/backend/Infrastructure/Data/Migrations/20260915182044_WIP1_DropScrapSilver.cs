using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Deletes every row that names scrap silver, which is no longer a valuable the counter trades.
    /// </summary>
    /// <remarks>
    /// <para><b>Deleted, not converted.</b> The kind is gone from <c>ValuableKind</c> and
    /// <c>TenderKind</c>, so a row that still carries it cannot be read. Nothing honest takes its place:
    /// a silver bar is a stamped 999 ingot priced off the market, and booking 925 hurda as one would
    /// put metal in a drawer that never held it. Every table that stores a valuable is swept, not only
    /// the balances and movements, because a count line, a transfer item or a cost row naming the kind
    /// fails the same way.</para>
    ///
    /// <para><b>Scrap rates for a silver purity go too.</b> Scrap is gold only, the settings sheet lists
    /// gold karats only and the save refuses anything else, so a silver row would be a milyem nothing
    /// reads.</para>
    ///
    /// <para><b>Not reversible.</b> <c>Down</c> restores nothing — the deleted rows describe a kind the
    /// model no longer has.</para>
    /// </remarks>
    public partial class WIP1_DropScrapSilver : Migration
    {
        /// <summary><c>ValuableKind</c> 5, retired. A literal because a migration records what the
        /// database was told and must not move when the enum does.</summary>
        private const int ScrapSilverKind = 5;

        /// <summary><c>TenderKind</c> 7, retired.</summary>
        private const int ScrapSilverTender = 7;

        /// <summary>The silver purities (<c>KaratFineness.SilverKarats</c>) as stored.</summary>
        private const string SilverPurities = "800, 835, 925, 999";

        /// <summary>Every table that persists a <c>ValuableRef</c> as columns.</summary>
        private static readonly string[] ValuableTables =
        [
            "SaleDocumentItems",
            "VaultAssetPositions",
            "VaultBalances",
            "VaultCostBases",
            "VaultCountLines",
            "VaultMovements",
            "VaultTransferItems",
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var table in ValuableTables)
                migrationBuilder.Sql($"DELETE FROM [{table}] WHERE [Kind] = {ScrapSilverKind};");

            migrationBuilder.Sql(
                $"DELETE FROM [SaleDocumentTenders] WHERE [TenderKind] = {ScrapSilverTender} OR [Kind] = {ScrapSilverKind};"
            );

            migrationBuilder.Sql($"DELETE FROM [TenantScrapRates] WHERE [Purity] IN ({SilverPurities});");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing to restore: the deleted rows named a kind the model no longer has.
        }
    }
}
