import {
  isCountedInPieces,
  type ValuablePrices,
  type ValuableRef,
  type ValuableStock,
} from '../valuable';

/** What the palette knows about the valuables it offers, all of it supplied by the screen. */
export interface PaletteFacts {
  /**
   * What can still be given, or null where nothing bounds it — buying, depositing and counting are
   * never capped by what the drawer already holds.
   */
  readonly stock: ValuableStock | null;
  /** How much of each valuable is already on the list the palette feeds — the badge. */
  readonly added: ValuableStock;
  /**
   * What the line a typed weight or amount replaces holds — on a list of one line per valuable, the
   * same as {@link added}; on the POS basket, only the row a typed amount lands on.
   */
  readonly replaces: ValuableStock;
  /** One unit's price, or null on a screen that prices nothing. */
  readonly prices: ValuablePrices | null;
}

/** One tile, with every decision already made — the template renders it and decides nothing. */
export interface PaletteTile {
  readonly ref: ValuableRef;
  /** Already on the list, in the valuable's own unit. Zero draws no badge. */
  readonly added: number;
  /** Still available to give, or null where nothing bounds it. */
  readonly onHand: number | null;
  /** One unit's price, or null — unquoted, or a screen with no prices. */
  readonly price: number | null;
  /** Nothing to do by pressing it: nothing left to give, and no line of it to correct. */
  readonly disabled: boolean;
}

/**
 * Splits a kind's valuables into the tiles a tray opens on and the ones folded away beneath it.
 *
 * <p><b>Folded away: what the drawer holds none of and the list does not hold either.</b> A sell-side
 * tray of fourteen coins with three in the drawer used to be fourteen rows, eleven of them grey and
 * reading "kasada yok" — the seller hunted for Yeni Çeyrek through the noise. The fold keeps them one
 * tap away rather than gone, because a seller who cannot find Reşat has to be able to tell an empty
 * drawer from a broken screen.</p>
 *
 * <p><b>A valuable already on the list stays on show</b> even once the drawer has nothing more of it
 * to give. It is the tile the seller just pressed, and it carries the count; folding it away the
 * moment the last one went into the basket would move the tray under their thumb.</p>
 *
 * <p><b>A weighed tile with a line stays pressable</b> when the drawer has nothing more: the tile is
 * how that line's weight is corrected, and taking 20 g down to 15 g asks nothing of the drawer. A coin
 * tile has no such use — a tap is one more — so it greys with the drawer.</p>
 */
export function paletteTiles(
  refs: readonly ValuableRef[],
  facts: PaletteFacts,
): { shown: PaletteTile[]; hidden: PaletteTile[] } {
  const shown: PaletteTile[] = [];
  const hidden: PaletteTile[] = [];

  for (const ref of refs) {
    const onHand = facts.stock?.quantityOf(ref) ?? null;
    const added = facts.added.quantityOf(ref);
    const correctable = !isCountedInPieces(ref.kind) && facts.replaces.quantityOf(ref) > 0;
    const disabled = onHand !== null && onHand <= 0 && !correctable;

    const tile: PaletteTile = {
      ref,
      added,
      onHand,
      price: facts.prices?.priceOf(ref) ?? null,
      disabled,
    };

    (disabled && added === 0 ? hidden : shown).push(tile);
  }

  return { shown, hidden };
}
