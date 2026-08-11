import type {
  CategoryDistributionDto,
  SalesMonthDto,
  SalesReportDto,
  StockAgeBucketDto,
  TenantReportDto,
} from '@core/api/models';
import { detectAlerts } from './alert-rules';
import { computeCoverage, CRITICAL_MONTHS, OVERSTOCKED_MONTHS } from './stock-coverage';

// The dashboard's pure modules. Everything with a threshold in it lives here rather than in a
// component, precisely so the thresholds can be pinned without a TestBed — and so the alert strip
// and the supply table can never disagree, since both read the same functions.

function category(
  overrides: Partial<CategoryDistributionDto> & { productCount: number; recentSaleCount: number },
): CategoryDistributionDto {
  return {
    categoryId: 1,
    categoryName: 'Ring',
    pureGoldGrams: 0,
    pureSilverGrams: 0,
    grossGoldGrams: 0,
    grossSilverGrams: 0,
    ...overrides,
  };
}

/** What the server reports as its sales window — see `TenantReportDto.recentSalesDays`. */
const WINDOW_DAYS = 90;

describe('computeCoverage', () => {
  it('turns the reported sale count into a monthly rate over the reported window', () => {
    const [row] = computeCoverage([category({ productCount: 30, recentSaleCount: 30 })], WINDOW_DAYS);

    // 30 sold across the three-month window is 10 a month, so 30 in stock is three months of cover.
    expect(row.monthlyRate).toBe(10);
    expect(row.monthsOfCover).toBe(3);
    expect(row.status).toBe('healthy');
  });

  it('flags a category that runs out before a restock cycle closes', () => {
    const [row] = computeCoverage([category({ productCount: 2, recentSaleCount: 30 })], WINDOW_DAYS);

    expect(row.monthsOfCover).toBeLessThan(CRITICAL_MONTHS);
    expect(row.status).toBe('critical');
  });

  it('flags a category carrying more than half a year of demand', () => {
    const [row] = computeCoverage([category({ productCount: 100, recentSaleCount: 30 })], WINDOW_DAYS);

    expect(row.monthsOfCover).toBeGreaterThan(OVERSTOCKED_MONTHS);
    expect(row.status).toBe('overstocked');
  });

  it('reports no cover at all rather than an infinite one when nothing sold', () => {
    const [row] = computeCoverage([category({ productCount: 40, recentSaleCount: 0 })], WINDOW_DAYS);

    // Not `Infinity`, and not a very large number of months — there is simply no rate to divide by.
    expect(row.monthsOfCover).toBeNull();
    expect(row.status).toBe('stalled');
  });

  it('puts a sold-out category at the top rather than dropping it', () => {
    // The server sends this row at productCount 0 precisely so it can be seen — a shelf that emptied
    // while the category kept selling is the most urgent reorder there is, and the one row that used
    // to be missing entirely because it forms no group over active stock.
    const rows = computeCoverage([
      category({ categoryId: 1, categoryName: 'healthy', productCount: 30, recentSaleCount: 30 }),
      category({ categoryId: 2, categoryName: 'sold out', productCount: 0, recentSaleCount: 30 }),
    ], WINDOW_DAYS);

    expect(rows[0].categoryName).toBe('sold out');
    expect(rows[0].monthsOfCover).toBe(0);
    expect(rows[0].status).toBe('critical');
  });

  it('orders by how soon the shelf empties, with the never-selling rows last', () => {
    const rows = computeCoverage([
      category({ categoryId: 1, categoryName: 'stalled', productCount: 10, recentSaleCount: 0 }),
      category({ categoryId: 2, categoryName: 'overstocked', productCount: 90, recentSaleCount: 30 }),
      category({ categoryId: 3, categoryName: 'critical', productCount: 1, recentSaleCount: 30 }),
      category({ categoryId: 4, categoryName: 'healthy', productCount: 30, recentSaleCount: 30 }),
    ], WINDOW_DAYS);

    expect(rows.map((r) => r.categoryName)).toEqual([
      'critical',
      'healthy',
      'overstocked',
      'stalled',
    ]);
  });
});

// ============================================================
// Alert rules
// ============================================================

