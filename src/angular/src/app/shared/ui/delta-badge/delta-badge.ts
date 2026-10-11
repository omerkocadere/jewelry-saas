import { Component, computed, input } from '@angular/core';
import { STAT_ACCENT_CLASSES, StatAccent } from '../stat-card/stat-accent';
import { DeltaReading, toneAccent } from './delta';

/**
 * A change, drawn: the arrow and the figure in the verdict's colour, then the words saying what it
 * was measured against.
 *
 * **Only the arrow and the figure take the colour**; the caption after them stays in the page's, so
 * the one thing that says "better" or "worse" is the one thing that is coloured.
 *
 * **The host wraps between the figure and its caption, never inside either.** Left to wrap anywhere,
 * "↓ -100% ortalamaya göre" broke after "ortalamaya" and the arrow and the number floated at the
 * midpoint of a two-line caption instead of sitting on its first line.
 *
 * Takes a finished {@link DeltaReading} rather than a raw change, because the metric tile needs the
 * same reading for its own ground colour and must not compute it twice.
 */
@Component({
  selector: 'app-delta-badge',
  host: { class: 'flex flex-wrap items-center gap-x-1' },
  template: `
    <span
      class="inline-flex items-center gap-1 font-semibold tabular-nums whitespace-nowrap"
      [class]="textClass()"
    >
      <i class="pi text-xs" [class]="reading().icon" aria-hidden="true"></i>
      {{ reading().text }}
    </span>
    @if (label(); as text) {
      <span class="whitespace-nowrap text-muted-color">{{ text }}</span>
    }
  `,
})
export class DeltaBadge {
  readonly reading = input.required<DeltaReading>();

  /** What the change was measured against — "önceki 30 güne göre". Omitted where a row already says. */
  readonly label = input<string>();

  /**
   * Set only by a tile that stands for a state and so has a colour of its own; the figure then
   * follows the tile rather than its own verdict.
   */
  readonly accent = input<StatAccent>();

  protected readonly textClass = computed(
    () => STAT_ACCENT_CLASSES[this.accent() ?? toneAccent(this.reading().tone)].text,
  );
}
