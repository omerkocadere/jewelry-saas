import type { ValuableRef } from './valuable';

/**
 * One valuable as a single string — `Cash:USD`, `GoldCoin:5`, `ScrapGold:22K` — for what needs a
 * key rather than an object: a tile's `track`, its `data-valuable`, a test finding it.
 *
 * <p><b>A whole valuable, never a half.</b> The kind and its one detail travel together, so 22K scrap
 * and a 22K bar are two keys, and there is no key for 22-karat lira.</p>
 *
 * <p>A screen detail, not the server's `AssetKey`: that format is the backend's and is never rebuilt
 * here — see `isSameValuable` for why.</p>
 */
export function valuableKey(ref: ValuableRef): string {
  switch (ref.kind) {
    case 'Cash':
      return `Cash:${ref.currency}`;
    case 'GoldCoin':
      return `GoldCoin:${ref.goldCoinId}`;
    default:
      return `${ref.kind}:${ref.purity}`;
  }
}
