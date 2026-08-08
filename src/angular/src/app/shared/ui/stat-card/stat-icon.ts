import { Component, computed, input } from '@angular/core';
import { StatAccentClasses } from './stat-accent';

/**
 * The icon badge that sits inside a {@link StatCard}.
 *
 * Takes the resolved `classes` object rather than a `color` — `StatCard` already computed it once
 * (read it off `#card="statCard"`), and a second `color` input here would mean a second, redundant
 * `STAT_ACCENT_CLASSES` lookup for the exact value the card next to it already resolved. Split out
 * because `summary-card` and `inventory-summary-card` had each hand-written this exact badge (same
 * classes, same `'pi ' + icon` concatenation).
 *
 * The badge fill is `.badge`, not `.surface` — `.surface` is the same near-white wash the card
 * body itself already sits on, so a badge painted in it disappears into its own card. `.badge` is
 * `accentSurfaceEdge`'s stronger, more saturated stop used as a background instead of a border —
 * the same reason that stop exists at all, just reused here for a shape instead of a line.
 *
 * Size and alignment stay with the caller (`class="w-9 h-9 self-start"`) because the two consumers
 * genuinely differ there — a 6-column inventory grid keeps the badge small and pinned to the
 * title, a 2-column dashboard grid lets it grow at `sm:` and centre against the whole card.
 */
@Component({
  selector: 'app-stat-icon',
  host: {
    '[class]': 'hostClass()',
  },
  template: `<i [class]="'pi ' + icon() + ' text-lg sm:text-xl ' + classes().text"></i>`,
})
export class StatIcon {
  readonly icon = input.required<string>();
  readonly classes = input.required<StatAccentClasses>();

  protected readonly hostClass = computed(
    () => `shrink-0 rounded-xl flex items-center justify-center ${this.classes().badge}`,
  );
}
