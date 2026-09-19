/**
 * What to do about a ranking row, read off its two shares and its shelf life together.
 *
 * **The two columns measure the same quantity twice.** Write `s` and `k` for the row's share of
 * sales and of stock, `d` for its mean days to sell and `B` for the shop's. Relative turnover is
 * `(sales/stock) ÷ (Σsales/Σstock)`, which cancels to **`s/k`**. Little's Law puts mean time in
 * stock at `stock ÷ throughput`, so `d/B ≈ k/s` — that is, **`B/d ≈ s/k`**. Same number, two
 * routes.
 *
 * So this is not a matrix of two independent axes; it is one quantity with two estimates, and the
 * interesting information is whether they agree. They can disagree for three concrete reasons:
 *
 * 1. **`d` omits what never sold.** It is `Σ DATEDIFF(Created, SoldAt) / COUNT` over rows whose
 *    `SoldAt` is set (`GetSalesReportQuery.MeasuredSale`), and a piece still on the shelf has no
 *    `SoldAt` to subtract from — its clock is still running, so it contributes nothing. The bias is
 *    one-directional and worst exactly where stock is slowest: `d` is a *lower bound*.
 * 2. **The windows differ.** `s` is twelve months of flow, `k` is today's snapshot. A delivery that
 *    landed last week lifts `k` before `s` can answer it.
 * 3. **The weighting differs.** Under a gram metric both shares are gram-weighted; `d` is a
 *    per-piece unweighted mean either way.
 * 4. **Under a gram metric the two shares are read at two different instants.** Both measure the same
 *    quantity now — the valuation has, net weight times hallmark *plus işçilik*, which is what a fiş
 *    settles a piece at — so the metal bases agree. What does not agree is *when*. `k` comes off the
 *    inventory report, which reads every shelf card as it stands today (`StockValuation`); `s` comes
 *    off the sales report, which reads the has each piece's own sale **sealed** and never restates —
 *    `Product.SoldFineValue`, or `SaleDocumentItem.FineValue` for a sale that predates it. A shop that
 *    has moved its labour rate since has `k` on today's işçilik and `s` on up to twelve months of the
 *    old one. Both are shares, so a change applied evenly sees no difference at all: the factor
 *    divides out of the normalisation. What survives is a change applied to some lines and not others,
 *    and there `k` moves a little toward whichever lines were re-priced. Second-order beside reasons 1
 *    and 2, but a real term and not a rounding one.
 *
 * That asymmetry is what the verdicts are built on. `d` is a **strong** slow-detector (the bias only
 * pushes it down, so a large `d` understates the problem) and a **weak** fast-detector (the dogs may
 * simply still be sitting there, uncounted). Hence: the share ratio decides the direction, and `d`
 * is asked only whether it contradicts.
 */

/**
 * What the row *is*, not what to do about it. Only two of the three are worth a colour.
 *
 * **`balanced` means the share is balanced — never that the row is fine.** A share is scale-free:
 * every category can hold exactly the slice its sales justify while the whole shop empties in six
 * weeks. Bilezik is the worked example — 20.9% of the case against 19.9% of the sales, and 1.4
 * months of cover on `supply-table`, which is the shop's third-most critical line. Both readings
 * are right; nothing here can see the second one, so the advice must not claim "nothing to do".
 *
 * Named for the state rather than the remedy — this was `restock | overstocked | healthy`, which
 * put an imperative and a diagnosis in the same column and, worse, picked a remedy the figures do
 * not support. A shelf holding more of a line than its sales justify can be brought level by
 * selling more of it just as well as by buying less, and nothing here knows the price, the display
 * or what has been advertised. The column states the imbalance; the panel lists the ways to close
 * it and leaves the choice with the jeweler.
 */
export type StockAction = 'undersupplied' | 'oversupplied' | 'balanced';

/**
 * Which of the five positions produced the {@link StockAction} — the state says what the row is,
 * this says how it got there, and three different situations arrive at "balanced" for three
 * different reasons.
 */
export type StockReason = 'undersupplied' | 'oversupplied' | 'deep' | 'ample' | 'even';

/** Which way the two shares lean. Drives one sentence of the explanation, never the colour. */
export type StockShareBand = 'outpacing' | 'lagging' | 'level';

/**
 * Where the row's shelf life falls against the shop's mean.
 *
 * Three bands, not two, because the copy has to be *literally* true. The verdict only ever asks
 * "is it slow?", and it once described everything else as "faster than the shop average" — false
 * for every row between `B` and `1.25B`, which is most of the ones that land there.
 */
export type StockSpeed = 'fast' | 'typical' | 'slow';

