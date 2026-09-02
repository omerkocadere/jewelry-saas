import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import type { VaultAssetsDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { FineGramPipe, SettlementPipe } from '@shared/money';
import { ValuableNamer, kindIcon, kindTone } from '@shared/valuables/valuable';

/**
 * What the drawers hold — the metal, the money, and whatever is walking between two counters.
 *
 * <p><b>Money is a list of its own, never a row beside the grams.</b> Printed in the same column as
 * a metal figure it invites the one addition this whole screen refuses: lira and grams share no
 * scale, and neither do lira and dollars.</p>
 *
 * <p><b>In-transit gets its own block rather than being folded into the matching drawer row.</b>
 * A pending transfer is in the totals because the shop owns it, and on separate rows because it is
 * in no drawer: added to the row, the screen would print 25 gr where the çekmece card prints 20 and
 * neither figure would be wrong.</p>
 */
@Component({
  selector: 'app-vault-assets',
  imports: [FineGramPipe, SettlementPipe],
  templateUrl: './vault-assets.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class VaultAssets {
  protected readonly t = injectT();
  protected readonly namer = inject(ValuableNamer);

  protected readonly icon = kindIcon;
  protected readonly tone = kindTone;

  readonly vault = input.required<VaultAssetsDto>();

  /** Drawn only when a transfer is actually in flight, which is far from every day. */
  protected readonly hasInTransit = computed(() => this.vault().inTransit.length > 0);

  protected readonly isEmpty = computed(() => {
    const vault = this.vault();

    return vault.rows.length === 0 && vault.inTransit.length === 0 && vault.cash.length === 0;
  });
}
