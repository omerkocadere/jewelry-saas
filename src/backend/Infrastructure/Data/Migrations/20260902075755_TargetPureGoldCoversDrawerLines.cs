using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class TargetPureGoldCoversDrawerLines : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // `TargetPureGold` was folded over the labelled lines only, while `CostPureGold` covered
            // every costed line. A drawer line has no label of its own - its quote already is one - so
            // the cash paid out for a hurda sat in Cost and not in Target, and the report's
            // `Target - Cost` printed a negative target profit for a day that had beaten nothing.
            //
            // Restated from the lines the way the fold now reads them: a line's target, or its cost
            // where it has none. Guarded on the difference so it is idempotent, and limited to sealed
            // documents because an unsealed one has nothing costed to restate.
            migrationBuilder.Sql(
                """
                UPDATE d
                SET d.TargetPureGold = x.Target
                FROM SaleDocuments d
                JOIN (
                    SELECT SaleDocumentId,
                           SUM(COALESCE(TargetPureGoldGrams, CostPureGoldGrams, 0)) AS Target
                    FROM SaleDocumentItems
                    GROUP BY SaleDocumentId
                ) x ON x.SaleDocumentId = d.Id
                WHERE d.PureGoldRate IS NOT NULL
                  AND d.TargetPureGold <> x.Target;
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing to undo: the figures written above are what the rows meant all along, and the
            // fold that reads them this way is in the code, not in the schema.
        }
    }
}
