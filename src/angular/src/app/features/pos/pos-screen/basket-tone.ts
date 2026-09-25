/** Which basket: what the customer takes away, or what they hand over. */
export type Basket = 'items' | 'tenders';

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
 * <p><b>A direction, then a hue.</b> The arrow says which way the goods move — out of the shop,
 * into it — and reads without colour, so the two never depend on the hue alone. The hues are the
 * decorative `category` ones, never `accent`: red and green on this screen are "Kalan"'s, where they
 * say who owes whom, and a basket drawn in them would read as a verdict on the sale. Indigo and teal
 * also keep clear of the tender hues the buttons inside the baskets wear — amber gold, slate silver,
 * green cash, violet card, blue wire.</p>
 *
 * <p>One table, so a basket cannot be indigo on its tray and something else in the fiş.</p>
 */
export const BASKET_TONE: Readonly<Record<Basket, BasketTone>> = {
  items: {
    icon: 'pi pi-arrow-up-right',
    text: 'text-category-indigo',
    chip: 'bg-category-indigo-surface border-category-indigo-surface-edge',
    rail: 'border-category-indigo',
    band: 'bg-category-indigo',
  },
  tenders: {
    icon: 'pi pi-arrow-down-left',
    text: 'text-category-teal',
    chip: 'bg-category-teal-surface border-category-teal-surface-edge',
    rail: 'border-category-teal',
    band: 'bg-category-teal',
  },
};
