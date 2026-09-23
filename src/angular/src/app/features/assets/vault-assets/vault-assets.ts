import { Component, computed, inject, input } from '@angular/core';
import type { VaultAssetRowDto, VaultAssetsDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { FineGramPipe } from '@shared/money';
import { EmptyState, Explain } from '@shared/ui';
import { ValuableNamer, kindIcon, kindTone } from '@shared/valuables/valuable';
import { Card } from 'primeng/card';
import { HoldingRow, type Holding } from '../holding-row/holding-row';
import { registersHeld, withShares } from '../register-figures';

/**
 * What the drawers hold in metal, and whatever metal is walking between two counters.
 *
 * <p><b>Every row is the has the shop counts it at</b>, not the metal assayed inside it: the tenant's own
 * has çarpanı for a çeyrek and its has milyemi for hurda, off the same board the Kasa card, a transfer and
 * a fiş read. The spread between that and the hallmark is the shop's margin rather than a cost, which is
 * why these figures stay visible to every role while the shelf's has does not.</p>
 *
 * <p><b>Money is not here.</b> The drawers' cash is on the screen's money card beside the bank, once. A
 * list of grams with a lira line at its foot invites the one addition this whole screen refuses, and it
 * printed the same cash a second time.</p>
 *
 * <p><b>In-transit gets its own block rather than being folded into the matching drawer row.</b>
 * A pending transfer is in the totals because the shop owns it, and on separate rows because it is
 * in no drawer: added to the row, the screen would print 25 gr where the çekmece card prints 20 and
 * neither figure would be wrong.</p>
 */
@Component({
  selector: 'app-vault-assets',
  imports: [Card, EmptyState, Explain, FineGramPipe, HoldingRow],
  templateUrl: './vault-assets.html',
})
export class VaultAssets {
  protected readonly t = injectT();
  private readonly namer = inject(ValuableNamer);

  readonly vault = input.required<VaultAssetsDto>();

  /** The has the drawers add up to, one line per register they hold. */
  protected readonly registers = computed(() =>
    registersHeld(this.vault().fineGoldGrams, this.vault().fineSilverGrams),
  );

  /**
   * The held rows and the envelopes, measured as one section: the drawer totals include what is in
   * flight, so the two lists share those totals out between them.
   */
  private readonly lists = computed(() => {
    const vault = this.vault();
    const held = vault.rows.map((row) => this.toHolding(row, false));
    const moving = vault.inTransit.map((row) => this.toHolding(row, true));
    const measured = withShares([...held, ...moving], {
      Gold: vault.fineGoldGrams,
      Silver: vault.fineSilverGrams,
    });

    return { held: measured.slice(0, held.length), inTransit: measured.slice(held.length) };
  });

  protected readonly held = computed(() => this.lists().held);

  /** Drawn only when a transfer is actually in flight, which is far from every day. */
  protected readonly inTransit = computed(() => this.lists().inTransit);

  /** No metal held or in flight — the drawers' cash is the money card's to state. */
  protected readonly isEmpty = computed(
    () => this.vault().rows.length === 0 && this.vault().inTransit.length === 0,
  );

  private toHolding(row: VaultAssetRowDto, inTransit: boolean): Omit<Holding, 'share'> {
    const kind = row.asset.kind;

    return {
      key: row.asset.assetKey,
      icon: inTransit ? 'pi-arrows-h text-muted-color' : `${kindIcon(kind)} ${kindTone(kind)}`,
      label: this.namer.label(row.asset),
      detail: this.namer.quantity(row.asset, row.quantity),
      // Silver holds no fine gold and gold no fine silver, so a row states the one figure it has; a
      // nought under the other would read as worthless rather than as metal it does not measure.
      fine: registersHeld(row.fineGoldGrams, row.fineSilverGrams)[0] ?? null,
    };
  }
}

/**
 * Nothing in the drawers — held, in flight, or in cash.
 *
 * Exported because the parent screen asks the same question with the shelves added, and a second
 * spelling of it there means the next thing a drawer can hold gets remembered in one file and not the
 * other.
 */
export function vaultIsEmpty(vault: VaultAssetsDto): boolean {
  return vault.rows.length === 0 && vault.inTransit.length === 0 && vault.cash.length === 0;
}
