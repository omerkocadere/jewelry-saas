using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class SaleDocumentFinenessSurplus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "FinenessSurplusPureGold",
                table: "SaleDocuments",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: false,
                defaultValue: 0m);

            // Every fiş already written gets its answer, from the two figures its own tenders have
            // carried all along. Without this the column arrives full of zeros that read as "this
            // shop never bought metal under its hallmark" — false for every jeweler there is, and
            // silently so, since a zero is a perfectly plausible surplus.
            //
            // Mirrors SaleDocumentTender.FinenessSurplusPureGold: fine content less the standard in
            // has, and nothing at all where there is no standard, no metal, or no rate to divide by.
            migrationBuilder.Sql(
                """
                UPDATE d
                SET    d.FinenessSurplusPureGold = ISNULL(x.Surplus, 0)
                FROM   SaleDocuments d
                OUTER APPLY (
                    -- The gap per tender first, summed only after. SQL Server refuses an aggregate
                    -- that mixes an outer reference (d.PureGoldRate) with the inner columns beside
                    -- it, so the subtraction happens a level down where the rate is just a constant.
                    SELECT SUM(gap.Surplus) AS Surplus
                    FROM (
                        SELECT t.PureGoldGrams - ROUND(t.StandardAmount / d.PureGoldRate, 3) AS Surplus
                        FROM   SaleDocumentTenders t
                        WHERE  t.SaleDocumentId = d.Id
                          AND  t.StandardAmount IS NOT NULL
                          AND  t.PureGoldGrams > 0
                    ) gap
                ) x
                WHERE  d.PureGoldRate > 0;
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FinenessSurplusPureGold",
                table: "SaleDocuments");
        }
    }
}
