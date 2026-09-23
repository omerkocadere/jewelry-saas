import type { Karat, SettlementUnit, ValuableKind } from '@core/api/models';
import { type ValuableRef, valuableRefOf } from '@shared/valuables/valuable';

/**
 * One valuable as a single value — `Cash:USD`, `GoldCoin:5`, `ScrapGold:22K` — which is what one list
 * holding every valuable needs for an option.
 *
 * <p><b>A whole valuable, never a half.</b> The kind and its one detail travel together, so a list of
 * these can only ever offer a valuable that exists: there is no key for 22-karat lira, and no moment
 * where the kind has moved and the karat has not. That second case is the bug the two-step picker kept
 * re-growing — a gram altın opened at the previous kind's 22K.</p>
 */
export type ValuableKey = string;

/** The key of {@link ref}: the kind, then the one detail that kind is told apart by. */
export function valuableKey(ref: ValuableRef): ValuableKey {
  switch (ref.kind) {
    case 'Cash':
      return `Cash:${ref.currency}`;
    case 'GoldCoin':
      return `GoldCoin:${ref.goldCoinId}`;
    default:
      return `${ref.kind}:${ref.purity}`;
  }
}

/** The valuable {@link key} names, with every detail its kind does not carry left null. */
export function valuableFromKey(key: ValuableKey): ValuableRef {
  const separator = key.indexOf(':');
  const kind = key.slice(0, separator) as ValuableKind;
  const detail = key.slice(separator + 1);

  return valuableRefOf(kind, {
    currency: detail as SettlementUnit,
    purity: detail as Karat,
    goldCoinId: Number(detail),
  });
}
