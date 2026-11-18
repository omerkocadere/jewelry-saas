import { stockAction, StockFacts } from './stock-action';

/** The tenant's own mean days to sell — every speed band below is relative to this. */
const TENANT = 13;

function row(sales: number, stock: number, days: number, saleCount = 100): StockFacts {
  return {
    salesSharePercent: sales,
    stockSharePercent: stock,
    averageDaysToSell: days,
    saleCount,
  };
}

describe('stockAction', () => {
  it('marks a fast, over-earning row undersupplied', () => {
    // Kolye: 20% of sales on 13.2% of the case, gone in 10 days.
    const verdict = stockAction(row(20, 13.2, 10), TENANT);

    expect(verdict).toMatchObject({
      action: 'undersupplied',
      reason: 'undersupplied',
      share: 'outpacing',
    });
    expect(verdict?.shareRatio).toBeCloseTo(20 / 13.2, 5);
  });

  it('warns only when a row both under-earns and moves slowly', () => {
    // Yüzük: 5% of sales on 15% of the case, 17 days — the one row worth an alarm.
    const verdict = stockAction(row(5, 15, 17), TENANT);

    expect(verdict).toMatchObject({
      action: 'oversupplied',
      reason: 'oversupplied',
      share: 'lagging',
      speed: 'slow',
    });
    // Reported the way it is said: the bigger share over the smaller, so the sentence never has to
    // handle a multiple below one.
    expect(verdict?.shareRatio).toBeCloseTo(3, 5);
  });

  it('leaves a deeply held but fast-moving row alone', () => {
    // Bilezik: the largest share of the case *and* the fastest turnover the tenant has. The old
    // sales-share-versus-stock-share arrow painted this the same warning colour as the row above,
    // which is the mistake this whole function exists to stop.
    expect(stockAction(row(19.9, 22.9, 6), TENANT)).toMatchObject({
      action: 'balanced',
      reason: 'deep',
      share: 'lagging',
      speed: 'fast',
    });
  });

  it('leaves a thin but slow-moving row alone', () => {
    // Kolye Ucu: 4% of sales on 3.1% of the case at 24 days. The two estimates disagree, which is
    // a reason to say nothing — not a reason to invent one.
    expect(stockAction(row(4, 3.1, 24), TENANT)).toMatchObject({
      action: 'balanced',
      reason: 'ample',
      share: 'outpacing',
      speed: 'slow',
    });
  });

  it('calls near-equal shares even, whatever the speed', () => {
    for (const days of [4, 13, 40]) {
      expect(stockAction(row(14.4, 14.9, days), TENANT)).toMatchObject({
        action: 'balanced',
        reason: 'even',
        share: 'level',
        shareRatio: null,
      });
    }
  });

  it('measures the share gap in proportion, so small rows are judged like large ones', () => {
    // 0.9 against 0.7 is a third clear of its shelf; 20 against 19 is level. A fixed number of
    // points cannot be right for both.
    expect(stockAction(row(0.9, 0.7, 5), TENANT)?.action).toBe('undersupplied');
    expect(stockAction(row(20, 19, 5), TENANT)?.reason).toBe('even');
  });

  it('does not call a row slow for being a little over the tenant average', () => {
    // 15 days against a 13-day tenant is normal; 17 is not.
    expect(stockAction(row(5, 15, 15), TENANT)?.action).toBe('balanced');
    expect(stockAction(row(5, 15, 17), TENANT)?.action).toBe('oversupplied');
  });

  it('bands the shelf life symmetrically, and calls the middle neither fast nor slow', () => {
    // The band that used to be described as "faster than the tenant average" while sitting *above*
    // it. 13 ÷ 1.25 = 10.4 and 13 × 1.25 = 16.25 are the edges.
    expect(stockAction(row(20, 13, 10), TENANT)?.speed).toBe('fast');
    expect(stockAction(row(20, 13, 11), TENANT)?.speed).toBe('typical');
    expect(stockAction(row(20, 13, 16), TENANT)?.speed).toBe('typical');
    expect(stockAction(row(20, 13, 17), TENANT)?.speed).toBe('slow');
  });

  it('refuses to judge a row with too few sales', () => {
    // Alyans: one sale in twelve months. Every ratio it has is noise, and "undersupplied" would be
    // advice built on a single transaction.
    expect(stockAction(row(0.1, 0.02, 6, 1), TENANT)).toBeNull();
    expect(stockAction(row(0.1, 0.02, 6, 10), TENANT)).not.toBeNull();
  });

  it('refuses to judge a zero share, which is sold out or off-metric and cannot say which', () => {
    // Under `count` a zero stock share means the case is empty of it; under `gold` it means the row
    // holds no gram-priced gold, which a case full of fixed-cost pieces also reports. Nothing here
    // separates the two — and no ratio can be taken against zero regardless.
    expect(stockAction(row(4, 0, 24), TENANT)).toBeNull();
    expect(stockAction(row(0, 15, 24), TENANT)).toBeNull();
  });

  it('refuses to judge without both halves of the picture', () => {
    expect(stockAction({ ...row(20, 13, 10), stockSharePercent: null }, TENANT)).toBeNull();
    expect(stockAction({ ...row(20, 13, 10), averageDaysToSell: null }, TENANT)).toBeNull();
    expect(stockAction(row(20, 13, 10), null)).toBeNull();
  });

  it('refuses to judge against a zero baseline, which would make every row slow', () => {
    expect(stockAction(row(5, 15, 1), 0)).toBeNull();
  });
});
