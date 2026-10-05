import type {
  CategoryDistributionDto,
  SalesMonthDto,
  SalesReportDto,
  StockAgeBucketDto,
  TenantReportDto,
} from '@core/api/models';
import { computeCoverage, CRITICAL_MONTHS, OVERSTOCKED_MONTHS } from './stock-coverage';
import { buildTodoList, urgencyOf } from './todo-items';

// The dashboard's pure modules. Everything with a threshold in it lives here rather than in a
// component, precisely so the thresholds can be pinned without a TestBed — and so the priority list
// and the supply table can never disagree, since both read the same functions.

function category(
  overrides: Partial<CategoryDistributionDto> & { productCount: number; recentSaleCount: number },
): CategoryDistributionDto {
  return {
    categoryId: 1,
    categoryName: 'Ring',
    fineCostGoldGrams: 0,
    fineCostSilverGrams: 0,
    grossGoldGrams: 0,
    grossSilverGrams: 0,
    ...overrides,
  };
}

/** What the server reports as its sales window — see `TenantReportDto.recentSalesDays`. */
const WINDOW_DAYS = 90;

describe('computeCoverage', () => {
  it('turns the reported sale count into a monthly rate over the reported window', () => {
    const [row] = computeCoverage(
      [category({ productCount: 30, recentSaleCount: 30 })],
      WINDOW_DAYS,
    );

    // 30 sold across the three-month window is 10 a month, so 30 in stock is three months of cover.
    expect(row.monthlyRate).toBe(10);
    expect(row.monthsOfCover).toBe(3);
    expect(row.status).toBe('healthy');
  });

  it('flags a category that runs out before a restock cycle closes', () => {
    const [row] = computeCoverage(
      [category({ productCount: 2, recentSaleCount: 30 })],
      WINDOW_DAYS,
    );

    expect(row.monthsOfCover).toBeLessThan(CRITICAL_MONTHS);
    expect(row.status).toBe('critical');
  });

  it('flags a category carrying more than half a year of demand', () => {
    const [row] = computeCoverage(
      [category({ productCount: 100, recentSaleCount: 30 })],
      WINDOW_DAYS,
    );

    expect(row.monthsOfCover).toBeGreaterThan(OVERSTOCKED_MONTHS);
    expect(row.status).toBe('overstocked');
  });

  it('reports no cover at all rather than an infinite one when nothing sold', () => {
    const [row] = computeCoverage(
      [category({ productCount: 40, recentSaleCount: 0 })],
      WINDOW_DAYS,
    );

    // Not `Infinity`, and not a very large number of months — there is simply no rate to divide by.
    expect(row.monthsOfCover).toBeNull();
    expect(row.status).toBe('stalled');
  });

  it('puts a sold-out category at the top rather than dropping it', () => {
    // The server sends this row at productCount 0 precisely so it can be seen — a shelf that emptied
    // while the category kept selling is the most urgent reorder there is, and the one row that used
    // to be missing entirely because it forms no group over active stock.
    const rows = computeCoverage(
      [
        category({ categoryId: 1, categoryName: 'healthy', productCount: 30, recentSaleCount: 30 }),
        category({ categoryId: 2, categoryName: 'sold out', productCount: 0, recentSaleCount: 30 }),
      ],
      WINDOW_DAYS,
    );

    expect(rows[0].categoryName).toBe('sold out');
    expect(rows[0].monthsOfCover).toBe(0);
    expect(rows[0].status).toBe('critical');
  });

  it('orders by how soon the shelf empties, with the never-selling rows last', () => {
    const rows = computeCoverage(
      [
        category({ categoryId: 1, categoryName: 'stalled', productCount: 10, recentSaleCount: 0 }),
        category({
          categoryId: 2,
          categoryName: 'overstocked',
          productCount: 90,
          recentSaleCount: 30,
        }),
        category({ categoryId: 3, categoryName: 'critical', productCount: 1, recentSaleCount: 30 }),
        category({ categoryId: 4, categoryName: 'healthy', productCount: 30, recentSaleCount: 30 }),
      ],
      WINDOW_DAYS,
    );

    expect(rows.map((r) => r.categoryName)).toEqual([
      'critical',
      'healthy',
      'overstocked',
      'stalled',
    ]);
  });
});

