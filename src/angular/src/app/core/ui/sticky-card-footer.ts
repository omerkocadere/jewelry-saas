import type { CardPassThrough } from 'primeng/types/card';

/**
 * A card form's footer — its Save — kept within reach of the thumb: sticky at the bottom of the screen
 * while the card is on it, and back at the card's end once the card is scrolled past.
 *
 * The primary action may not scroll away under a long form (`frontend.md`, Mobile-first), and a screen of
 * cards that each save on their own cannot pin one bar to the viewport: it would float over cards it does
 * not save. PrimeNG renders the footer inside the card's body, which is as tall as the card, so `sticky`
 * is bounded by the card for free. It bleeds to the card's edges (`--p-card-body-padding`) on the card's
 * own background, so what scrolls beneath it is hidden. No rule above it: the background already does
 * that job, and a line over every Save only added one more line to a screen that has plenty.
 */
export const STICKY_CARD_FOOTER: CardPassThrough = {
  footer: {
    class:
      'bg-content sticky bottom-0 z-10 -mx-(--p-card-body-padding) px-(--p-card-body-padding) py-1',
  },
};