export interface StockVerdict {
  action: StockAction;
  reason: StockReason;
  share: StockShareBand;
  speed: StockSpeed;
  /**
   * How many times the bigger share is of the smaller — `s/k` when outpacing, `k/s` when lagging.
   * Always ≥ 1, so the sentence reads the same way round in every language. Null when level, where
   * there is no multiple worth naming.
   */
  shareRatio: number | null;
}

/** The four figures a verdict is read from. A subset of the ranking row, so the table just passes it. */
export interface StockFacts {
  salesSharePercent: number;
  stockSharePercent: number | null;
  averageDaysToSell: number | null;
  saleCount: number;
}

/**
 * How far the two shares must diverge before the difference is a fact rather than rounding.
 *
 * Relative, not a fixed number of points: a category at 20% against 19% is level, and one at 0.9%
 * against 0.7% is genuinely outselling its shelf by a third. One absolute threshold cannot be right
 * for both ends of a list that spans two orders of magnitude.
 */
const SHARE_BAND = 0.1;

/**
 * How far from the shop's own mean a row's shelf life must fall to be called slow — or, taken the
 * other way, fast.
 *
 * Against the shop's mean rather than a fixed number of days, because "slow" is not a property of
 * jewelry — it is a property of this shop's trade. And with a margin, because the mean is
 * unit-weighted: about half the rows sit just above it by construction, and a row two days over
 * would otherwise be labelled a problem. Applied as a ratio in both directions (`d > 1.25B` and
 * `1.25d < B`) so the two bands are symmetric rather than one being a quarter wider than the other.
 */
const SLOW_FACTOR = 1.25;

/**
 * Sales in the window below which no verdict is honest.
 *
 * A category with one sale in a year has a sales share, a stock share and an average shelf life,
 * and all three are noise: "Alyans, 1 satış" would otherwise be called undersupplied.
 *
 * Exported because `SalesPanel` gates its whole twelve-month section on the same figure for the same
 * reason, one bucket further up — under this, one return swings every percentage and the trend line
 * is a spike beside eleven zeros. Two literals bound only by a comment saying they must agree is how
 * a page comes to show a verdict on a row the section gate would have suppressed.
 */
export const MIN_SALES = 10;

/**
 * The verdict for one row, or null where the figures cannot support one.
 *
 * **Why a zero share refuses rather than concludes.** Under the count metric a zero stock share
 * means sold out, and "buy more" would be right. Under a gram metric it means only that this row
 * holds no gram-priced metal of that colour — a case full of fixed-cost pieces reads zero while
 * being visibly full. The two are indistinguishable from here, and the same argument runs for a
 * zero sales share, so both refuse. A ratio against zero has no value to print either way.
 *
 * @param baselineDays The shop's own mean days to sell over the same window, or null when it has
 *   none yet. Zero or negative is treated as no baseline: every row would otherwise be "slow".
 */
export function stockAction(facts: StockFacts, baselineDays: number | null): StockVerdict | null {
  const { salesSharePercent: sales, stockSharePercent: stock, averageDaysToSell: days } = facts;

  if (stock === null || days === null || facts.saleCount < MIN_SALES) return null;
  if (baselineDays === null || baselineDays <= 0) return null;
  if (sales <= 0 || stock <= 0) return null;

  const outpacing = sales > stock * (1 + SHARE_BAND);
  const lagging = sales < stock * (1 - SHARE_BAND);

  let speed: StockSpeed = 'typical';

  if (days > baselineDays * SLOW_FACTOR) speed = 'slow';
  else if (days * SLOW_FACTOR < baselineDays) speed = 'fast';

  let share: StockShareBand = 'level';
  let shareRatio: number | null = null;

  if (outpacing) {
    share = 'outpacing';
    shareRatio = sales / stock;
  } else if (lagging) {
    share = 'lagging';
    shareRatio = stock / sales;
  }

  const slow = speed === 'slow';

  let action: StockAction = 'balanced';
  let reason: StockReason = 'even';

  if (outpacing && !slow) {
    // Both estimates point the same way: it turns faster than the shop, and the shelf life does not
    // argue. The shelf is behind the demand.
    action = 'undersupplied';
    reason = 'undersupplied';
  } else if (lagging && slow) {
    // Both point the same way again, and the weak estimate agrees in its *strong* direction — a
    // large `d` is a floor, not a guess. The only row worth a warning.
    action = 'oversupplied';
    reason = 'oversupplied';
  } else if (outpacing) {
    // Sells above its shelf share, yet each sold piece waited. The estimates disagree; say so and
    // leave the decision to the reader.
    reason = 'ample';
  } else if (lagging) {
    // Holds above its sales share, yet what sold moved at a normal pace or better. Disagreement
    // again — and the direction where `d` is weakest, so it is no basis for a warning.
    reason = 'deep';
  }

  return { action, reason, share, speed, shareRatio };
}
