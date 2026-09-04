import { computed, inject, Injectable } from '@angular/core';
import { LookupData } from '@core/data/lookup-data';
import { SessionStore } from '@core/state';

/**
 * How far a seller may go from the shop's own figure, at the counter.
 *
 * <p>The client half of <c>SalePolicy</c>. The server refuses either way — this exists so the seller
 * is told before they have agreed a price with a customer, not after. The two must round the same
 * way or a figure the counter shows as the limit comes back refused.</p>
 *
 * <p><b>An owner has no limit and is shown none.</b> Printing "en az ₺11.220" to the person who sets
 * the prices states a rule that does not apply to them.</p>
 *
 * <p><b>Zero latitude is a limit, not the absence of one</b> — the shop's price is the price. There
 * is no "unlimited" to express, because the only person who is unlimited is the one this never
 * applies to.</p>
 */
@Injectable({ providedIn: 'root' })
export class SellerLimits {
  private readonly session = inject(SessionStore);
  private readonly lookup = inject(LookupData);

  /** Whether the person at the counter is held to the shop's figure at all. */
  readonly applies = computed(() => !this.session.isAnyAdmin());

  private readonly latitude = computed(() => this.lookup.tenantSettings()?.sellerLatitudePercent ?? 0);

  /**
   * The least a seller may take for a piece the shop asks <paramref name="label"/> for, or null when
   * they are not held to one.
   */
  floorUnder(label: number | null | undefined): number | null {
    if (!this.applies() || label === null || label === undefined) return null;
    return roundOutward(label * (1 - this.latitude() / 100), Math.floor);
  }

  /** The most a seller may pay for something the shop values at `standard`. */
  ceilingOver(standard: number | null | undefined): number | null {
    if (!this.applies() || standard === null || standard === undefined) return null;
    return roundOutward(standard * (1 + this.latitude() / 100), Math.ceil);
  }
}

/**
 * To the kuruş, away from the shop — down for a floor, up for a ceiling.
 *
 * <p>Mirrors <c>SalePolicy.FloorUnder</c> / <c>CeilingOver</c>. Rounding to nearest instead leaves a
 * kuruş the screen prints as allowed and the server rejects, on the one line the seller was reading
 * the limit off.</p>
 *
 * <p><b>Snapped to the whole kuruş it is a hair away from, before the outward step.</b> The server
 * does this in `decimal`, where the arithmetic is exact; here it is doubles, where `0,29 × 100` is
 * `28,999999999999996` and flooring it prints ₺0,28 as the limit for a piece the shop is asking
 * ₺0,29 for. It is not a latitude problem — that example is at latitude <i>zero</i>, the shipping
 * default, where the floor is supposed to be the label itself. The exact figure always lands on a
 * ten-thousandth of a kuruş or coarser, so anything within a millionth of a whole one is float noise
 * and nothing else.</p>
 */
function roundOutward(value: number, direction: (n: number) => number): number {
  const kurus = value * 100;
  const whole = Math.round(kurus);

  return direction(Math.abs(kurus - whole) < 1e-6 ? whole : kurus) / 100;
}
