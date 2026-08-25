using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Carries the two columns that store a <c>CurrencyCode</c> by name onto this branch's spelling.
    /// </summary>
    /// <remarks>
    /// <para><b>Renaming an enum member is a data migration, and this branch renamed six.</b>
    /// <c>XAU_TRY</c> became <c>HAS_ALTIN</c>, <c>XAG_TRY</c> became <c>GUMUS_TL</c>, and
    /// <c>BESIBIRLIK_ESKI</c>/<c>_YENI</c> became <c>ATA5_*</c>. Both columns store the member
    /// <i>name</i> (<c>HasConversion&lt;string&gt;</c>), so every row written under an old name is
    /// a string EF cannot map back — and EF's answer to that is an exception, not a null.</para>
    ///
    /// <para><b>GoldCoins is the one that stops the app booting.</b> <c>GoldCoinSeeder</c> reads the
    /// whole table on every startup, before anything is serving, and materialising a row holding
    /// <c>BESIBIRLIK_ESKI</c> throws "Cannot convert string value … to any value in the mapped
    /// 'CurrencyCode' enum". It happened live on the test database on 2026-08-24 and was repaired by
    /// hand; every environment that ran an intermediate commit of this branch is in the same state,
    /// and prod would join them the moment it deployed with rows already written.</para>
    ///
    /// <para><b>Automating it is the point.</b> The mapping below is the one
    /// <c>docs/exchange-rates/EXCHANGE-RATE-CONTRACT.md</c> has carried as a hand-run script since
    /// the rename landed — a deploy step that has to be remembered, ahead of the deploy, on every
    /// database separately. A migration is remembered by the migration history table instead.</para>
    ///
    /// <para><b>Renamed, not deleted, and then swept.</b> The six pairs are carried across so the
    /// anomaly baseline keeps its history — <c>ExchangeRateService</c> compares a new quote against
    /// the recent ones, and a table emptied of its past reports every rate as unverified for a
    /// window. Whatever still does not match a current member afterwards is deleted: those are draft
    /// spellings that never shipped (<c>HAS_TRY</c>), they are already unreachable behind the
    /// <c>STRING_SPLIT</c> filter in <c>BuildSnapshotAsync</c>, and a quote is worth nothing once it
    /// is stale — the feed writes a fresh one every minute.</para>
    ///
    /// <para>Idempotent, and a no-op on a database that only ever saw the current names.</para>
    /// </remarks>
    public partial class NormalizeRenamedCurrencyCodes : Migration
    {
        /// <summary>
        /// Every <c>CurrencyCode</c> member name as of this migration.
        /// </summary>
        /// <remarks>
        /// Frozen here on purpose — a migration describes the world at the moment it was written, and
        /// one that read <c>Enum.GetNames</c> at runtime would quietly change meaning every time the
        /// enum did, so replaying history would not reproduce the database it produced.
        /// </remarks>
        private const string KnownNames =
            "HAS_ALTIN,HAS_USD,HAS_EUR,GUMUS_TL,XAG_USD,XAG_EUR,USD_TRY,EUR_TRY,EUR_USD,"
            + "GRAM_ALTIN,GRAM_USD,GRAM_EUR,AYAR_22,AYAR_14,"
            + "CEYREK_ESKI,CEYREK_YENI,YARIM_ESKI,YARIM_YENI,TAM_ESKI,TAM_YENI,"
            + "ATA_ESKI,ATA_YENI,GREMSE_ESKI,GREMSE_YENI,ATA5_ESKI,ATA5_YENI";

        /// <summary>The six renames, exactly as the contract document lists them.</summary>
        private static readonly (string Old, string New)[] Renames =
        [
            ("XAU_TRY", "HAS_ALTIN"),
            ("XAU_USD", "HAS_USD"),
            ("XAU_EUR", "HAS_EUR"),
            ("XAG_TRY", "GUMUS_TL"),
            ("BESIBIRLIK_ESKI", "ATA5_ESKI"),
            ("BESIBIRLIK_YENI", "ATA5_YENI"),
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var (oldName, newName) in Renames)
            {
                migrationBuilder.Sql(
                    $"UPDATE [ExchangeRates] SET [CurrencyCode] = N'{newName}' WHERE [CurrencyCode] = N'{oldName}';"
                );

                migrationBuilder.Sql(
                    $"UPDATE [GoldCoins] SET [RateSymbol] = N'{newName}' WHERE [RateSymbol] = N'{oldName}';"
                );
            }

            // Whatever the mapping above did not account for. NULL on a coin rather than a delete:
            // migrations run before the seeders, so GoldCoinSeeder writes the right symbol back from
            // GoldCoinCatalog moments later — the row repairs itself, and deleting it would take the
            // coin's movements and tenders with it.
            migrationBuilder.Sql(
                $"""
                UPDATE [GoldCoins]
                SET    [RateSymbol] = NULL
                WHERE  [RateSymbol] IS NOT NULL
                  AND  [RateSymbol] NOT IN (SELECT [value] FROM STRING_SPLIT('{KnownNames}', ','));
                """
            );

            // The column is NOT NULL and a stale quote is worth nothing, so the same sweep on
            // ExchangeRates is a delete. These rows are already invisible to the only reader there is.
            migrationBuilder.Sql(
                $"""
                DELETE FROM [ExchangeRates]
                WHERE [CurrencyCode] NOT IN (SELECT [value] FROM STRING_SPLIT('{KnownNames}', ','));
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The six renames come back; the sweep does not. Nothing recorded what a NULLed coin
            // symbol used to say, and the deleted quotes were minutes-old prices the feed has already
            // replaced — rolling back to a build that spells them the old way means re-running the
            // feed either way.
            foreach (var (oldName, newName) in Renames)
            {
                migrationBuilder.Sql(
                    $"UPDATE [ExchangeRates] SET [CurrencyCode] = N'{oldName}' WHERE [CurrencyCode] = N'{newName}';"
                );

                migrationBuilder.Sql(
                    $"UPDATE [GoldCoins] SET [RateSymbol] = N'{oldName}' WHERE [RateSymbol] = N'{newName}';"
                );
            }
        }
    }
}
