import { Component, computed, inject, input } from '@angular/core';
import type { VaultSummaryDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { FinePipe, fineUnitKey, GramPipe } from '@shared/money';
import { RateLines } from '@shared/valuables/rate-lines/rate-lines';
import { kindIcon, kindTone, ValuableNamer } from '@shared/valuables/valuable';
import { Message } from 'primeng/message';
import { TableModule } from 'primeng/table';
import { vaultContentsView } from './vault-contents-view';

/**
 * What a drawer holds, measured in has — one row per holding with its quantity and what it counts
 * for, then the has altın total under the list and the has gümüş beside it.
 *
 * <p>Shared by the Kasa screen and the counter's "kasada ne var" panel: a seller about to hand out a
 * çeyrek wants the same numbers the Kasa card shows, and a second copy of this markup is a second
 * place for a row to drift from the total under it.</p>
 *
 * <p><b>Contents only — no name, no store, no buttons.</b> The two callers frame it differently: the
 * Kasa card puts a header and its two actions around it, the counter puts it in a side panel. What
 * they share is exactly the numbers.</p>
 *
 * <p><b>Every figure is the server's.</b> A holding the server could not value arrives without a has
 * figure and prints "kur yok"; the totals then leave it out and the card says so. Cash is the one row
 * whose has figure moves with the rate, and it carries the same mark as the rate line under the list,
 * so the reader can see which figures that rate explains.</p>
 */
@Component({
  selector: 'app-vault-contents',
  imports: [FinePipe, GramPipe, Message, RateLines, TableModule],
  templateUrl: './vault-contents.html',
  // `display: contents`, so the blocks below are laid out by whatever flex column wraps this tag
  // rather than by the tag itself — the caller's `gap-*` spaces them.
  host: { class: 'contents' },
})
export class VaultContents {
  protected readonly namer = inject(ValuableNamer);
  protected readonly t = injectT();

  readonly vault = input.required<VaultSummaryDto | null>();

  /**
   * Whether the rate line closes the list. A screen that shows several drawers side by side says it
   * once for all of them instead — the rate is the tenant's, the same under every card.
   */
  readonly showRates = input(true);

  protected readonly icon = kindIcon;
  protected readonly tone = kindTone;
  protected readonly unitKey = fineUnitKey;

  protected readonly view = computed(() => {
    const vault = this.vault();

    return vault ? vaultContentsView(vault) : null;
  });

  /** A copy: `p-table` takes a mutable array, and the view's rows are read-only. */
  protected readonly rows = computed(() => [...(this.view()?.rows ?? [])]);
}
