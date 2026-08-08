import type { Karat } from '@core/api/models';
import {
  KARAT_OPTIONS,
  deriveCostFromWorkmanship,
  deriveWorkmanshipFromCost,
  getKaratFineness,
  getKaratFinenessMark,
  getKaratLabel,
  getProductStateSeverity,
  isValidWorkmanship,
} from './product-helpers';

// These pure helpers are the numeric foundation of the product form's cost/workmanship math
// (cost = workmanship + finenessMark(purity)). Locking them protects that logic through the
// upcoming product-form-dialog refactor.

describe('getKaratFineness', () => {
  it('returns the decimal fineness for known gold karats', () => {
    expect(getKaratFineness('14K')).toBe(0.585);
    expect(getKaratFineness('24K')).toBe(0.999);
    expect(getKaratFineness('8K')).toBe(0.333);
  });

  it('returns the decimal fineness for known silver purities', () => {
    expect(getKaratFineness('925')).toBe(0.925);
    expect(getKaratFineness('800')).toBe(0.8);
  });

  it('returns 0 for an unknown purity', () => {
    expect(getKaratFineness('999999' as Karat)).toBe(0);
  });
});

describe('getKaratFinenessMark (milyem)', () => {
  it('converts the decimal fineness to an integer milyem mark', () => {
    expect(getKaratFinenessMark('14K')).toBe(585);
    expect(getKaratFinenessMark('925')).toBe(925);
    expect(getKaratFinenessMark('8K')).toBe(333);
    expect(getKaratFinenessMark('22K')).toBe(916);
  });

  it('returns 0 for an unknown purity', () => {
    expect(getKaratFinenessMark('nope' as Karat)).toBe(0);
  });
});

describe('getKaratLabel', () => {
  it('returns the display label for a known purity', () => {
    expect(getKaratLabel('14K')).toBe('14K (585)');
    expect(getKaratLabel('925')).toBe('925 (Sterling)');
  });

  it('returns an empty string for null/undefined', () => {
    expect(getKaratLabel(null)).toBe('');
    expect(getKaratLabel(undefined)).toBe('');
  });

  it('falls back to the raw value for an unknown purity', () => {
    expect(getKaratLabel('XYZ' as Karat)).toBe('XYZ');
  });
});

describe('isValidWorkmanship', () => {
  it('accepts the inclusive 0–999 milyem range', () => {
    expect(isValidWorkmanship(0)).toBe(true);
    expect(isValidWorkmanship(500)).toBe(true);
    expect(isValidWorkmanship(999)).toBe(true);
  });

  it('rejects values outside the range', () => {
    expect(isValidWorkmanship(-1)).toBe(false);
    expect(isValidWorkmanship(1000)).toBe(false);
  });
});

describe('deriveCostFromWorkmanship (forward: workmanship → cost)', () => {
  it('adds workmanship to the purity fineness mark', () => {
    expect(deriveCostFromWorkmanship(100, '14K')).toBe(685); // 100 + 585
    expect(deriveCostFromWorkmanship(0, '24K')).toBe(999); // 0 + 999
    expect(deriveCostFromWorkmanship(75, '925')).toBe(1000); // 75 + 925
  });

  it('returns null when either input is missing', () => {
    expect(deriveCostFromWorkmanship(null, '14K')).toBeNull();
    expect(deriveCostFromWorkmanship(100, null)).toBeNull();
    expect(deriveCostFromWorkmanship(null, null)).toBeNull();
  });
});

describe('deriveWorkmanshipFromCost (reverse: cost → workmanship)', () => {
  it('subtracts the fineness mark from the typed cost', () => {
    expect(deriveWorkmanshipFromCost(685, '14K')).toBe(100); // 685 − 585
    expect(deriveWorkmanshipFromCost(585, '14K')).toBe(0); // exactly the floor
  });

  it('clamps a cost below the fineness floor to 0', () => {
    expect(deriveWorkmanshipFromCost(500, '14K')).toBe(0); // 500 − 585 < 0
  });

  it('clamps an oversized cost to the 999 ceiling', () => {
    expect(deriveWorkmanshipFromCost(5000, '14K')).toBe(999);
  });

  it('rounds a fractional result to the nearest integer', () => {
    expect(deriveWorkmanshipFromCost(685.4, '14K')).toBe(100);
    expect(deriveWorkmanshipFromCost(685.6, '14K')).toBe(101);
  });

  it('is the inverse of deriveCostFromWorkmanship for in-range values', () => {
    const cost = deriveCostFromWorkmanship(120, '18K')!; // 120 + 750 = 870
    expect(deriveWorkmanshipFromCost(cost, '18K')).toBe(120);
  });
});

describe('KARAT_OPTIONS', () => {
  it('tags gold and silver entries with the correct metal type', () => {
    const gold = KARAT_OPTIONS.filter((k) => k.metalType === 'Gold');
    const silver = KARAT_OPTIONS.filter((k) => k.metalType === 'Silver');
    expect(gold).toHaveLength(6);
    expect(silver).toHaveLength(4);
  });

  it('keeps each option consistent with getKaratFinenessMark', () => {
    for (const option of KARAT_OPTIONS) {
      expect(getKaratFinenessMark(option.value)).toBe(Math.round(option.fineness * 1000));
    }
  });
});

describe('getProductStateSeverity', () => {
  it('maps each product state to its PrimeNG tag severity', () => {
    expect(getProductStateSeverity('Active')).toBe('success');
    expect(getProductStateSeverity('Sold')).toBe('secondary');
    expect(getProductStateSeverity('Archived')).toBe('warn');
    expect(getProductStateSeverity('Deleted')).toBe('danger');
    expect(getProductStateSeverity('Draft')).toBe('info');
  });
});