// ============================================================
// Priority list
// ============================================================

function bucket(fromDays: number, toDays: number | null, productCount: number): StockAgeBucketDto {
  return { fromDays, toDays, productCount, fineCostGoldGrams: 0, fineCostSilverGrams: 0 };
}

function inventory(overrides: Partial<TenantReportDto> = {}): TenantReportDto {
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
    recentSalesDays: WINDOW_DAYS,
    storeDistribution: [],
    stockAgeBuckets: [
      bucket(0, 30, 0),
      bucket(31, 90, 0),
      bucket(91, 180, 0),
      bucket(181, null, 0),
    ],
    oldestProducts: [],
    dailyAdded: [],
    ...overrides,
  };
}

/** `counts` is oldest-first, exactly as the API sends it; the last entry is the current month. */
function sales(counts: number[]): SalesReportDto {
  const monthly: SalesMonthDto[] = counts.map((saleCount, i) => ({
    year: 2026,
    month: (i % 12) + 1,
    saleCount,
    fineValueGoldGrams: 0,
    fineValueSilverGrams: 0,
    revenue: 0,
  }));

  return {
    totalSaleCount: counts.reduce((a, b) => a + b, 0),
    totalFineValueGoldGrams: 0,
    totalFineValueSilverGrams: 0,
    unvaluedSaleCount: 0,
    averageDaysToSell: null,
    currency: 'TRY',
    otherCurrencySaleCount: 0,
    monthly,
    byPurity: [],
    byCategory: [],
    byStore: [],
    bySeller: [],
    // The daily half of the response. Empty here on purpose: these tests cover the monthly alert
    // rules, and `sales-calendar.spec.ts` covers everything derived from the daily grain.
    daily: [],
    records: { byCount: {}, byGold: {}, bySilver: {} },
    periodBreakdown: { byCategory: [], byPurity: [], bySeller: [], byStore: [] },
    hourly: [],
    hourlyDays: WINDOW_DAYS,
    periodStarts: { day: '2026-08-13', week: '2026-08-10', month: '2026-08-01' },
  };
}

