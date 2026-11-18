/**
 * How far a figure somebody typed sits from the market's own — the one guard on a rate nothing
 * downstream can check.
 *
 * <p>Two screens ask it, which is why it lives here rather than beside either: the counter typing a has
 * altın rate on a fiş while the feed is silent, and the owner setting the tenant's own has fiyatı on the
 * valuation sheet. The second needs it more. A fiş's typed rate values that one document; a tenant figure
 * outranks the feed and stays in force, so one typed wrong misprices every document until somebody
 * notices — and a percentage printed beside it is what makes "somebody notices" the same minute rather
 * than next quarter.</p>
 */

/** How far a typed rate may drift from the last known one before the screen asks for a second look. */
export const DEVIATION_WARNING_PERCENT = 10;

/**
 * How far a typed figure sits from the last known rate, as a rounded percentage — `null` when there
 * is nothing to measure against.
 *
 * <p>`lastKnown` is guarded against `null` *and* against `<= 0`: a rate is never zero or negative, so
 * a non-positive "last known" is not a rate to compare against, it is the absence of one. Comparing
 * against it would divide by zero or a negative and hand the template a `NaN`/negative-percent
 * warning to print instead of the quiet "nothing to compare against" this returns.</p>
 */
export function deviationPercent(lastKnown: number | null, entered: number): number | null {
  if (lastKnown === null || lastKnown <= 0) return null;
  return Math.round((Math.abs(entered - lastKnown) / lastKnown) * 100);
}
