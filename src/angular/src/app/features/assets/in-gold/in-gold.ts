import { Component, inject, input, LOCALE_ID } from '@angular/core';
import { injectT } from '@core/i18n';
import { FinePipe, formatGrams } from '@shared/money';

/**
 * One line of money's has at today's rate, under its amount — or "kur yok" where nothing could say.
 *
 * <p>Marked with the rate's own sign, `pi-sync`, which is also what the rate line on the money tile
 * carries: the rate is what moves this figure between two refreshes, and the two marks tie the figure
 * to what explains it. The Kasa card marks its cash the same way.</p>
 */
@Component({
  selector: 'app-in-gold',
  imports: [FinePipe],
  host: { class: 'text-muted-color flex items-baseline gap-1.5 text-sm tabular-nums' },
  template: `
    @if (fine() !== null) {
      <i class="pi pi-sync text-xs" aria-hidden="true"></i>
      <span class="sr-only">{{ t('vault.floatsWithRate') }}</span>
      ≈
      @if (bare()) {
        {{ bareText() }}
      } @else {
        {{ fine() | fine: 'PureGoldGram' }}
      }
    } @else {
      {{ t('vault.noRate') }}
    }
  `,
})
export class InGold {
  protected readonly t = injectT();

  /** Has altın at today's rate; <code>null</code> when no rate could value it. */
  readonly fine = input.required<number | null>();

  /**
   * The figure without its unit, for a column whose heading names it — the dashboard's lists and the
   * kasa lists print has this way, so a column reads as numbers down it.
   */
  readonly bare = input(false);

  private readonly locale = inject(LOCALE_ID);

  protected bareText(): string {
    return formatGrams(this.fine() ?? 0, this.locale);
  }
}