function bucket(fromDays: number, toDays: number | null, productCount: number): StockAgeBucketDto {
  return { fromDays, toDays, productCount, pureGoldGrams: 0, pureSilverGrams: 0 };
}

function inventory(overrides: Partial<TenantReportDto> = {}): TenantReportDto {
  return {
    totalProducts: 0,
    totalPureGoldGrams: 0,
    totalPureSilverGrams: 0,
    totalGrossGoldGrams: 0,
    totalGrossSilverGrams: 0,
    totalWeightlessProducts: 0,
    totalFixedCostProducts: 0,
    goldPurityDistribution: [],
    silverPurityDistribution: [],
    categoryDistribution: [],
    recentSalesDays: WINDOW_DAYS,
    storeDistribution: [],
    stockAgeBuckets: [bucket(0, 30, 0), bucket(31, 90, 0), bucket(91, 180, 0), bucket(181, null, 0)],
    oldestProducts: [],
    ...overrides,
  };
}

/** `counts` is oldest-first, exactly as the API sends it; the last entry is the current month. */
function sales(counts: number[]): SalesReportDto {
  const monthly: SalesMonthDto[] = counts.map((saleCount, i) => ({
    year: 2026,
    month: (i % 12) + 1,
    saleCount,
    pureGoldGrams: 0,
    pureSilverGrams: 0,
  }));

  return {
    totalSaleCount: counts.reduce((a, b) => a + b, 0),
    totalPureGoldGrams: 0,
    totalPureSilverGrams: 0,
    averageDaysToSell: null,
    monthly,
    byPurity: [],
    byCategory: [],
    byStore: [],
    bySeller: [],
  };
}

describe('detectAlerts', () => {
  it('says nothing when there is nothing to say', () => {
    expect(detectAlerts(inventory(), sales([20, 20, 20, 20, 20]))).toEqual([]);
  });

  it('survives a report that has not arrived yet', () => {
    expect(detectAlerts(null, null)).toEqual([]);
  });

  it('counts the categories that are about to run out', () => {
    const facts = detectAlerts(
      inventory({
        categoryDistribution: [
          category({ categoryId: 1, productCount: 1, recentSaleCount: 30 }),
          category({ categoryId: 2, productCount: 1, recentSaleCount: 60 }),
          category({ categoryId: 3, productCount: 90, recentSaleCount: 30 }),
        ],
      }),
      null,
    );

    expect(facts).toEqual([{ rule: 'lowStock', params: { count: 2 } }]);
  });

  it('fires on dead stock only once it is more than a fifth of the case', () => {
    const under = inventory({
      totalProducts: 100,
      stockAgeBuckets: [bucket(0, 30, 80), bucket(31, 90, 0), bucket(91, 180, 0), bucket(181, null, 20)],
    });
    const over = inventory({
      totalProducts: 100,
      stockAgeBuckets: [bucket(0, 30, 79), bucket(31, 90, 0), bucket(91, 180, 0), bucket(181, null, 21)],
    });

    expect(detectAlerts(under, null)).toEqual([]);
    expect(detectAlerts(over, null)).toEqual([
      { rule: 'deadStock', params: { percent: 21, days: 181 } },
    ]);
  });

  it('compares the last complete month, never the half-finished current one', () => {
    // Three months at 20, a complete month at 19 (healthy), then a current month barely started.
    // Reading the current month would show a 90% collapse; reading the last complete one shows none.
    const facts = detectAlerts(null, sales([20, 20, 20, 19, 2]));

    expect(facts).toEqual([]);
  });

  it('fires when the last complete month falls below 70% of the preceding quarter', () => {
    const facts = detectAlerts(null, sales([20, 20, 20, 10, 2]));

    expect(facts).toEqual([{ rule: 'slowdown', params: { percent: 50 } }]);
  });

  it('stays quiet on a low-volume tenant, where a percentage is noise', () => {
    // The same 50% drop, at three sales a month instead of twenty.
    expect(detectAlerts(null, sales([3, 3, 3, 1, 0]))).toEqual([]);
  });

  it('needs four complete months before it will judge a trend', () => {
    expect(detectAlerts(null, sales([20, 20, 5]))).toEqual([]);
  });
});
