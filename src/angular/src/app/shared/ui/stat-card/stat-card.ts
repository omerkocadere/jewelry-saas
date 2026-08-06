import { Component, computed, input } from '@angular/core';
import { PaletteColor } from '@shared/types';

/**
 * Accent-tinted shell for dashboard metric cards.
 *
 * Exists because `summary-card` and `inventory-summary-card` opened with a byte-identical wrapper.
 * It owns two things: the chrome, and the `--accent` custom property.
 *
 * `--accent` cascades, so anything projected inside can reach the same ramp — `text-(--accent)` for
 * an icon, `bg-(--accent)/15` for its container — without repeating the colour logic or needing a
 * `dark:` variant. Opacity tints of an accent read correctly on a light or a dark page alike.
 *
 * Not `p-card`: these are deliberately tinted, whereas `p-card` paints `content.background`. Plain
 * panels should use `p-card` instead of this.
 */
@Component({
  selector: 'app-stat-card',
  template: `
    <div
      [style.--accent]="accent()"
      class="h-full flex flex-col rounded-border border border-(--accent)/25 bg-(--accent)/8 p-3 sm:p-4 xl:p-3 shadow-sm hover:shadow-md transition-shadow"
    >
      <ng-content />
    </div>
  `,
})
export class StatCard {
  readonly color = input.required<PaletteColor>();

  /**
   * The palette's 500 stop, as the CSS variable PrimeNG emits for it.
   *
   * A variable rather than class strings because a card needs a background tint, a border and an
   * icon colour from the same ramp: spelling those out per palette means 22 × N hand-written strings
   * to keep in sync, doubled again for dark mode. One `--accent` plus opacity modifiers covers every
   * palette in both colour schemes, since a tint of an accent reads correctly on any background.
   */
  protected readonly accent = computed(() => `var(--p-${this.color()}-500)`);
}
