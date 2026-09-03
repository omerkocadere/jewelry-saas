using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class TwentyFourKaratIs995 : Migration
    {
        /// <summary>
        /// Restates the fine gold stored against 24K lines now that the hallmark is 995 for every
        /// shape of the metal, not only for a certified bar.
        /// </summary>
        /// <remarks>
        /// <para><b>Why history moves at all.</b> Money on a fiş is a negotiation and is frozen; fine
        /// grams are physics and are derived. The gold inside ten grams of 24K never changed - what
        /// changed is the figure the shop reads it at - so leaving these columns alone would not
        /// preserve a fact, it would keep a stale derivation. Vault balances already recompute on
        /// every read and correct themselves; the sale tables snapshot for query speed, and without
        /// this they would tell a different story about the same ten grams.
        /// </para>
        ///
        /// <para><b>Only the metal columns.</b> Earnings are <c>book value - paid</c> and both sides
        /// come off the tenant's own buying milyem, never off the hallmark, so no profit figure here
        /// moves by a milligram. <c>PureGoldValue</c> is money expressed in has and does not move
        /// either.</para>
        ///
        /// <para>Every statement is guarded on the difference, so a second run changes no rows. Bar
        /// lines were already booked at 995 by the old <c>GetBarFineness</c> and fall out of the guard
        /// untouched; scrap lines are the ones that move.</para>
        /// </remarks>
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Scrap (3) and bar (4) at 24K, on both sides of the fiş. Coins carry catalog weights and
            // are not addressed by a karat, so they are correctly absent here.
            migrationBuilder.Sql(
                """
                UPDATE SaleDocumentTenders
                SET PureGoldGrams = Quantity * 0.995
                WHERE Kind IN (3, 4) AND Purity = 24
                  AND PureGoldGrams <> Quantity * 0.995;

                UPDATE SaleDocumentItems
                SET PureGoldGrams = Quantity * 0.995
                WHERE Kind IN (3, 4) AND Purity = 24
                  AND PureGoldGrams <> Quantity * 0.995;
                """
            );

            // A sold product's metal is its own net weight at its hallmark - one piece, so no quantity
            // multiplier - and only where the piece is priced by weight and is gold. Mirrors
            // PureMetal.GoldOf(Product): a fixed-price piece carries no billable metal, and a silver
            // mark converts just as happily into a column that would then be reporting gold.
            migrationBuilder.Sql(
                """
                UPDATE i
                SET i.PureGoldGrams = p.NetWeight * 0.995
                FROM SaleDocumentItems i
                JOIN Products p ON p.Id = i.ProductId
                WHERE p.Purity = 24 AND p.MetalType = 0 AND p.PricingMode = 0
                  AND p.NetWeight IS NOT NULL
                  AND i.PureGoldGrams <> p.NetWeight * 0.995;
                """
            );

            // The document's two totals are folds of the lines above, so they are restated from the
            // lines rather than nudged by a delta - the same shape as TargetPureGoldCoversDrawerLines.
            // A document with no lines on a side folds to zero, which is what an empty sum means.
            migrationBuilder.Sql(
                """
                UPDATE d
                SET d.PureGoldOut = x.Total
                FROM SaleDocuments d
                JOIN (
                    SELECT SaleDocumentId, SUM(PureGoldGrams) AS Total
                    FROM SaleDocumentItems
                    GROUP BY SaleDocumentId
                ) x ON x.SaleDocumentId = d.Id
                WHERE d.PureGoldOut <> x.Total;

                UPDATE d
                SET d.PureGoldIn = x.Total
                FROM SaleDocuments d
                JOIN (
                    SELECT SaleDocumentId, SUM(PureGoldGrams) AS Total
                    FROM SaleDocumentTenders
                    GROUP BY SaleDocumentId
                ) x ON x.SaleDocumentId = d.Id
                WHERE d.PureGoldIn <> x.Total;
                """
            );

            // A 24K rate sitting at exactly 0.999 was the old hallmark, which is how the screen seeds
            // an untouched row and what "no margin on this mark" used to mean. Left alone it becomes a
            // milyem above the metal: on the buying side that pays for gold the scrap does not carry
            // and books the difference as profit, on the selling side it is a spread nobody chose.
            // Moved to the new hallmark so the intent survives the correction. Any other figure was
            // typed deliberately and is not touched.
            migrationBuilder.Sql(
                """
                UPDATE TenantScrapRates SET BuyFineness = 0.995 WHERE Purity = 24 AND BuyFineness = 0.999;
                UPDATE TenantScrapRates SET SellFineness = 0.995 WHERE Purity = 24 AND SellFineness = 0.999;
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing to undo. The hallmark lives in code (KaratFineness.Karat24Fineness), not in the
            // schema, and these rows now hold what that constant says they always meant. Rolling the
            // figures back without rolling the constant back is the only state worth avoiding.
        }
    }
}
