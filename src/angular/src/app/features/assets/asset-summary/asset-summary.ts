import { Component, computed, input } from '@angular/core';
import type { AssetsDto } from '@core/api/models';
import { injectT } from '@core/i18n';
import { RateLines } from '@shared/valuables/rate-lines/rate-lines';
import { Message } from 'primeng/message';
import { REGISTER_METER_COLOR } from '../register-figures';
import { SplitTile, type SplitPart } from '../split-tile/split-tile';

/**
 * The drawers' part of any bar: the register's own colour, paler — mixed toward the card rather than
 * made transparent, so the meter's track never shows through and muddies it in either scheme. Paler in
 * every tile, so "kasada" reads the same way on gold, silver and money.
 */
function paler(color: string): string {
  return `color-mix(in srgb, ${color} 45%, var(--p-content-background))`;
}

const CASH_COLOR = 'var(--p-app-tender-cash)';

/** Tailwind needs whole class names to find them, so the column count is looked up, never built. */
const COLUMNS: Readonly<Record<number, string>> = {
  1: '',
  2: 'lg:grid-cols-2',
  3: 'lg:grid-cols-3',
};

/**
 * ⭐ The answers the screen exists for, side by side: how much gold, how much silver, how much money —
 * and for each, where it sits.
 *
 * <p><b>Three tiles of one shape</b> (`SplitTile`), each split by place: gold and silver between the
 * drawers and the shelves, money between the drawers and the bank. The places are the cards under the
 * row, so every part of every bar has a card that lists it.</p>
 *
 * <p><b>Nothing is added across tiles.</b> Gold and silver share no scale; money is has only at
 * today's rate, which is why its tile says "≈" — and it never joins the gold figure headed "Elimdeki
 * altın", whose grams a drawer can actually be opened to find.</p>
 *
 * <p>Silver takes a tile only in a shop that holds some, and money only where there is money: a tile
 * of noughts is a question nobody asked. The row always has as many equal columns as tiles.</p>
 */
@Component({
  selector: 'app-asset-summary',
  imports: [Message, RateLines, SplitTile],
  templateUrl: './asset-summary.html',
})
export class AssetSummary {
  protected readonly t = injectT();

  readonly assets = input.required<AssetsDto>();

  protected readonly goldParts = computed<SplitPart[]>(() => {
    const { vault, shelf } = this.assets();

    return this.byShelf(vault.fineGoldGrams, shelf.fineCostGoldGrams, REGISTER_METER_COLOR.Gold);
  });

  protected readonly silverParts = computed<SplitPart[]>(() => {
    const { vault, shelf } = this.assets();

    return this.byShelf(
      vault.fineSilverGrams,
      shelf.fineCostSilverGrams,
      REGISTER_METER_COLOR.Silver,
    );
  });

  /**
   * Whether the shop holds any silver at all: in a drawer, in flight, or a hallmark on the shelf.
   *
   * <p>Asked of what is held rather than of the silver total, which is withheld — null — from a
   * reader who may not see cost. Read off that total, a gold-only shop would show such a reader a silver
   * tile of nothing but a lock; the shelf's hallmark rows are never withheld, so they answer the
   * question for everyone.</p>
   */
  protected readonly showsSilver = computed(() => {
    const { vault, shelf } = this.assets();

    return vault.fineSilverGrams !== 0 || shelf.rows.some((row) => row.metal === 'Silver');
  });

  /**
   * Whether there is money to state: cash in a drawer or on its way between two, or an account holding
   * something. An account at nought still gets its line on the Bankada card, but not a tile of its own.
   */
  protected readonly showsMoney = computed(() => {
    const { vault, bank } = this.assets();

    return (
      vault.cash.length > 0 ||
      vault.inTransitCash.length > 0 ||
      bank.some((account) => account.amount !== 0)
    );
  });

  /** The drawers' and the bank's part of the money — the bank only where the shop has an account. */
  protected readonly moneyParts = computed<SplitPart[]>(() => {
    const { moneyInGold, bank } = this.assets();

    return [
      {
        key: 'vault',
        label: this.t('assets.inVault'),
        value: moneyInGold.vaultFineGoldGrams,
        color: paler(CASH_COLOR),
      },
      ...(bank.length > 0
        ? [
            {
              key: 'bank',
              label: this.t('assets.atBank'),
              value: moneyInGold.bankFineGoldGrams,
              color: CASH_COLOR,
            },
          ]
        : []),
    ];
  });

  protected readonly columns = computed(
    () => COLUMNS[1 + Number(this.showsSilver()) + Number(this.showsMoney())],
  );

  private byShelf(inVault: number, onShelf: number | null, color: string): SplitPart[] {
    return [
      { key: 'vault', label: this.t('assets.inVault'), value: inVault, color: paler(color) },
      { key: 'shelf', label: this.t('assets.onShelf'), value: onShelf ?? 0, color },
    ];
  }
}
