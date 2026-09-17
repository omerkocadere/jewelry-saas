import type { VaultHoldingDto, VaultSummaryDto } from '@core/api/models';
import { describe, expect, it } from 'vitest';
import { vaultContentsView } from './vault-contents-view';

/**
 * What a Kasa card prints, from the server's summary — the unit each figure is written in, whether
 * there is a silver line at all, and how old the rate the cash was divided by is.
 */
describe('vaultContentsView', () => {
  // Local wall-clock times, because "the same day" is the jeweler's day, not UTC's.
  const now = new Date(2026, 8, 17, 15, 0);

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
    asset: { kind: 'SilverBar', currency: null, purity: '999', goldCoinId: null, assetKey: 'SBAR:999' },
    quantity: 100,
    fineValue: 99.9,
    fineMetal: 'Silver',
  });

  const summary = (overrides: Partial<VaultSummaryDto> = {}): VaultSummaryDto => ({
    id: 1,
    name: 'Çekmece 1',
    code: null,
    kind: 'Drawer',
    storeId: 1,
    storeName: 'Merkez',
    isActive: true,
    holdings: [lira, holding({})],
    totalPureGold: 8.311,
    totalPureSilver: 0,
    isTotalComplete: true,
    rates: [],
    lastMovementAt: null,
    ...overrides,
  });

  it('writes every row in the unit of its own register', () => {
    const view = vaultContentsView(summary({ holdings: [lira, silverBar] }), now);

    expect(view.rows.map((row) => row.unit)).toEqual(['PureGoldGram', 'PureSilverGram']);
  });

  it('keeps the rows in the order the server sent them', () => {
    const view = vaultContentsView(summary(), now);

    expect(view.rows.map((row) => row.asset.assetKey)).toEqual(['CASH:TRY', 'COIN:7']);
  });

  it('prints no silver line for a drawer that holds no silver', () => {
    expect(vaultContentsView(summary(), now).totalPureSilver).toBeNull();
  });

  it('prints the silver total when there is silver', () => {
    const view = vaultContentsView(
      summary({ holdings: [silverBar], totalPureSilver: 99.9 }),
      now,
    );

    expect(view.totalPureSilver).toBe(99.9);
  });

  it('carries the totals and whether they are the whole drawer', () => {
    const view = vaultContentsView(summary({ totalPureGold: 8.025, isTotalComplete: false }), now);

    expect(view.totalPureGold).toBe(8.025);
    expect(view.isComplete).toBe(false);
  });

  it('says a drawer with no rows is empty', () => {
    expect(vaultContentsView(summary({ holdings: [] }), now).isEmpty).toBe(true);
    expect(vaultContentsView(summary(), now).isEmpty).toBe(false);
  });

  describe('rate line', () => {
    it('prints only the time for a rate read today', () => {
      const asOf = new Date(2026, 8, 17, 14, 32).toISOString();
      const view = vaultContentsView(
        summary({ rates: [{ currency: 'TRY', price: 7000, asOf }] }),
        now,
      );

      expect(view.rates).toEqual([
        { currency: 'TRY', price: 7000, asOf, timeFormat: 'HH:mm' },
      ]);
    });

    it('adds the date to a rate read on another day, so a stale quote cannot pass for today', () => {
      const asOf = new Date(2026, 8, 12, 17, 59).toISOString();
      const [rate] = vaultContentsView(
        summary({ rates: [{ currency: 'USD', price: 200, asOf }] }),
        now,
      ).rates;

      expect(rate.timeFormat).toBe('dd.MM HH:mm');
    });

    it('prints no time for a rate nobody stamped', () => {
      const [rate] = vaultContentsView(
        summary({ rates: [{ currency: 'TRY', price: 7000, asOf: null }] }),
        now,
      ).rates;

      expect(rate.asOf).toBeNull();
      expect(rate.timeFormat).toBeNull();
    });
  });
});
