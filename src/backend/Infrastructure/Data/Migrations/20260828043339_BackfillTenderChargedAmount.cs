using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class BackfillTenderChargedAmount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // `ChargedAmount` arrived with a default of 0, which is not what any existing row means.
            // The honest answer is the only figure the system ever knew: what the line settled for.
            // A customer-borne card was charged more in the real world, but by how much was never
            // recorded, and dividing here would invent a number that every report would then sum as
            // though it had been observed.
            //
            // Guarded rather than blanket, so it is idempotent and safe to re-run: a row written by
            // the new code never holds 0 against a non-zero line — `SettleCard` returns the amount
            // itself when there is no commission — so this can only ever touch rows the column
            // arrived under. A line that genuinely settled for nothing keeps its zero.
            migrationBuilder.Sql(
                "UPDATE SaleDocumentTenders SET ChargedAmount = LineAmount WHERE ChargedAmount = 0 AND LineAmount <> 0;"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing to undo. The figures this wrote are the ones the rows already meant; the
            // column itself is dropped by the migration that added it.
        }
    }
}
