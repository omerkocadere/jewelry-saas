import { metalsTraded } from './metals-traded';

/** A year of sales, in the three figures the rule reads. */
function sales(count: number, gold: number, silver: number) {
  return {
    totalSaleCount: count,
    totalFineValueGoldGrams: gold,
    totalFineValueSilverGrams: silver,
  };
}

function stock(gold: number, silver: number) {
  return { totalFineCostGoldGrams: gold, totalFineCostSilverGrams: silver };
}

describe('metalsTraded', () => {
  it('counts a metal the tenant sold in the year', () => {
    expect(metalsTraded(sales(40, 320, 15), stock(0, 0))).toEqual({ gold: true, silver: true });
  });

  it('drops a metal the tenant holds and never sells', () => {
    // Ninety grams of silver in the case and not a gram of it sold all year: a silver column on this
    // tenant's sales reports is a column of noughts, on every period, for ever.
    expect(metalsTraded(sales(40, 320, 0), stock(2400, 90))).toEqual({ gold: true, silver: false });
  });

  it('goes by what a tenant holds until it has sold anything at all', () => {
    // A tenant in its first week has no sales to read its trade off. Its stock is the only evidence,
    // and a gold jeweler should not open on a report with no gold in it.
    expect(metalsTraded(sales(0, 0, 0), stock(2400, 0))).toEqual({ gold: true, silver: false });
  });

  it('stops going by the stock at the first sale', () => {
    // One watch sold, gold and silver on the shelf and none of either out of the door yet.
    expect(metalsTraded(sales(1, 0, 0), stock(2400, 90))).toEqual({ gold: false, silver: false });
  });

  it('reads no stock as holding nothing, while the inventory report is still on its way', () => {
    expect(metalsTraded(sales(0, 0, 0), null)).toEqual({ gold: false, silver: false });
    expect(metalsTraded(sales(12, 80, 0), null)).toEqual({ gold: true, silver: false });
  });
});
