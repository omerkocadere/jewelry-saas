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
            //
            // ROUND(…, 3) on both sides of the guard, matching the (12,3) column: the product of a
            // three-decimal quantity and a three-decimal hallmark carries six, so comparing the raw
            // product against the stored figure reports every row as different and rewrites the lot on
            // every run.
            migrationBuilder.Sql(
                """
                UPDATE SaleDocumentTenders
                SET PureGoldGrams = ROUND(Quantity * 0.995, 3)
                WHERE Kind IN (3, 4) AND Purity = 24
                  AND PureGoldGrams <> ROUND(Quantity * 0.995, 3);

                UPDATE SaleDocumentItems
                SET PureGoldGrams = ROUND(Quantity * 0.995, 3)
                WHERE Kind IN (3, 4) AND Purity = 24
                  AND PureGoldGrams <> ROUND(Quantity * 0.995, 3);
                """
            );

            // A sold product's metal is its own net weight at its hallmark - one piece, so no quantity
            // multiplier.
            //
            // Read off the LINE, never off the product row it points at. A fiş line snapshots purity
            // and net weight precisely so a later edit cannot restate a closed document (see
            // SaleDocumentItem) - and joining Products to fetch them back would do exactly that: a
            // piece sold at 8,20 g whose weight was later corrected would have its March fiş rewritten
            // to today's figure, and one sold at 22K and later edited to 24K would be handed a
            // hallmark it never traded at.
            //
            // PureGoldGrams > 0 is what the join was really being asked for. The line carries no
            // MetalType or PricingMode column, but it does carry the answer those two decide: a
            // fixed-cost piece and a silver one both booked zero metal at sale time (PureMetal.GoldOf),
            // and 24K is a gold-only mark, so a positive figure on a 24K line is a gram-based gold
            // piece and nothing else can be.
            migrationBuilder.Sql(
                """
                UPDATE SaleDocumentItems
                SET PureGoldGrams = ROUND(NetWeight * 0.995, 3)
                WHERE ProductId IS NOT NULL AND Purity = 24
                  AND NetWeight IS NOT NULL
                  AND PureGoldGrams > 0
                  AND PureGoldGrams <> ROUND(NetWeight * 0.995, 3);
                """
            );

            // The document's two totals are folds of the lines above, so they are restated from the
            // lines rather than nudged by a delta - the same shape as TargetPureGoldCoversDrawerLines.
            //
            // Two things the JOIN does that the shape does not say by itself, both deliberate now that
            // they are written down. It is an INNER join, so a document with no lines on a side is
            // left exactly as it is rather than folded to zero: the only documents this migration is
            // entitled to touch are ones whose lines it has just restated, and a side with no lines
            // had none to restate. And the WHERE is the whole scope - any document whose stored total
            // disagrees with its own lines is brought back into agreement, not only the 24K ones,
            // because that total is defined as the sum of those lines and a disagreement is a defect
            // wherever it came from.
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
