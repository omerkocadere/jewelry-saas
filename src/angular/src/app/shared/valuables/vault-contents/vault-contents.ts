import { Component, computed, inject, input } from '@angular/core';
import type { VaultSummaryDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { FineGramPipe, SettlementPipe } from '@shared/money';
import { kindIcon, kindTone, ValuableNamer } from '@shared/valuables/valuable';

/**
 * What a drawer holds — the fine-gold headline, the cash kept apart by currency, then a row per coin,
 * scrap and bullion.
 *
 * <p>Extracted from the "Kasam" card once the counter needed the same list: a seller about to hand out
 * a çeyrek wants the same four numbers the drawer screen shows, and a second copy of this markup is a
 * second place for the fine-weight line to drift from the headline above it.</p>
 *
 * <p><b>Contents only — no name, no store, no buttons.</b> The two callers frame it differently: the
 * drawer screen puts a header and a "record a movement" button around it, the counter tucks it behind
 * a disclosure inside the sell basket. What they share is exactly the numbers.</p>
 *
 * <p>Nothing is ever summed across units. Fine gold is the one roll-up, because it is the one the
 * jeweler asks for out loud; lira, dollars and grams of silver each stay on their own line.</p>
 */
@Component({
  selector: 'app-vault-contents',
  imports: [FineGramPipe, SettlementPipe],
  templateUrl: './vault-contents.html',
  // `display: contents`, so the blocks below are laid out by whatever flex column wraps this tag
  // rather than by the tag itself. Without it the host becomes one anonymous block and the caller's
  // `gap-*` collapses to a single gap around the whole group — which is how the extraction would have
  // silently changed the drawer card's spacing.
  host: { class: 'contents' },
})
export class VaultContents {
  protected readonly namer = inject(ValuableNamer);
  protected readonly t = injectT();

  readonly vault = input.required<VaultSummaryDto | null>();

  /**
   * Whether to print the fine-gold headline.
   *
   * Off where the caller has already put that number somewhere of its own — the counter shows it on
   * the disclosure's own summary line, so printing it again one row down says the same thing twice.
   */
  readonly showTotal = input(true);

  protected readonly icon = kindIcon;
  protected readonly tone = kindTone;

  protected readonly cash = computed(() => this.vault()?.cashByCurrency ?? []);
  protected readonly balances = computed(() => this.vault()?.balances ?? []);

  /** A new drawer, or one that has been emptied — both are worth saying out loud. */
  protected readonly isEmpty = computed(
    () => this.cash().length === 0 && this.balances().length === 0,
  );
}
