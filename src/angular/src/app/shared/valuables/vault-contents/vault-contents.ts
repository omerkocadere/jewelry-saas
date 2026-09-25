import { DatePipe } from '@angular/common';
import { Component, computed, inject, input } from '@angular/core';
import type { VaultSummaryDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { FineGramPipe, FinePipe, fineUnitKey, SettlementPipe } from '@shared/money';
import { kindIcon, kindTone, ValuableNamer } from '@shared/valuables/valuable';
import { Message } from 'primeng/message';
import { vaultContentsView } from './vault-contents-view';

/**
 * What a drawer holds, measured in has — the has altın headline, the has gümüş beside it, then one
 * row per holding with its quantity and what it counts for.
 *
 * <p>Shared by the Kasa screen and the counter's "kasada ne var" panel: a seller about to hand out a
 * çeyrek wants the same numbers the Kasa card shows, and a second copy of this markup is a second
 * place for a row to drift from the total above it.</p>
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
  imports: [DatePipe, FineGramPipe, FinePipe, Message, SettlementPipe],
  templateUrl: './vault-contents.html',
  // `display: contents`, so the blocks below are laid out by whatever flex column wraps this tag
  // rather than by the tag itself — the caller's `gap-*` spaces them.
  host: { class: 'contents' },
})
export class VaultContents {
  protected readonly namer = inject(ValuableNamer);
  protected readonly t = injectT();

  readonly vault = input.required<VaultSummaryDto | null>();

  protected readonly icon = kindIcon;
  protected readonly tone = kindTone;
  protected readonly unitKey = fineUnitKey;

  // `new Date()` is read when a summary arrives, which is the moment "today" is asked about: a
  // refresh brings a new summary and a new reading with it.
  protected readonly view = computed(() => {
    const vault = this.vault();

    return vault ? vaultContentsView(vault, new Date()) : null;
  });
}
