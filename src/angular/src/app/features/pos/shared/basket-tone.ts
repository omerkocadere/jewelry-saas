import type { LegSide } from '@shared/legs/leg-rows';

/** Which basket: what the customer takes away, or what they hand over. */
export type Basket = 'items' | 'tenders';

/**
 * Which way goods cross the counter, as a glyph: out to the customer, or in from them.
 *
 * <p><b>One spelling, for every screen that says a direction</b>: the till's two baskets
 * ({@link BASKET_TONE}), the two sides of a fiş, and the direction the fiş list leads a card with.
 * Each had its own copy of the two arrows, and nothing but care kept "out" pointing the same way on
 * all three.</p>
 *
 * <p>The whole class, `pi` included, so a caller prints it as it is.</p>
 */
export const DIRECTION_ICON: Readonly<Record<LegSide, string>> = {
  out: 'pi pi-arrow-up-right',
  in: 'pi pi-arrow-down-left',
};

/** The classes a basket is drawn in — see {@link BASKET_TONE}. */
export interface BasketTone {
  /** Which way the goods move, as a glyph. */
  readonly icon: string;
  /** The hue, for the glyph. */
  readonly text: string;
  /** The tinted chip the glyph sits in — the design system's tinted-panel pair. */
  readonly chip: string;
  /** The line down the side of the basket's rows in the fiş. */
  readonly rail: string;
  /** The band across the top of the basket's tray. */
  readonly band: string;
}

/**
 * How the two baskets are told apart at a glance — on the tray, in the fiş, on the phone's switch.
 *
 * <p><b>A direction, then a hue.</b> The arrow says which way the goods move — out to the customer,
 * or in from them — and reads without colour, so the two never depend on the hue alone. The hues are the
 * decorative `category` ones, never `accent`: red and green on this screen are "Kalan"'s, where they
 * say who owes whom, and a basket drawn in them would read as a verdict on the sale. Indigo and teal
 * also keep clear of the tender hues the buttons inside the baskets wear — amber gold, slate silver,
 * green cash, violet card, blue wire.</p>
 *
 * <p>One table, so a basket cannot be indigo on its tray and something else in the fiş.</p>
 */
export const BASKET_TONE: Readonly<Record<Basket, BasketTone>> = {
  items: {
    icon: DIRECTION_ICON.out,
    text: 'text-category-indigo',
    chip: 'bg-category-indigo-surface border-category-indigo-surface-edge',
    rail: 'border-category-indigo',
    band: 'bg-category-indigo',
  },
  tenders: {
    icon: DIRECTION_ICON.in,
    text: 'text-category-teal',
    chip: 'bg-category-teal-surface border-category-teal-surface-edge',
    rail: 'border-category-teal',
    band: 'bg-category-teal',
  },
};
