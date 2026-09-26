import { booleanAttribute, Component, computed, input } from '@angular/core';
import { STAT_ACCENT_CLASSES, StatAccent } from './stat-accent';

/**
 * Accent-tinted shell for dashboard metric cards.
 *
 * Exists because `summary-card` and `inventory-summary-card` opened with a byte-identical wrapper.
 *
 * Colour comes straight from `kuyum-preset.ts`'s `accent-*`/`category-*` tokens — nothing is
 * computed, mixed, or read off PrimeNG's raw palette here. `color` just picks one of the app's
 * existing named tokens, and `STAT_ACCENT_CLASSES` maps it to plain, static Tailwind classes.
 * Every colour this card can show was already designed and made scheme-aware once, in the preset.
 *
 * Not `p-card`: these are deliberately tinted, whereas `p-card` paints `content.background`. Plain
 * panels should use `p-card` instead of this.
 *
 * No hover state of its own — most stat cards are plain, non-interactive tiles (every dashboard
 * and reports usage), so a hover affordance baked in here would tell the user they're clickable
 * when they're not. The one consumer that actually is clickable (`inventory-scan-report`'s
 * category switcher) puts its own hover/focus feedback on the `<button>` that wraps the card.
 *
 * The root carries `classes().text` too, not just `surface`/`edge` — `color` is CSS-inherited, so
 * every projected element reads it for free without repeating the binding.
 *
 * `exportAs: 'statCard'` so projected content can still read `classes()` off a template reference
 * (`<app-stat-card #card="statCard">` ... `[class]="card.classes().edge"`) for the few things that
 * don't inherit — a divider's `border-color`, or `app-stat-icon`'s own badge fill — instead of every
 * consumer re-importing `STAT_ACCENT_CLASSES` and recomputing the same lookup.
 */
@Component({
  selector: 'app-stat-card',
  exportAs: 'statCard',
  template: `
    <div class="h-full flex flex-col rounded-border border p-3 shadow-sm" [class]="rootClass()">
      <ng-content />
    </div>
  `,
})
export class StatCard {
  readonly color = input.required<StatAccent>();

  /**
   * Tints the ground and the edge only, leaving text in the page's own colour.
   *
   * For a tile whose figure has to stay the brightest thing on it: a whole card in one hue — title,
   * figure, caption — is right for a state ("3 overdue") and too loud for a reading, where the
   * colour is the verdict and the number is still the number. `MetricTile` sets it.
   */
  readonly plainText = input(false, { transform: booleanAttribute });

  readonly classes = computed(() => STAT_ACCENT_CLASSES[this.color()]);

  protected readonly rootClass = computed(() => {
    const { surface, edge, text } = this.classes();

    return this.plainText() ? `${surface} ${edge}` : `${surface} ${edge} ${text}`;
  });
}
