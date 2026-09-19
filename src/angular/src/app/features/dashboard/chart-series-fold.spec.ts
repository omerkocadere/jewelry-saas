import { foldForChart, LabeledSeriesRow, MAX_CHART_SERIES } from './chart-series-fold';

function row(overrides: Partial<LabeledSeriesRow> & { label: string }): LabeledSeriesRow {
  return {
    id: null,
    totalSaleCount: 0,
    monthlySaleCounts: [0],
    monthlyFineValueGoldGrams: [0],
    monthlyFineValueSilverGrams: [0],
    ...overrides,
  };
}

describe('foldForChart', () => {
  it('keeps every row unfolded when there are six or fewer', () => {
    const rows = Array.from({ length: MAX_CHART_SERIES }, (_, i) =>
      row({ label: `C${i + 1}`, totalSaleCount: i + 1 }),
    );

    const result = foldForChart(rows, false, 'Diğer');

    expect(result).toHaveLength(MAX_CHART_SERIES);
    expect(result.some((r) => r.label === 'Diğer')).toBe(false);
  });

  it('keeps the top six by sale count and folds the rest into one "Diğer" line', () => {
    // Ten categories, descending volume: 10, 9, … 1.
    const rows = Array.from({ length: 10 }, (_, i) =>
      row({ label: `C${i + 1}`, totalSaleCount: 10 - i }),
    );

    const result = foldForChart(rows, false, 'Diğer');

    expect(result).toHaveLength(MAX_CHART_SERIES + 1);
    expect(result.slice(0, 6).map((r) => r.label)).toEqual(['C1', 'C2', 'C3', 'C4', 'C5', 'C6']);
    expect(result[6].label).toBe('Diğer');
  });

  it('sums the folded rows element-wise across all three monthly arrays', () => {
    const rows = [
      ...Array.from({ length: 6 }, (_, i) => row({ label: `C${i + 1}`, totalSaleCount: 100 - i })),
      row({
        label: 'C7',
        totalSaleCount: 5,
        monthlySaleCounts: [1, 2],
        monthlyFineValueGoldGrams: [0.5, 0.5],
        monthlyFineValueSilverGrams: [0, 1],
      }),
      row({
        label: 'C8',
        totalSaleCount: 3,
        monthlySaleCounts: [3, 4],
        monthlyFineValueGoldGrams: [1, 1],
        monthlyFineValueSilverGrams: [2, 0],
      }),
    ];

    const other = foldForChart(rows, false, 'Diğer')[6];

    expect(other.monthlySaleCounts).toEqual([4, 6]);
    expect(other.monthlyFineValueGoldGrams).toEqual([1.5, 1.5]);
    expect(other.monthlyFineValueSilverGrams).toEqual([2, 1]);
  });

  it('ranks by sale count regardless of insertion order', () => {
    const rows = [
      row({ label: 'Necklace', totalSaleCount: 9 }),
      row({ label: 'Ring', totalSaleCount: 2 }),
    ];

    expect(foldForChart(rows, false, 'Diğer').map((r) => r.label)).toEqual(['Necklace', 'Ring']);
  });

  it('re-sorts the kept rows by id ascending when ordinal, leaving the folded row last', () => {
    // Volume order (highest first) deliberately scrambles the id order, so a passing test proves
    // the ordinal re-sort actually ran rather than the rows happening to already be in id order.
    // The lowest-volume row (no purity) is the seventh distinct value, so it is the one folded.
    const rows = [
      row({ id: 22, label: '22', totalSaleCount: 50 }),
      row({ id: 8, label: '8', totalSaleCount: 40 }),
      row({ id: 925, label: '925', totalSaleCount: 30 }),
      row({ id: 14, label: '14', totalSaleCount: 20 }),
      row({ id: 18, label: '18', totalSaleCount: 10 }),
      row({ id: 10, label: '10', totalSaleCount: 5 }),
      row({ id: null, label: 'no purity', totalSaleCount: 1 }),
    ];

    const result = foldForChart(rows, true, 'Diğer');

    expect(result.map((r) => r.label)).toEqual(['8', '10', '14', '18', '22', '925', 'Diğer']);
  });

  it('does not add a folded row when nothing overflows', () => {
    const rows = Array.from({ length: 3 }, (_, i) =>
      row({ label: `C${i + 1}`, totalSaleCount: i }),
    );

    expect(foldForChart(rows, false, 'Diğer')).toHaveLength(3);
  });
});
