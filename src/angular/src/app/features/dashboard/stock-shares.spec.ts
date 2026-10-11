import type {
  CategoryDistributionDto,
  PurityDistributionDto,
  StoreDistributionDto,
  TenantReportDto,
} from '@core/api/models';
import { offShelfCount, rankedSales, stockShares } from './stock-shares';

function category(id: number, count: number, gold: number, silver = 0): CategoryDistributionDto {
  return {
    categoryId: id,
    categoryName: `c${id}`,
    productCount: count,
    recentSaleCount: 0,
    fineCostGoldGrams: gold,
    fineCostSilverGrams: silver,
    grossGoldGrams: 0,
    grossSilverGrams: 0,
  };
}

function store(id: number, count: number, gold: number, silver = 0): StoreDistributionDto {
  return {
    storeId: id,
    storeName: `s${id}`,
    productCount: count,
    fineCostGoldGrams: gold,
    fineCostSilverGrams: silver,
    grossGoldGrams: 0,
    grossSilverGrams: 0,
  };
}

function purity(value: number, count: number, grams: number): PurityDistributionDto {
  return { purity: value, productCount: count, fineCostGrams: grams, grossWeightGrams: 0 };
}

function report(patch: Partial<TenantReportDto> = {}): TenantReportDto {
  return {
    totalProducts: 0,
    totalFineCostGoldGrams: 0,
    totalFineCostSilverGrams: 0,
    totalGrossGoldGrams: 0,
    totalGrossSilverGrams: 0,
    totalIncompleteProducts: 0,
    totalFixedCostProducts: 0,
    goldPurityDistribution: [],
    silverPurityDistribution: [],
    categoryDistribution: [],
    recentSalesDays: 90,
    storeDistribution: [],
    stockAgeBuckets: [],
    oldestProducts: [],
    dailyAdded: [],
    ...patch,
  };
}

describe('stockShares', () => {
  it('is null with no inventory yet — a dash column says less than no column at all', () => {
    expect(stockShares(null, 'category', 'gold')).toBeNull();
  });

  it('is null for sellers, who hold no stock', () => {
    const inventory = report({ categoryDistribution: [category(1, 4, 10)] });

    expect(stockShares(inventory, 'seller', 'gold')).toBeNull();
  });

  it('is null when the dimension holds nothing in the selected metric', () => {
    // A silver-only case read under the gold metric: every row is zero, and 0/0 is not a share.
    const inventory = report({ categoryDistribution: [category(1, 4, 0, 30)] });

    expect(stockShares(inventory, 'category', 'gold')).toBeNull();
  });

  it('splits a category dimension by the selected metric, keyed on category id', () => {
    const inventory = report({
      categoryDistribution: [category(7, 3, 30, 100), category(9, 1, 10, 300)],
    });

    expect(stockShares(inventory, 'category', 'gold')).toEqual(
      new Map([
        [7, 75],
        [9, 25],
      ]),
    );
    // The same rows under a different metric are a different split — which is the whole reason the
    // shares are recomputed per metric rather than fixed on the piece count.
    expect(stockShares(inventory, 'category', 'count')).toEqual(
      new Map([
        [7, 75],
        [9, 25],
      ]),
    );
    expect(stockShares(inventory, 'category', 'silver')).toEqual(
      new Map([
        [7, 25],
        [9, 75],
      ]),
    );
  });

  it('splits a store dimension on store id', () => {
    const inventory = report({ storeDistribution: [store(2, 1, 40), store(5, 3, 10)] });

    expect(stockShares(inventory, 'store', 'gold')).toEqual(
      new Map([
        [2, 80],
        [5, 20],
      ]),
    );
    expect(stockShares(inventory, 'store', 'count')).toEqual(
      new Map([
        [2, 25],
        [5, 75],
      ]),
    );
  });

  it('reads a metal purity list only under its own metric, never both at once', () => {
    const inventory = report({
      goldPurityDistribution: [purity(14, 1, 25), purity(22, 1, 75)],
      silverPurityDistribution: [purity(925, 1, 500)],
    });

    // The bug this pins: summing 100 g of gold with 500 g of silver and calling 22k "12.5% of the
    // case" divides two different substances into one percentage.
    expect(stockShares(inventory, 'purity', 'gold')).toEqual(
      new Map([
        [14, 25],
        [22, 75],
      ]),
    );
    expect(stockShares(inventory, 'purity', 'silver')).toEqual(new Map([[925, 100]]));
  });

  it('counts both metals under the piece count, where a piece is a piece', () => {
    const inventory = report({
      goldPurityDistribution: [purity(14, 3, 25)],
      silverPurityDistribution: [purity(925, 1, 500)],
    });

    expect(stockShares(inventory, 'purity', 'count')).toEqual(
      new Map([
        [14, 75],
        [925, 25],
      ]),
    );
  });
});

/** A ranking row: forty pieces sold, ten of them off the shelf. */
const MIXED = {
  totalSaleCount: 40,
  totalFineValueGoldGrams: 80,
  totalFineValueSilverGrams: 6,
  shelfSaleCount: 10,
  shelfFineValueGoldGrams: 32,
  shelfFineValueSilverGrams: 6,
};

describe('rankedSales', () => {
  it('reads shelf pieces alone wherever stock stands behind the dimension', () => {
    // Thirty çeyrek sold out of the drawer are sales, and are no part of what the case is compared
    // with: counted in, a store's share of sales would outgrow its share of stock on coins it never
    // stocked, and every row would read as wanting more of what it already holds.
    for (const dimension of ['category', 'purity', 'store'] as const) {
      expect(rankedSales(MIXED, dimension)).toEqual({ count: 10, gold: 32, silver: 6 });
    }
  });

  it('reads every sale for a seller, who holds no stock to be compared with', () => {
    expect(rankedSales(MIXED, 'seller')).toEqual({ count: 40, gold: 80, silver: 6 });
  });
});

describe('offShelfCount', () => {
  it('counts the pieces a stock-backed ranking leaves out', () => {
    const shelfOnly = { totalSaleCount: 5, shelfSaleCount: 5 };

    expect(offShelfCount([MIXED, shelfOnly])).toBe(30);
    expect(offShelfCount([shelfOnly])).toBe(0);
    expect(offShelfCount([])).toBe(0);
  });
});
