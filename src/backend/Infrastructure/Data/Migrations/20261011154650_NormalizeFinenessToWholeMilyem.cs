using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KuyumSmart.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Every stored milyem is rounded to a whole milyem, the precision the valuation screen now takes.
    /// </summary>
    /// <remarks>
    /// <para>The screen and its validator used to take a fourth decimal (a half milyem, 0,8925), and the
    /// columns still hold one. The validator now takes three, and the screen shows a stored 0,8925 as 893 —
    /// so the next save of that card wrote 0,893 back without anyone typing it, while the counter kept
    /// pricing at 0,8925 until then. Rounding once here makes what the screen shows, what a save writes and
    /// what the counter prices with the same figure from the deploy on.</para>
    ///
    /// <para><b>Halves away from zero</b>, like every other rounding the system does
    /// (<c>MidpointRounding.AwayFromZero</c>; T-SQL <c>ROUND</c> on a decimal does the same). Rounding never
    /// reorders two figures, so alış ≤ çarpan ≤ satış and the 995 hallmark still hold afterwards.</para>
    ///
    /// <para>Down is empty: the dropped half milyem is not kept anywhere to put back.</para>
    /// </remarks>
    public partial class NormalizeFinenessToWholeMilyem : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                UPDATE TenantGoldRates
                SET BuyFineness = ROUND(BuyFineness, 3), SellFineness = ROUND(SellFineness, 3), PureFineness = ROUND(PureFineness, 3)
                WHERE BuyFineness <> ROUND(BuyFineness, 3) OR SellFineness <> ROUND(SellFineness, 3) OR PureFineness <> ROUND(PureFineness, 3);

                UPDATE TenantSilverBarRates
                SET BuyFineness = ROUND(BuyFineness, 3), SellFineness = ROUND(SellFineness, 3), PureFineness = ROUND(PureFineness, 3)
                WHERE BuyFineness <> ROUND(BuyFineness, 3) OR SellFineness <> ROUND(SellFineness, 3) OR PureFineness <> ROUND(PureFineness, 3);

                UPDATE TenantPureGoldRates
                SET BuyFineness = ROUND(BuyFineness, 3), SellFineness = ROUND(SellFineness, 3)
                WHERE BuyFineness <> ROUND(BuyFineness, 3) OR SellFineness <> ROUND(SellFineness, 3);
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing to undo: the half milyem this rounded away is not kept anywhere to put back.
        }
    }
}