describe('buildTodoList', () => {
  it('says nothing when there is nothing to say', () => {
    expect(buildTodoList(inventory(), sales([20, 20, 20, 20, 20]))).toEqual([]);
  });

  it('survives a report that has not arrived yet', () => {
    expect(buildTodoList(null, null)).toEqual([]);
  });

  it('names the categories that are running out, soonest first', () => {
    // The banner this replaces said "2 categories running low" and left the reader to find which
    // two, in a table two screens down. Naming them is the whole point of the list.
    const items = buildTodoList(
      inventory({
        categoryDistribution: [
          category({ categoryId: 1, categoryName: 'later', productCount: 10, recentSaleCount: 30 }),
          category({ categoryId: 2, categoryName: 'sooner', productCount: 1, recentSaleCount: 60 }),
          category({ categoryId: 3, categoryName: 'fine', productCount: 90, recentSaleCount: 60 }),
        ],
      }),
      null,
    );

    expect(items.map((i) => i.label)).toEqual(['sooner', 'later']);
    expect(items[0]).toMatchObject({ kind: 'runningOut', target: 'stock' });
  });

  it('ignores a category too thin to read, however alarming its ratio', () => {
    // Alyans: one sale in the window and an empty shelf, which computes to zero months of cover and
    // would take the top slot from a category that genuinely empties next week. The supply table
    // still lists it — a full listing and a three-line summary want different floors.
    const rows = [
      category({ categoryId: 1, categoryName: 'noise', productCount: 0, recentSaleCount: 1 }),
    ];

    expect(computeCoverage(rows, WINDOW_DAYS)[0].status).toBe('critical');
    expect(buildTodoList(inventory({ categoryDistribution: rows }), null)).toEqual([]);
  });

  it('quotes the same months of cover the supply table shows', () => {
    // The one property that has to hold for a summary to be trusted: follow the link, find the same
    // number. Both sides read `computeCoverage`, so they cannot drift.
    const rows = [category({ categoryId: 1, productCount: 2, recentSaleCount: 30 })];
    const [row] = computeCoverage(rows, WINDOW_DAYS);
    const items = buildTodoList(inventory({ categoryDistribution: rows }), null);

    expect(items[0].params['months']).toBe(row.monthsOfCover);
  });

  it('fires on dead stock only once it is more than a fifth of the case', () => {
    const under = inventory({
      totalProducts: 100,
      stockAgeBuckets: [
        bucket(0, 30, 80),
        bucket(31, 90, 0),
        bucket(91, 180, 0),
        bucket(181, null, 20),
      ],
    });
    const over = inventory({
      totalProducts: 100,
      stockAgeBuckets: [
        bucket(0, 30, 79),
        bucket(31, 90, 0),
        bucket(91, 180, 0),
        bucket(181, null, 21),
      ],
    });

    expect(buildTodoList(under, null)).toEqual([]);
    expect(buildTodoList(over, null)).toEqual([
      { kind: 'deadStock', label: null, params: { percent: 21, days: 181 }, target: 'stock' },
    ]);
  });

  it('compares the last complete month, never the half-finished current one', () => {
    // Three months at 20, a complete month at 19 (healthy), then a current month barely started.
    // Reading the current month would show a 90% collapse; reading the last complete one shows none.
    expect(buildTodoList(null, sales([20, 20, 20, 19, 2]))).toEqual([]);
  });

  it('fires when the last complete month falls below 70% of the preceding quarter', () => {
    expect(buildTodoList(null, sales([20, 20, 20, 10, 2]))).toEqual([
      { kind: 'slowdown', label: null, params: { percent: 50 }, target: 'sales' },
    ]);
  });

  it('stays quiet on a low-volume tenant, where a percentage is noise', () => {
    // The same 50% drop, at three sales a month instead of twenty.
    expect(buildTodoList(null, sales([3, 3, 3, 1, 0]))).toEqual([]);
  });

  it('needs four complete months before it will judge a trend', () => {
    expect(buildTodoList(null, sales([20, 20, 5]))).toEqual([]);
  });

  it('puts what empties soonest above what is merely sitting', () => {
    const items = buildTodoList(
      inventory({
        totalProducts: 100,
        stockAgeBuckets: [
          bucket(0, 30, 60),
          bucket(31, 90, 0),
          bucket(91, 180, 0),
          bucket(181, null, 40),
        ],
        categoryDistribution: [
          category({ categoryId: 1, categoryName: 'deep', productCount: 300, recentSaleCount: 30 }),
          category({
            categoryId: 2,
            categoryName: 'empty soon',
            productCount: 1,
            recentSaleCount: 30,
          }),
          category({
            categoryId: 3,
            categoryName: 'nobody wants',
            productCount: 20,
            recentSaleCount: 0,
          }),
        ],
      }),
      { ...sales([20, 20, 20, 10, 2]), averageDaysToSell: 10 },
    );

    expect(items.map((i) => i.kind)).toEqual([
      'runningOut',
      'slowdown',
      'stalled',
      'deadStock',
      'overstocked',
    ]);
  });

  // ------------------------------------------------------------
  // Stalled — the dead-stock rule that works on a young tenant
  // ------------------------------------------------------------

  it('names a category that sold nothing at all, which the 181-day band cannot see', () => {
    // The shop's oldest piece is 71 days old, so `deadStock` is structurally silent — every product
    // sits in the 31-90 band. A category that sold nothing in the whole window is still dead stock.
    // 20% of the case against 60 sales expects 12; it took none.
    const items = buildTodoList(
      inventory({
        totalProducts: 100,
        stockAgeBuckets: [
          bucket(0, 30, 44),
          bucket(31, 90, 56),
          bucket(91, 180, 0),
          bucket(181, null, 0),
        ],
        categoryDistribution: [
          category({
            categoryId: 1,
            categoryName: 'nobody wants',
            productCount: 20,
            recentSaleCount: 0,
          }),
          category({ categoryId: 2, categoryName: 'fine', productCount: 80, recentSaleCount: 60 }),
        ],
      }),
      null,
    );

    expect(items).toEqual([
      { kind: 'stalled', label: 'nobody wants', params: { stock: 20, days: 90 }, target: 'stock' },
    ]);
  });

  it('stays silent on a quiet shop, where every category has sold nothing', () => {
    // Measured, not imagined: a live 16-product tenant with three sales to its name had all seven
    // of its categories declared dead stock. Nothing was expected of any of them, so nothing was
    // learned from the zero.
    const young = inventory({
      totalProducts: 16,
      categoryDistribution: [
        category({ categoryId: 1, categoryName: 'Kolye', productCount: 5, recentSaleCount: 0 }),
        category({ categoryId: 2, categoryName: 'Yüzük', productCount: 3, recentSaleCount: 0 }),
        category({ categoryId: 3, categoryName: 'Bilezik', productCount: 2, recentSaleCount: 0 }),
        category({ categoryId: 4, categoryName: 'Alyans', productCount: 2, recentSaleCount: 0 }),
        category({ categoryId: 5, categoryName: 'Bileklik', productCount: 2, recentSaleCount: 0 }),
        category({ categoryId: 6, categoryName: 'Küpe', productCount: 1, recentSaleCount: 0 }),
        category({ categoryId: 7, categoryName: 'Set', productCount: 1, recentSaleCount: 0 }),
      ],
    });

    expect(buildTodoList(young, null)).toEqual([]);
  });

  it('needs the silence to be improbable, not merely long', () => {
    // One category holding a tenth of the case. Whether its zero means anything depends entirely on
    // how much the shop sold around it: against 48 sales it should have taken 4.8 and the gap is
    // luck; against 60 it should have taken 6 and the gap is a fact. The other category is sized to
    // stay healthy at both volumes, so nothing but the stalled rule is under test.
    const shop = (soldElsewhere: number) =>
      inventory({
        totalProducts: 100,
        categoryDistribution: [
          category({ categoryId: 1, categoryName: 'silent', productCount: 10, recentSaleCount: 0 }),
          category({
            categoryId: 2,
            categoryName: 'busy',
            productCount: 90,
            recentSaleCount: soldElsewhere,
          }),
        ],
      });

    expect(buildTodoList(shop(48), null)).toEqual([]);
    expect(buildTodoList(shop(60), null)).toEqual([
      { kind: 'stalled', label: 'silent', params: { stock: 10, days: 90 }, target: 'stock' },
    ]);
  });

  it('leaves one unsold piece to the supply table', () => {
    // "One diamond ring has not sold" is a row in a full listing, not a priority. It is 0.07% of
    // this case, so even 1,574 sales expect barely one of it.
    const one = inventory({
      totalProducts: 1477,
      categoryDistribution: [
        category({ categoryId: 1, categoryName: 'Pırlanta', productCount: 1, recentSaleCount: 0 }),
        category({
          categoryId: 2,
          categoryName: 'the rest',
          productCount: 1476,
          recentSaleCount: 1574,
        }),
      ],
    });

    expect(buildTodoList(one, null)).toEqual([]);
  });

  it('returns every item it found, truncating nothing', () => {
    // The list was capped at three with the rest reported as a count, which made sense while the
    // card was always open. It collapses now, so length costs a reader nothing until they ask.
    const items = buildTodoList(
      inventory({
        categoryDistribution: [1, 2, 3, 4, 5].map((id) =>
          category({
            categoryId: id,
            categoryName: `c${id}`,
            productCount: id,
            recentSaleCount: 60,
          }),
        ),
      }),
      null,
    );

    expect(items.map((i) => i.label)).toEqual(['c1', 'c2', 'c3', 'c4', 'c5']);
  });

  it('splits the kinds into the two groups the strip renders under', () => {
    // What the grouping is for: a shelf emptying next month has a deadline, stock that is merely
    // sitting does not, and the card should not present them as one queue.
    expect(urgencyOf('runningOut')).toBe('urgent');
    expect(urgencyOf('slowdown')).toBe('urgent');
    expect(urgencyOf('stalled')).toBe('later');
    expect(urgencyOf('deadStock')).toBe('later');
    expect(urgencyOf('overstocked')).toBe('later');
  });
});
