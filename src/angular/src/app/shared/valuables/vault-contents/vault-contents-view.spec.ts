import type { VaultHoldingDto, VaultSummaryDto } from '@core/api/models';
import { describe, expect, it } from 'vitest';
import { vaultContentsView } from './vault-contents-view';

/**
 * What a Kasa card prints, from the server's summary — the unit each figure is written in, and
 * whether there is a silver line at all. How old the rate is belongs to `rateLinesOf`.
 */
describe('vaultContentsView', () => {
  const holding = (overrides: Partial<VaultHoldingDto>): VaultHoldingDto => ({
    asset: { kind: 'GoldCoin', currency: null, purity: null, goldCoinId: 7, assetKey: 'COIN:7' },
    quantity: 5,
    fineValue: 8.025,
    fineMetal: 'Gold',
    floatsWithRate: false,
    ...overrides,
  });

  const lira = holding({
    asset: { kind: 'Cash', currency: 'TRY', purity: null, goldCoinId: null, assetKey: 'CASH:TRY' },
    quantity: 2000,
    fineValue: 0.286,
    floatsWithRate: true,
  });

  const silverBar = holding({
    asset: {
      kind: 'SilverBar',
      currency: null,
      purity: '999',
      goldCoinId: null,
      assetKey: 'SBAR:999',
    },
    quantity: 100,
    fineValue: 99.9,
    fineMetal: 'Silver',
  });

  const summary = (overrides: Partial<VaultSummaryDto> = {}): VaultSummaryDto => ({
    id: 1,
    name: 'Çekmece 1',
    code: null,
    kind: 'Drawer',
    currency: null,
    storeId: 1,
    storeName: 'Merkez',
    isActive: true,
    isStoreDefault: true,
    holdings: [lira, holding({})],
    totalPureGold: 8.311,
    isTotalPureGoldComplete: true,
    totalPureSilver: 0,
    isTotalPureSilverComplete: true,
    rates: [],
    ...overrides,
  });

  it('writes every row in the unit of its own register', () => {
    const view = vaultContentsView(summary({ holdings: [lira, silverBar] }));

    expect(view.rows.map((row) => row.unit)).toEqual(['PureGoldGram', 'PureSilverGram']);
  });

  it('keeps the rows in the order the server sent them', () => {
    const view = vaultContentsView(summary());

    expect(view.rows.map((row) => row.asset.assetKey)).toEqual(['CASH:TRY', 'COIN:7']);
  });

  it('prints no silver line for a drawer that holds no silver', () => {
    expect(vaultContentsView(summary()).totalPureSilver).toBeNull();
  });

  it('prints the silver total when there is silver', () => {
    const view = vaultContentsView(summary({ holdings: [silverBar], totalPureSilver: 99.9 }));

    expect(view.totalPureSilver).toBe(99.9);
  });

  it('carries the totals as the server sent them', () => {
    const view = vaultContentsView(summary({ totalPureGold: 8.025 }));

    expect(view.totalPureGold).toBe(8.025);
    expect(view.shortTotals).toEqual([]);
  });

  describe('a total a row was left out of', () => {
    it('names the gold total and leaves the silver one alone', () => {
      // Sterling nobody can value shortens the drawer's gold; the bar beside it is measured off its
      // hallmark, so warning over the silver figure too would be warning over a figure that is whole.
      const view = vaultContentsView(
        summary({
          holdings: [lira, silverBar],
          isTotalPureGoldComplete: false,
          totalPureSilver: 99.9,
        }),
      );

      expect(view.shortTotals).toEqual(['vault.totalPureGold']);
    });

    it('names the silver total and leaves the gold one alone', () => {
      const view = vaultContentsView(
        summary({
          holdings: [lira, silverBar],
          isTotalPureSilverComplete: false,
          totalPureSilver: 0,
        }),
      );

      expect(view.shortTotals).toEqual(['vault.totalPureSilver']);
    });

    it('names both when neither register is whole', () => {
      const view = vaultContentsView(
        summary({
          holdings: [lira, silverBar],
          isTotalPureGoldComplete: false,
          isTotalPureSilverComplete: false,
        }),
      );

      expect(view.shortTotals).toEqual(['vault.totalPureGold', 'vault.totalPureSilver']);
    });

    it('keeps the silver line for a drawer whose only bar could not be valued', () => {
      // Zero is what an unvalued bar leaves behind, and a warning pointing at a line the card never
      // drew points at nothing.
      const view = vaultContentsView(
        summary({
          holdings: [silverBar],
          totalPureSilver: 0,
          isTotalPureSilverComplete: false,
        }),
      );

      expect(view.totalPureSilver).toBe(0);
      expect(view.shortTotals).toEqual(['vault.totalPureSilver']);
    });

    it('says nothing about silver for a drawer that holds none', () => {
      const view = vaultContentsView(summary({ isTotalPureSilverComplete: false }));

      expect(view.totalPureSilver).toBeNull();
      expect(view.shortTotals).toEqual([]);
    });
  });

  it('draws a row for every holding and none for an empty drawer', () => {
    expect(vaultContentsView(summary({ holdings: [] })).rows).toEqual([]);
    expect(vaultContentsView(summary()).rows.length).toBe(summary().holdings.length);
  });
});
