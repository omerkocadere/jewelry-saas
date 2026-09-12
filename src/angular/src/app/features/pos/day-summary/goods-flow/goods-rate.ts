import type { GoodsSideDto } from '@core/api/models';

/**
 * What a gram of has actually changed hands for on one side of the day.
 *
 * <p>The two figures a jeweler runs the shop on — "hası kaça aldım, kaça verdim" — are already on
 * this card, one above the other, and nobody was doing the division.</p>
 *
 * <p><b>Per side, never across the two.</b> Netting the sides and dividing those (net money ÷ net
 * metal) is the arithmetic a reader reaches for first, and it is not wrong in spirit: the day's
 * profit really is <c>M·m − C − (labour + refining)·m</c>, so that net rate landing under the market
 * does track a profitable day. It is wrong in <i>shape</i>. It divides one difference by another, and
 * its denominator goes to zero on the shop's <b>best</b> days rather than its worst:</p>
 *
 * <pre>
 *   sold 4,626 g for ₺42.000 · bought 9,950 g for ₺30.000   → +5,324 g and ₺12.000 <b>in</b>
 *       net rate = −₺2.254/g          gold and cash both up, and the figure is negative
 *
 *   sold 50 g for ₺450.000 · bought 50,1 g for ₺300.000     → +0,100 g and ₺150.000 <b>in</b>
 *       net rate = −₺1.500.000/g      an ordinary balanced day worth ~₺112.000 of profit
 * </pre>
 *
 * <p>A price that reads ₺3.381 one day and −₺1.500.000 the next, with nothing pathological in
 * between, cannot go on a screen. The per-side rates below have a denominator that actually changed
 * hands, so they stay finite and comparable to the market on every day there was one.</p>
 *
 * <p><b>Summed from the gold-bearing rows, never from the side's own totals.</b>
 * {@link GoodsSideDto.amount} counts silver money while {@link GoodsSideDto.pureGoldGrams} counts no
 * silver metal, so dividing one by the other on a mixed day quotes a has rate inflated by every
 * gümüş line that crossed the counter.</p>
 *
 * <p>Null when nothing on this side carries gold — a silver-only day has no has rate, and inventing
 * one from a division by zero would print an Infinity where a jeweler expects a price.</p>
 */
export function effectiveHasRate(side: GoodsSideDto): number | null {
  let money = 0;
  let grams = 0;

  for (const row of side.rows) {
    if (row.pureGoldGrams <= 0) continue;

    money += row.amount;
    grams += row.pureGoldGrams;
  }

  return grams > 0 ? money / grams : null;
}
