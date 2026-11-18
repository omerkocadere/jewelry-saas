import { Component, computed, inject, input } from '@angular/core';
import type { CashBalanceDto, VaultAssetRowDto, VaultAssetsDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { EmptyState, Explain } from '@shared/ui';
import { ValuableNamer, kindIcon, kindTone } from '@shared/valuables/valuable';
import { Card } from 'primeng/card';
import { HoldingsTable, type Holding } from '../holdings-table/holdings-table';
import { MoneyTable, type MoneyLine } from '../money-table/money-table';
import { registerFigure, withShares } from '../register-figures';
import { RegisterHeading } from '../register-heading/register-heading';

/**
 * Kasada — what the drawers hold: their metal, whatever metal is walking between two counters, and
 * their cash.
 *
 * <p><b>Every row is the has the tenant counts it at</b>, not the metal assayed inside it: the tenant's own
 * has çarpanı for a çeyrek and its has milyemi for hurda, off the same board the Kasa card, a transfer and
 * a fiş read. The spread between that and the hallmark is the tenant's margin rather than a cost, which is
 * why these figures stay visible to every role while the shelf's has does not.</p>
 *
 * <p><b>The cash is here, and outside the total.</b> The card is the place, so everything in the drawers
 * is on it — the owner reads "kasada ne var" in one card. It sits under its own "Nakit" heading, each
 * currency with its amount and its has at today's rate, and <b>never joins the heading's has</b>: that
 * figure is metal, and grams of banknotes added to it would be the one sum this screen refuses. The lira
 * figure is printed here and nowhere else; the money tile carries only the has.</p>
 *
 * <p><b>In-transit gets its own block rather than being folded into the matching drawer row.</b>
 * A pending transfer is in the totals because the tenant owns it, and on separate rows because it is
 * in no drawer: added to the row, the screen would print 25 gr where the çekmece card prints 20 and
 * neither figure would be wrong. Money in an envelope is listed there too, with the money tile counting
 * it — it used to be in no figure at all until someone accepted the transfer.</p>
 */
@Component({
  selector: 'app-vault-assets',
  imports: [Card, EmptyState, Explain, HoldingsTable, MoneyTable, RegisterHeading],
  templateUrl: './vault-assets.html',
})
export class VaultAssets {
  protected readonly t = injectT();
  private readonly namer = inject(ValuableNamer);

  readonly vault = input.required<VaultAssetsDto>();

  /**
   * The held rows and the envelopes, measured as one section: the drawer totals include what is in
   * flight, so the two lists share those totals out between them. The envelopes are drawn only when a
   * transfer is actually in flight, which is far from every day.
   */
  protected readonly lists = computed(() => {
    const vault = this.vault();
    const held = vault.rows.map((row) => this.toHolding(row, false));
    const moving = vault.inTransit.map((row) => this.toHolding(row, true));
    const measured = withShares([...held, ...moving], {
      Gold: vault.fineGoldGrams,
      Silver: vault.fineSilverGrams,
    });

    return { held: measured.slice(0, held.length), inTransit: measured.slice(held.length) };
  });

  /** The drawers' cash, and the cash in envelopes between two of them — which only the icon tells apart. */
  protected readonly cash = computed(() =>
    this.moneyLines(this.vault().cash, 'pi-money-bill text-tender-cash'),
  );

  protected readonly cashInTransit = computed(() =>
    this.moneyLines(this.vault().inTransitCash, 'pi-arrows-h text-muted-color'),
  );

  /** Nothing held, nothing in flight and no cash. */
  protected readonly isEmpty = computed(() => vaultIsEmpty(this.vault()));

  private moneyLines(rows: readonly CashBalanceDto[], icon: string): MoneyLine[] {
    return rows.map((row) => ({
      key: row.currency,
      icon,
      label: this.t('settlementUnit.' + row.currency),
      link: null,
      currency: row.currency,
      amount: row.amount,
      fineGoldGrams: row.fineGoldGrams,
    }));
  }

  private toHolding(row: VaultAssetRowDto, inTransit: boolean): Omit<Holding, 'share'> {
    const kind = row.asset.kind;

    return {
      key: row.asset.assetKey,
      icon: inTransit ? 'pi-arrows-h text-muted-color' : `${kindIcon(kind)} ${kindTone(kind)}`,
      label: this.namer.label(row.asset),
      quantity: this.namer.quantity(row.asset, row.quantity),
      weight: null,
      // A nought — a coin the catalog no longer carries — states no figure rather than a worthless one,
      // the rule `registersHeld` applies to a heading.
      fine: row.fineGrams ? registerFigure(row.fineGrams, row.metal) : null,
    };
  }
}

/**
 * Nothing in the drawers and nothing between them — no metal and no cash, held or in flight.
 *
 * Exported because the parent screen asks the same question with the shelves added, and a second
 * spelling of it there means the next thing a drawer can hold gets remembered in one file and not the
 * other.
 */
export function vaultIsEmpty(vault: VaultAssetsDto): boolean {
  return (
    vault.rows.length === 0 &&
    vault.inTransit.length === 0 &&
    vault.cash.length === 0 &&
    vault.inTransitCash.length === 0
  );
}
